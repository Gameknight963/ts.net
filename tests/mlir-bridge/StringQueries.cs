using System.Runtime.Loader;
using Tsnet.Mlir;

static class StringQueries
{
    internal static void Check()
    {
        const string source = """
            module {
              func.func @compare(%a:!tsnet.string,%b:!tsnet.string)->i32 {
                %x="tsnet.string_compare"(%a,%b):(!tsnet.string,!tsnet.string)->i32
                %y="tsnet.string_compare"(%a,%b):(!tsnet.string,!tsnet.string)->i32
                %r=arith.addi %x,%y:i32
                return %r:i32
              }
              func.func @equal(%a:!tsnet.string,%b:!tsnet.string)->i1 {
                %x="tsnet.string_equal"(%a,%b):(!tsnet.string,!tsnet.string)->i1
                %y="tsnet.string_equal"(%a,%b):(!tsnet.string,!tsnet.string)->i1
                %r=arith.andi %x,%y:i1
                return %r:i1
              }
              func.func @length(%a:!tsnet.string)->f64 {
                %x="tsnet.string_length"(%a):(!tsnet.string)->f64
                %y="tsnet.string_length"(%a):(!tsnet.string)->f64
                %r=arith.addf %x,%y:f64
                return %r:f64
              }
            }
            """;
        using var session = new MlirSession();
        var before = session.OptimizeSnapshot(source, "builtin.module()");
        var after = session.OptimizeSnapshot(source);
        foreach (string name in new[] { "tsnet.string_equal", "tsnet.string_compare", "tsnet.string_length" })
        {
            int Count(MlirModuleSnapshot m) => m.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Operations).Count(o => o.Name == name);
            if (Count(before) != 2 || Count(after) != 1) throw new Exception("Stock CSE did not share " + name);
        }
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("string queries", isCollectible: true);
            try
            {
                using var stream = new MemoryStream(session.CompileAssembly(source, "StringQueries", pipeline: pipeline));
                var type = context.LoadFromStream(stream).GetType("Program")!;
                var equal = type.GetMethod("equal")!.CreateDelegate<Func<string, string, bool>>();
                var compare = type.GetMethod("compare")!.CreateDelegate<Func<string, string, int>>();
                var length = type.GetMethod("length")!.CreateDelegate<Func<string, double>>();
                string[] values = ["", "a", "b", "a\0b", "\ud800", "\ufffd", "\uE000", "\U00010000", "e\u0301", "é"];
                foreach (string a in values)
                {
                    if (length(a) != a.Length * 2) throw new Exception("UTF16 length changed");
                    foreach (string b in values)
                        if (equal(a, b) != string.Equals(a, b, StringComparison.Ordinal) || compare(a, b) != unchecked(string.CompareOrdinal(a, b) * 2))
                            throw new Exception("Ordinal string query changed");
                }
            }
            finally { context.Unload(); }
        }
        CheckTrimmedEquality(session);
        Console.WriteLine("PASS typed string queries and stock common-expression elimination");
    }

    static void CheckTrimmedEquality(MlirSession session)
    {
        const string source = """
            module {
              func.func private @__tsnet_trim_text(!tsnet.string) -> !tsnet.string
              func.func private @__tsnet_trimmed_text_equals(!tsnet.string, !tsnet.string) -> i1
              func.func @equal(%a: !tsnet.optional_string, %b: !tsnet.optional_string, %trim: i1) -> i1 {
                %x = "tsnet.string_payload"(%a) : (!tsnet.optional_string) -> !tsnet.string
                %y = "tsnet.string_payload"(%b) : (!tsnet.optional_string) -> !tsnet.string
                %xd = "tsnet.string_defined"(%a) : (!tsnet.optional_string) -> i1
                %yd = "tsnet.string_defined"(%b) : (!tsnet.optional_string) -> i1
                cf.cond_br %trim, ^trim, ^compare(%x, %xd, %y, %yd : !tsnet.string, i1, !tsnet.string, i1)
              ^trim:
                %tx = call @__tsnet_trim_text(%x) : (!tsnet.string) -> !tsnet.string
                %ty = call @__tsnet_trim_text(%y) : (!tsnet.string) -> !tsnet.string
                %true = arith.constant true
                cf.br ^compare(%tx, %true, %ty, %true : !tsnet.string, i1, !tsnet.string, i1)
              ^compare(%left: !tsnet.string, %ld: i1, %right: !tsnet.string, %rd: i1):
                %l = "tsnet.string_pack"(%left, %ld) : (!tsnet.string, i1) -> !tsnet.optional_string
                %r = "tsnet.string_pack"(%right, %rd) : (!tsnet.string, i1) -> !tsnet.optional_string
                %lp = "tsnet.string_payload"(%l) : (!tsnet.optional_string) -> !tsnet.string
                %rp = "tsnet.string_payload"(%r) : (!tsnet.optional_string) -> !tsnet.string
                %same = "tsnet.string_equal"(%lp, %rp) : (!tsnet.string, !tsnet.string) -> i1
                %both = arith.andi %ld, %rd : i1
                %either = arith.ori %ld, %rd : i1
                %invert = arith.constant true
                %neither = arith.xori %either, %invert : i1
                %equal = arith.select %both, %same, %neither : i1
                return %equal : i1
              }
              func.func @escape(%a: !tsnet.optional_string, %b: !tsnet.optional_string) -> i1 {
                %x = "tsnet.string_payload"(%a) : (!tsnet.optional_string) -> !tsnet.string
                %y = "tsnet.string_payload"(%b) : (!tsnet.optional_string) -> !tsnet.string
                %tx = call @__tsnet_trim_text(%x) : (!tsnet.string) -> !tsnet.string
                %ty = call @__tsnet_trim_text(%y) : (!tsnet.string) -> !tsnet.string
                %same = "tsnet.string_equal"(%tx, %ty) : (!tsnet.string, !tsnet.string) -> i1
                %length = "tsnet.string_length"(%tx) : (!tsnet.string) -> f64
                %zero = arith.constant 0.0 : f64
                %nonempty = arith.cmpf ogt, %length, %zero : f64
                %result = arith.andi %same, %nonempty : i1
                return %result : i1
              }
            }
            """;
        const string pass = "builtin.module(tsnet-string-scans{allow-scans=false fold-trim-equality=true},canonicalize)";
        string optimized = session.Optimize(source, pass);
        int escape = optimized.IndexOf("func.func @escape(", StringComparison.Ordinal);
        if (escape < 0 || !optimized[..escape].Contains("call @__tsnet_trimmed_text_equals(") ||
            optimized[..escape].Contains("call @__tsnet_trim_text("))
            throw new Exception("Trimmed comparison did not remove both allocations at the join");
        if (optimized[escape..].Contains("call @__tsnet_trimmed_text_equals(") ||
            !optimized[escape..].Contains("call @__tsnet_trim_text("))
            throw new Exception("Trimmed equality discarded text that also feeds a length query");

        var context = new AssemblyLoadContext("trimmed equality", isCollectible: true);
        try
        {
            Func<string?, string?, bool, bool> Load(string assembly, string trimMethod)
            {
                var bindings = new Dictionary<string, MlirExternalBinding> {
                    ["__tsnet_trim_text"] = new("Tsnet.Runtime", "", "Js", trimMethod),
                    ["__tsnet_trimmed_text_equals"] = new("Tsnet.Runtime", "", "Js", "MlirTrimmedTextEquals")
                };
                using var image = new MemoryStream(session.CompileAssembly(source, assembly, bindings, noDynamic: true));
                return context.LoadFromStream(image).GetType("Program")!.GetMethod("equal")!
                    .CreateDelegate<Func<string?, string?, bool, bool>>();
            }
            var equal = Load("TrimEquality", "MlirTrimText");
            if (!equal("\ufeffa\u00a0", " a\t", true) || equal("\u0085a ", "a", true) ||
                !equal(null, " ", true) || equal(null, "", false) || !equal(null, null, false) ||
                !equal("a", "a", false) || equal(" a", "a ", false))
                throw new Exception("Trimmed equality changed string contents or presence");

            var rebound = Load("ReboundTrim", "MlirTrimStartText");
            if (rebound(" a ", "a", true)) throw new Exception("The optimizer bypassed a caller's trim binding");
        }
        finally { context.Unload(); }
    }
}
