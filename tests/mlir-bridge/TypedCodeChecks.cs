using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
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
        Reject("module { func.func @erased_delegate(%x: !tsnet.clr_delegate<(!tsnet.value) -> f64>) { return } }");
        Reject("module { func.func @erased_delegate(%x: !tsnet.clr_delegate<() -> !tsnet.value>) { return } }");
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
        CheckDelegates(session);
        Console.WriteLine("PASS typed emission and rejection of dynamic storage, runtime calls, and entry points");

        void Reject(string source, MlirExternalBinding? externalBinding = null, bool runtimeEntry = false)
        {
            try
            {
                session.CompileAssembly(source, "Rejected",
                    externalBinding == null ? null : new Dictionary<string, MlirExternalBinding> { ["external"] = externalBinding },
                    pipeline: raw, entryFunction: runtimeEntry ? "main" : null, useRuntimeEntry: runtimeEntry, noDynamic: true);
            }
            catch (MlirTypedRejectionException)
            {
                return;
            }
            throw new InvalidOperationException("A dynamic assembly passed typed-only validation");
        }
    }

    static void CheckDelegates(MlirSession session)
    {
        const string record = "!tsnet.clr_record<{value = f64}>";
        const string binary = "!tsnet.clr_delegate<(" + record + ", f64) -> f64>";
        const string action = "!tsnet.clr_delegate<(" + record + ", f64) -> ()>";
        const string source = $$"""
            module {
              func.func private @add(%entry: {{record}}, %extra: f64) -> f64 {
                %value = "tsnet.clr_record_read"(%entry) {field = "value"} : ({{record}}) -> f64
                %result = arith.addf %value, %extra : f64
                return %result : f64
              }
              func.func private @subtract(%entry: {{record}}, %extra: f64) -> f64 {
                %value = "tsnet.clr_record_read"(%entry) {field = "value"} : ({{record}}) -> f64
                %result = arith.subf %value, %extra : f64
                return %result : f64
              }
              func.func private @write(%entry: {{record}}, %value: f64) {
                "tsnet.clr_record_write"(%entry, %value) {field = "value"} : ({{record}}, f64) -> ()
                return
              }
              func.func private @invoke(%callback: {{binary}}, %entry: {{record}}, %extra: f64) -> f64 {
                %result = "tsnet.clr_delegate_call"(%callback, %entry, %extra) : ({{binary}}, {{record}}, f64) -> f64
                return %result : f64
              }
              func.func @run(%negate: i1) -> f64 {
                %entry = "tsnet.clr_record_new"() : () -> {{record}}
                %set = "tsnet.clr_delegate"() {callee = @write} : () -> {{action}}
                %six = arith.constant 6.0 : f64
                "tsnet.clr_delegate_call"(%set, %entry, %six) : ({{action}}, {{record}}, f64) -> ()
                %plus = "tsnet.clr_delegate"() {callee = @add} : () -> {{binary}}
                %minus = "tsnet.clr_delegate"() {callee = @subtract} : () -> {{binary}}
                %select = arith.select %negate, %minus, %plus : {{binary}}
                %index = arith.constant 0 : index
                %local = "tsnet.local"() : () -> memref<1x{{binary}}>
                memref.store %select, %local[%index] : memref<1x{{binary}}>
                %callback = memref.load %local[%index] : memref<1x{{binary}}>
                %two = arith.constant 2.0 : f64
                %result = func.call @invoke(%callback, %entry, %two) : ({{binary}}, {{record}}, f64) -> f64
                return %result : f64
              }
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("TypedDelegates", isCollectible: true);
            try
            {
                var bytes = session.CompileAssembly(source, "TypedDelegates", pipeline: pipeline, noDynamic: true);
                var assembly = context.LoadFromStream(new MemoryStream(bytes));
                var run = assembly.GetType("Program", true)!.GetMethod("run")!.CreateDelegate<Func<bool, double>>();
                if (run(false) != 8 || run(true) != 4)
                    throw new InvalidOperationException("Typed delegates did not dispatch or preserve the write");
            }
            finally { context.Unload(); }
        }
        RejectNative(source.Replace("callee = @add", "callee = @write", StringComparison.Ordinal), "matching signature");
        RejectNative(source.Replace($"(%callback, %entry, %extra) : ({binary}, {record}, f64)",
                           $"(%callback, %entry) : ({binary}, {record})", StringComparison.Ordinal),
            "matching the delegate signature");

        void RejectNative(string text, string diagnostic)
        {
            try
            {
                session.CompileAssembly(text, "InvalidDelegate", pipeline: "builtin.module()", noDynamic: true);
            }
            catch (MlirException error) when (error.Diagnostics.Contains(diagnostic, StringComparison.Ordinal))
            {
                return;
            }
            throw new InvalidOperationException("Invalid delegate passed the MLIR verifier");
        }
    }
}
