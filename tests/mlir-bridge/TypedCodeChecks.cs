using System.Reflection.PortableExecutable;
using Tsnet.Mlir;

static class TypedCodeChecks
{
    internal static void Check()
    {
        using var session = new MlirSession();
        const string raw = "builtin.module()";
        const string typed = """
            module {
              func.func private @unused(!tsnet.value) -> !tsnet.value
              func.func @twice(%x: f64) -> f64 {
                %result = arith.addf %x, %x : f64
                return %result : f64
              }
            }
            """;
        using var assembly = new PEReader(new MemoryStream(session.CompileAssembly(typed, "TypedOnly", pipeline: raw, noDynamic: true)));
        if (!assembly.HasMetadata) throw new InvalidOperationException("Typed arithmetic did not emit an assembly");

        Reject("module { func.func @erased(%x: !tsnet.value) { return } }");
        Reject("module { func.func @array(%x: memref<1x!tsnet.value>) { return } }");
        Reject("module { func.func @optional(%x: !tsnet.optional_string) { return } }");
        const string external = """
            module {
              func.func private @external(f64) -> f64
              func.func @call(%x: f64) -> f64 {
                %value = func.call @external(%x) : (f64) -> f64
                return %value : f64
              }
            }
            """;
        Reject(external, new("Tsnet.Runtime", "", "Js", "GetNumber"));
        Reject(external, new("Tsnet.Runtime", "", "Js", "ToInt32"));
        Reject("module { func.func @main() { return } }", runtimeEntry: true);
        Console.WriteLine("PASS typed emission and rejection of dynamic storage, runtime calls, and entry points");

        void Reject(string source, MlirExternalBinding? externalBinding = null, bool runtimeEntry = false)
        {
            try
            {
                session.CompileAssembly(source, "Rejected",
                    externalBinding == null ? null : new Dictionary<string, MlirExternalBinding> { ["external"] = externalBinding },
                    pipeline: raw, entryFunction: runtimeEntry ? "main" : null, useRuntimeEntry: runtimeEntry, noDynamic: true);
            }
            catch (InvalidDataException error) when (error.Message.Contains("Dynamic code is disabled", StringComparison.Ordinal))
            {
                return;
            }
            throw new InvalidOperationException("A dynamic assembly passed typed-only validation");
        }
    }
}
