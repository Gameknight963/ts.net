using System.Reflection;
using System.Runtime.Loader;
using Tsnet.Mlir;

static class ScalarSlots
{
    internal static void Check()
    {
        const string source = """
            module {
              func.func @strings(%input: !tsnet.string, %flag: i1) -> !tsnet.string {
                %zero = arith.constant 0 : index
                %slot = memref.alloca() : memref<1x!tsnet.string>
                %bool = memref.alloca() : memref<1xi1>
                memref.store %input, %slot[%zero] : memref<1x!tsnet.string>
                memref.store %flag, %bool[%zero] : memref<1xi1>
                %condition = memref.load %bool[%zero] : memref<1xi1>
                cf.cond_br %condition, ^yes, ^no
              ^yes:
                %literal = "tsnet.string_constant"() {value = "\ED\A0\80\00\78"} : () -> !tsnet.string
                memref.store %literal, %slot[%zero] : memref<1x!tsnet.string>
                cf.br ^done
              ^no:
                cf.br ^done
              ^done:
                %result = memref.load %slot[%zero] : memref<1x!tsnet.string>
                return %result : !tsnet.string
              }
              func.func @booleans(%input: i1) -> i1 {
                %zero = arith.constant 0 : index
                %slot = memref.alloca() : memref<1xi1>
                memref.store %input, %slot[%zero] : memref<1xi1>
                %result = memref.load %slot[%zero] : memref<1xi1>
                return %result : i1
              }
            }
            """;
        using var session = new MlirSession();
        foreach (bool customLocal in new[] { false, true })
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            string input = customLocal ? source.Replace("memref.alloca() :", "\"tsnet.local\"() : () ->") : source;
            byte[] bytes = session.CompileAssembly(input, "ScalarSlots", pipeline: pipeline);
            var context = new AssemblyLoadContext("scalar slot test", isCollectible: true);
            try
            {
                using var stream = new MemoryStream(bytes);
                var type = context.LoadFromStream(stream).GetType("Program", true)!;
                var strings = type.GetMethod("strings")!.CreateDelegate<Func<string, bool, string>>();
                var booleans = type.GetMethod("booleans")!.CreateDelegate<Func<bool, bool>>();
                if (strings("original", false) != "original" || strings("original", true) != "\ud800\0x" || !booleans(true) || booleans(false))
                    throw new Exception("String/bool slots or raw WTF-8 changed");
                if (pipeline == "builtin.module()")
                {
                    var locals = type.GetMethod("strings")!.GetMethodBody()!.LocalVariables.Select(v => v.LocalType).ToArray();
                    if (locals.Contains(typeof(string[])) == customLocal ||
                        locals.Contains(typeof(bool[])) == customLocal)
                        throw new Exception("Only nonescaping tsnet.local slots should use CLR locals without MLIR promotion");
                }
                else if (customLocal && (session.Optimize(input).Contains("memref.") || session.Optimize(input).Contains("tsnet.local")))
                    throw new Exception("Stock MLIR failed to promote nonescaping scalar slots:\n" + session.Optimize(input));
            }
            finally { context.Unload(); }
        }
        const string uninitialized = "module { func.func @bad()->!tsnet.string { %z=arith.constant 0:index %s=\"tsnet.local\"():()->memref<1x!tsnet.string> %v=memref.load %s[%z]:memref<1x!tsnet.string> return %v:!tsnet.string } }";
        try { session.CompileAssembly(uninitialized, "Uninitialized"); throw new Exception("Observable poison was accepted"); }
        catch (InvalidDataException error) when (error.Message.Contains("ub.poison")) { }
        // Returning the allocation prevents promotion. The managed fallback is
        // still required and must preserve the stored value.
        const string escapes = "module { func.func @escape(%v:!tsnet.string)->memref<1x!tsnet.string> { %z=arith.constant 0:index %s=\"tsnet.local\"():()->memref<1x!tsnet.string> memref.store %v,%s[%z]:memref<1x!tsnet.string> return %s:memref<1x!tsnet.string> } }";
        var escapeContext = new AssemblyLoadContext("escaping slot", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(session.CompileAssembly(escapes, "EscapingSlot"));
            var escape = escapeContext.LoadFromStream(stream).GetType("Program")!.GetMethod("escape")!.CreateDelegate<Func<string, string[]>>();
            if (escape("saved")[0] != "saved") throw new Exception("Escaping slot fallback failed");
        }
        finally { escapeContext.Unload(); }
        const string slotUses = """
            module {
              func.func @reset() -> f64 {
                %zero = arith.constant 0 : index
                %start = arith.constant 0 : i32
                %one = arith.constant 1 : i32
                %two = arith.constant 2 : i32
                %stored = arith.constant 9.0 : f64
                cf.br ^loop(%start : i32)
              ^loop(%pass: i32):
                %slot = "tsnet.local"() : () -> memref<1xf64>
                %initial = memref.load %slot[%zero] : memref<1xf64>
                memref.store %stored, %slot[%zero] : memref<1xf64>
                %next = arith.addi %pass, %one : i32
                %more = arith.cmpi slt, %next, %two : i32
                cf.cond_br %more, ^loop(%next : i32), ^done(%initial : f64)
              ^done(%result: f64):
                return %result : f64
              }
              func.func @indexed(%index: index) -> f64 {
                %zero = arith.constant 0 : index
                %stored = arith.constant 9.0 : f64
                %slot = "tsnet.local"() : () -> memref<1xf64>
                memref.store %stored, %slot[%zero] : memref<1xf64>
                %result = memref.load %slot[%index] : memref<1xf64>
                return %result : f64
              }
            }
            """;
        var slotContext = new AssemblyLoadContext("scalar local lifetime", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(session.CompileAssembly(slotUses, "SlotUses", pipeline: "builtin.module()"));
            var type = slotContext.LoadFromStream(stream).GetType("Program", true)!;
            var reset = type.GetMethod("reset")!;
            var indexed = type.GetMethod("indexed")!.CreateDelegate<Func<long, double>>();
            if (reset.CreateDelegate<Func<double>>()() != 0 ||
                reset.GetMethodBody()!.LocalVariables.Any(local => local.LocalType == typeof(double[])))
                throw new Exception("Each execution of a scalar allocation must reset the CLR local");
            if (indexed(0) != 9) throw new Exception("Variable-index read changed");
            try { indexed(1); throw new Exception("Variable-index slot lost its bounds check"); }
            catch (IndexOutOfRangeException) { }
        }
        finally { slotContext.Unload(); }
        const string dynamicArray = """
            module {
              func.func @allocate(%count: index, %value: f64) -> memref<?xf64> {
                %array = memref.alloc(%count) : memref<?xf64>
                %zero = arith.constant 0 : index
                memref.store %value, %array[%zero] : memref<?xf64>
                return %array : memref<?xf64>
              }
            }
            """;
        var arrayContext = new AssemblyLoadContext("dynamic array", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(session.CompileAssembly(dynamicArray, "DynamicArray"));
            var allocate = arrayContext.LoadFromStream(stream).GetType("Program")!.GetMethod("allocate")!
                .CreateDelegate<Func<long, double, double[]>>();
            if (!allocate(3, 7).SequenceEqual(new double[] { 7, 0, 0 }) ||
                !allocate(1, -5).SequenceEqual(new double[] { -5 }))
                throw new Exception("Dynamic allocation did not preserve size and contents");
            try {
                allocate(1L + int.MaxValue, 0);
                throw new Exception("Dynamic allocation silently narrowed its size");
            }
            catch (OverflowException) { }
        }
        finally { arrayContext.Unload(); }
        foreach (string invalid in new[]
        {
            "module { func.func @bad()->!tsnet.string { %s=\"tsnet.string_constant\"() : ()->!tsnet.string return %s:!tsnet.string } }",
            "module { func.func @bad()->f64 { %s=\"tsnet.string_constant\"(){value=\"x\"} : ()->f64 return %s:f64 } }",
            "module { func.func @bad()->!tsnet.string { %s=\"tsnet.string_constant\"(){value=\"x\", unhandled=true} : ()->!tsnet.string return %s:!tsnet.string } }",
            "module { func.func @bad()->memref<2xf64> { %s=\"tsnet.local\"():()->memref<2xf64> return %s:memref<2xf64> } }",
            "module { func.func @bad()->memref<1xf64> { %s=\"tsnet.local\"(){unhandled=true}:()->memref<1xf64> return %s:memref<1xf64> } }",
            "module { func.func @bad()->memref<1xf64> { %s=\"tsnet.local\"() <{unhandled=true}>:()->memref<1xf64> return %s:memref<1xf64> } }"
        })
        {
            try { session.OptimizeSnapshot(invalid); }
            catch (MlirException error) when (error.Status is 2 or 4) { continue; }
            throw new Exception("Invalid registered string constant accepted");
        }
        Console.WriteLine("PASS registered strings, WTF-8 and scalar slots with and without MLIR promotion");
    }
}
