using System.Runtime.Loader;
using Tsnet.Mlir;

static class ExceptionRegions
{
    internal static void Check()
    {
        const string source = """
            module {
              func.func @mutate(%input: !tsnet.value) -> f64 {
                %zero = arith.constant 0 : index
                %zero_value = arith.constant 0.0 : f64
                %one = arith.constant 1.0 : f64
                %slot = "tsnet.local"() : () -> memref<1xf64>
                memref.store %zero_value, %slot[%zero] : memref<1xf64>
                %result:2 = "tsnet.try"() ({
                  memref.store %one, %slot[%zero] : memref<1xf64>
                  "tsnet.throw"(%input) : (!tsnet.value) -> ()
                }) : () -> (i32, !tsnet.value)
                %value = memref.load %slot[%zero] : memref<1xf64>
                return %value : f64
              }
              func.func @normal(%input: !tsnet.value) -> !tsnet.value {
                %zero = arith.constant 0 : i32
                %result:2 = "tsnet.try"() ({
                  "tsnet.yield"(%zero, %input) : (i32, !tsnet.value) -> ()
                }) : () -> (i32, !tsnet.value)
                return %result#1 : !tsnet.value
              }
              func.func @exception(%input: !tsnet.value) -> !tsnet.value {
                %result:2 = "tsnet.try"() ({
                  "tsnet.throw"(%input) : (!tsnet.value) -> ()
                }) : () -> (i32, !tsnet.value)
                return %result#1 : !tsnet.value
              }
            }
            """;
        using var session = new MlirSession();
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var snapshot = session.OptimizeSnapshot(source, pipeline);
            var mutation = snapshot.Functions.Single(f => System.Text.Encoding.UTF8.GetString(Convert.FromHexString(f.NameHex)) == "mutate");
            if (!mutation.Blocks.SelectMany(b => b.Operations).Where(o => o.Name == "tsnet.try")
                .SelectMany(o => o.Regions).SelectMany(r => r.Blocks).SelectMany(b => b.Operations).Any(o => o.Name == "memref.store"))
                throw new Exception("Pre-throw local mutation was removed across exception boundary");
            var context = new AssemblyLoadContext("exception regions", isCollectible: true);
            try
            {
                using var stream = new MemoryStream(session.CompileAssembly(source, "ExceptionRegions", pipeline: pipeline));
                var type = context.LoadFromStream(stream).GetType("Program", true)!;
                T Bind<T>(string name) where T : Delegate => type.GetMethod(name)!.CreateDelegate<T>();
                if (type.GetMethod("mutate")!.GetMethodBody()!.LocalVariables.Any(local => local.LocalType == typeof(double[])))
                    throw new Exception("Protected scalar mutation should use a CLR local");
                var marker = new JsDynamicObject();
                if (Bind<Func<object, double>>("mutate")(marker) != 1 ||
                    !ReferenceEquals(Bind<Func<object, object>>("normal")(marker), marker) ||
                    Bind<Func<object, object>>("exception")(marker) is not JsThrownException thrown || !ReferenceEquals(thrown.Value, marker))
                    throw new Exception("Protected mutation, normal yield or original exception identity failed");
                try { Js.MlirRethrow(thrown); throw new Exception("Rethrow returned"); }
                catch (JsThrownException error) when (ReferenceEquals(error, thrown)) { }
            }
            finally { context.Unload(); }
        }
        foreach (string body in new[] {
            "%v:2 = \"tsnet.try\"() ({ return %input : !tsnet.value }) : () -> (i32, !tsnet.value) return %v#1 : !tsnet.value",
            "%v:2 = \"tsnet.try\"() ({ ^entry(%arg: !tsnet.value): \"tsnet.throw\"(%arg) : (!tsnet.value) -> () }) : () -> (i32, !tsnet.value) return %v#1 : !tsnet.value",
            "\"tsnet.yield\"(%zero, %input) : (i32, !tsnet.value) -> ()",
            "%v:2 = \"tsnet.try\"() ({ \"tsnet.yield\"(%input, %input) : (!tsnet.value, !tsnet.value) -> () }) : () -> (i32, !tsnet.value) return %v#1 : !tsnet.value",
            "%v:2 = \"tsnet.try\"() ({}) : () -> (i32, !tsnet.value) return %v#1 : !tsnet.value",
            "%v:2 = \"tsnet.try\"() ({ \"tsnet.throw\"(%input) : (!tsnet.value) -> () }) {extra = true} : () -> (i32, !tsnet.value) return %v#1 : !tsnet.value"
        })
        {
            try
            {
                session.Optimize("module { func.func @invalid(%input: !tsnet.value) -> !tsnet.value { %zero = arith.constant 0 : i32 " + body + " } }");
                throw new Exception("Malformed exception region accepted");
            }
            catch (MlirException) { }
        }
        Console.WriteLine("PASS exception regions, pre-throw mutations, yield/rethrow identity and malformed IR under both pipelines");
    }
}
