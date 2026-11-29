using System.Runtime.Loader;
using Tsnet.Mlir;

static class ValueSlots
{
    internal static void Check()
    {
        const string source = """
            module {
              func.func @choose(%a: !tsnet.value, %b: !tsnet.value, %flag: i1) -> !tsnet.value {
                %zero = arith.constant 0 : index
                %slot = "tsnet.local"() : () -> memref<1x!tsnet.value>
                memref.store %a, %slot[%zero] : memref<1x!tsnet.value>
                cf.cond_br %flag, ^yes, ^done
              ^yes:
                memref.store %b, %slot[%zero] : memref<1x!tsnet.value>
                cf.br ^done
              ^done:
                %result = memref.load %slot[%zero] : memref<1x!tsnet.value>
                return %result : !tsnet.value
              }
              func.func @escape(%value: !tsnet.value) -> memref<1x!tsnet.value> {
                %zero = arith.constant 0 : index
                %slot = "tsnet.local"() : () -> memref<1x!tsnet.value>
                memref.store %value, %slot[%zero] : memref<1x!tsnet.value>
                return %slot : memref<1x!tsnet.value>
              }
            }
            """;
        using var session = new MlirSession();
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("value slots", isCollectible: true);
            try
            {
                using var stream = new MemoryStream(session.CompileAssembly(source, "ValueSlots", pipeline: pipeline));
                var type = context.LoadFromStream(stream).GetType("Program", true)!;
                var choose = type.GetMethod("choose")!.CreateDelegate<Func<object?, object?, bool, object?>>();
                var escape = type.GetMethod("escape")!.CreateDelegate<Func<object?, object?[]>>();
                object singleton = new();
                foreach (object? value in new object?[] { null, singleton, -0.0, double.NaN, true, false, "", "hello" })
                {
                    if (!ReferenceEquals(choose(value, singleton, false), value) ||
                        !ReferenceEquals(choose(value, singleton, true), singleton) ||
                        !ReferenceEquals(escape(value)[0], value))
                        throw new Exception("Value slots changed identity or null");
                }
                bool hasArray = type.GetMethod("choose")!.GetMethodBody()!.LocalVariables.Any(v => v.LocalType == typeof(object[]));
                if (hasArray != (pipeline == "builtin.module()"))
                    throw new Exception("Value slot promotion/fallback was not exercised");
            }
            finally { context.Unload(); }
        }
        const string poison = "module { func.func @bad()->!tsnet.value { %z=arith.constant 0:index %s=\"tsnet.local\"():()->memref<1x!tsnet.value> %v=memref.load %s[%z]:memref<1x!tsnet.value> return %v:!tsnet.value } }";
        try { session.CompileAssembly(poison, "PoisonValue"); throw new Exception("Observable value poison accepted"); }
        catch (InvalidDataException error) when (error.Message.Contains("ub.poison")) { }
        Console.WriteLine("PASS general value slots, identity, null, stock promotion and escaping fallback");
    }
}
