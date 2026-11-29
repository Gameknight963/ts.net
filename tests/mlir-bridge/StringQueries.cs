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
        Console.WriteLine("PASS typed string queries and stock common-expression elimination");
    }
}
