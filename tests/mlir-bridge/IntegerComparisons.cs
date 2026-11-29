using System.Runtime.Loader;
using Tsnet.Mlir;

static class IntegerComparisons
{
    static bool Expected(long a, long b, int predicate, int width)
    {
        ulong mask = width == 64 ? ulong.MaxValue : (1UL << width) - 1;
        ulong ua = unchecked((ulong)a) & mask, ub = unchecked((ulong)b) & mask;
        return predicate switch
        {
            0 => a == b, 1 => a != b, 2 => a < b, 3 => a <= b, 4 => a > b, 5 => a >= b,
            6 => ua < ub, 7 => ua <= ub, 8 => ua > ub, _ => ua >= ub
        };
    }
    internal static void Check()
    {
        string[] predicates = ["eq", "ne", "slt", "sle", "sgt", "sge", "ult", "ule", "ugt", "uge"];
        using var session = new MlirSession();
        foreach (var (type, width) in new[] { ("i1", 1), ("i32", 32), ("i64", 64), ("index", 64) })
        {
            string source = "module {" + string.Join("\n", predicates.Select((p, i) =>
                $"func.func @compare{i}(%a:{type},%b:{type})->i1 {{ %r=arith.cmpi {p}, %a,%b:{type} return %r:i1 }}")) + "}";
            foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
            {
                var context = new AssemblyLoadContext("integer comparisons", isCollectible: true);
                try
                {
                    using var stream = new MemoryStream(session.CompileAssembly(source, "IntegerComparisons", pipeline: pipeline));
                    var program = context.LoadFromStream(stream).GetType("Program")!;
                    long[] values = width switch { 1 => [0, -1], 32 => [0, 1, -1, int.MinValue, int.MaxValue], _ => [0, 1, -1, long.MinValue, long.MaxValue, 4294967296] };
                    for (int i = 0; i < predicates.Length; i++)
                    {
                        var method = program.GetMethod("compare" + i)!;
                        Func<long, long, bool> compare;
                        if (width == 1)
                        {
                            var invoke = method.CreateDelegate<Func<bool, bool, bool>>(); compare = (a, b) => invoke(a != 0, b != 0);
                        }
                        else if (width == 32)
                        {
                            var invoke = method.CreateDelegate<Func<int, int, bool>>(); compare = (a, b) => invoke((int)a, (int)b);
                        }
                        else compare = method.CreateDelegate<Func<long, long, bool>>();
                        foreach (long a in values) foreach (long b in values)
                            if (compare(a, b) != Expected(a, b, i, width))
                                throw new Exception($"{type} {predicates[i]} changed for {a}, {b}");
                    }
                }
                finally { context.Unload(); }
            }
        }
        Console.WriteLine("PASS signed/unsigned integer and boolean comparison predicates");
    }
}
