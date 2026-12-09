using System.Runtime.Loader;
using Tsnet.Mlir;

static class ScalarProjectionLoops
{
    static string Function(string name, string body) => $$"""
        func.func @{{name}}() -> f64 {
          %zero = arith.constant 0.0 : f64
          %one = arith.constant 1.0 : f64
          %three = arith.constant 3.0 : f64
          %seven = arith.constant 7.0 : f64
          %true = arith.constant true
          %a = "tsnet.string_constant"() {value = "a"} : () -> !tsnet.string
          %bbb = "tsnet.string_constant"() {value = "bbb"} : () -> !tsnet.string
          cf.br ^loop(%zero, %zero : f64, f64)
        ^loop(%i: f64, %sum: f64):
          %below = arith.cmpf olt, %i, %three : f64
          cf.cond_br %below, ^body, ^exit
        ^body:
          %flag = arith.cmpf olt, %i, %one : f64
          {{body}}
          %nextsum = arith.addf %sum, %term : f64
          %next = arith.addf %i, %one : f64
          cf.br ^loop(%next, %nextsum : f64, f64)
        ^exit:
          return %sum : f64
        }
        """;
    internal static void Check()
    {
        const string Select = "%term = arith.select %projected, %one, %zero : f64";
        var cases = new (string Name, string Body, double Expected)[] {
            ("number_payload", """
                %value = arith.addf %i, %seven : f64
                %packed = "tsnet.number_pack"(%value, %true) : (f64, i1) -> !tsnet.number
                %term = "tsnet.number_payload"(%packed) : (!tsnet.number) -> f64
                """, 24),
            ("number_defined", """
                %packed = "tsnet.number_pack"(%i, %flag) : (f64, i1) -> !tsnet.number
                %projected = "tsnet.number_defined"(%packed) : (!tsnet.number) -> i1
                """ + "\n" + Select, 1),
            ("boolean_payload", """
                %packed = "tsnet.boolean_pack"(%flag, %true) : (i1, i1) -> !tsnet.optional_boolean
                %projected = "tsnet.boolean_payload"(%packed) : (!tsnet.optional_boolean) -> i1
                """ + "\n" + Select, 1),
            ("boolean_defined", """
                %packed = "tsnet.boolean_pack"(%true, %flag) : (i1, i1) -> !tsnet.optional_boolean
                %projected = "tsnet.boolean_defined"(%packed) : (!tsnet.optional_boolean) -> i1
                """ + "\n" + Select, 1),
            ("string_payload", """
                %value = arith.select %flag, %a, %bbb : !tsnet.string
                %packed = "tsnet.string_pack"(%value, %true) : (!tsnet.string, i1) -> !tsnet.optional_string
                %projected = "tsnet.string_payload"(%packed) : (!tsnet.optional_string) -> !tsnet.string
                %term = "tsnet.string_length"(%projected) : (!tsnet.string) -> f64
                """, 7),
            ("string_defined", """
                %packed = "tsnet.string_pack"(%a, %flag) : (!tsnet.string, i1) -> !tsnet.optional_string
                %projected = "tsnet.string_defined"(%packed) : (!tsnet.optional_string) -> i1
                """ + "\n" + Select, 1)
        };
        string source = "module {\n" + string.Join("\n", cases.Select(c => Function(c.Name, c.Body))) + "\n}";
        using var session = new MlirSession();
        foreach (string pipeline in new[] { "builtin.module()", "builtin.module(sccp)", MlirSession.DefaultPipeline }) {
            var context = new AssemblyLoadContext("scalar projection loops", isCollectible: true);
            try {
                using var stream = new MemoryStream(session.CompileAssembly(source, "ProjectionLoops", pipeline: pipeline));
                var type = context.LoadFromStream(stream).GetType("Program", true)!;
                foreach (var test in cases) {
                    double actual = type.GetMethod(test.Name)!.CreateDelegate<Func<double>>()();
                    if (actual != test.Expected)
                        throw new Exception($"{test.Name} loop: expected {test.Expected}, got {actual}; pipeline {pipeline}");
                }
            }
            finally { context.Unload(); }
        }
        CheckIntegerCarries(session);
        Console.WriteLine("PASS loop-varying scalar payloads and presence flags under empty, SCCP-only and default pipelines");
    }

    static void CheckIntegerCarries(MlirSession session)
    {
        static string Merge(string name, string initial) => $$"""
            func.func @{{name}}(%choice: i1, %input: i32) -> (i32, f64) {
              %first = arith.constant {{initial}} : f64
              %second = arith.sitofp %input : i32 to f64
              cf.cond_br %choice, ^join(%first : f64), ^join(%second : f64)
            ^join(%state: f64):
              %bits = call @__tsnet_int32(%state) : (f64) -> i32
              return %bits, %state : i32, f64
            }
            """;

        const string declaration = "func.func private @__tsnet_int32(f64) -> i32";
        const string pipeline = "builtin.module(tsnet-narrow-integer-carries)";
        string normal = session.Optimize($"module {{\n{declaration}\n{Merge("merge", "-8.0")}\n}}", pipeline);
        if (normal.Contains("call @__tsnet_int32") ||
            normal.Split("arith.sitofp", StringSplitOptions.None).Length - 1 < 2)
            throw new Exception("Expected both edges to carry integers while retaining the floating result");
        foreach (string initial in new[] { "-0.0", "0.5" }) {
            string mixed = session.Optimize($"module {{\n{declaration}\n{Merge("merge", initial)}\n}}", pipeline);
            if (!mixed.Contains("call @__tsnet_int32"))
                throw new Exception($"Expected the floating path to preserve {initial}");
        }
    }
}
