using System.Reflection;
using System.Runtime.Loader;

static class ArrayCallbackChecks
{
    internal static void Check(string path, bool predicates)
    {
        var context = new AssemblyLoadContext("unary array callbacks", isCollectible: true);
        try {
            var types = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetTypes();
            string[] names = predicates ? ["positive", "mutates", "marker", "maybe"] : ["twice", "identity", "mutate", "missing"];
            foreach (string name in names) {
                var type = types.Single(t => t.Name.StartsWith("__number1_callback_" + name + "_f", StringComparison.Ordinal));
                var function = (JsFunction)Activator.CreateInstance(type, [null, null, null, name, 1, "", false])!;
                bool packed = name is "twice" or "identity";
                bool pure = packed || name == "positive";
                if (!function.SupportsArrayNumber() || function.SupportsNumberResult() == predicates ||
                    function.HasPureNumericBody() != pure || function.SupportsPackedArrayNumberResult() != packed)
                    throw new Exception("Unexpected array callback capabilities for " + name);
                if (packed && function.InvokePackedArrayNumberResult(7, 5) != (name == "twice" ? 14 : 7))
                    throw new Exception("Wrong packed callback output for " + name);
                if (name == "positive" && (!function.InvokeArrayNumberTruth(Js.Undefined, 7, 5, Js.Undefined) ||
                    function.InvokeArrayNumberTruth(Js.Undefined, double.NaN, 5, Js.Undefined) ||
                    !ReferenceEquals(function.InvokeArrayNumber(Js.Undefined, 7, 5, Js.Undefined), Js.BoxBoolean(true))))
                    throw new Exception("Wrong boolean predicate or boxed result");
            }
        } finally { context.Unload(); }
        Console.WriteLine(predicates ? "PASS only pure unary predicates use the unboxed boolean path"
            : "PASS only pure unary callbacks with present results use packed numbers");
    }

    internal static void CheckPackedPairs(string path)
    {
        var context = new AssemblyLoadContext("packed numeric pairs", isCollectible: true);
        try {
            var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(path));
            var program = assembly.GetType("Program", throwOnError: true)!;
            var types = assembly.GetTypes();
            foreach (string name in new[] { "project", "indexOnly", "identity", "optionalResult", "mutate", "optionalIndex" }) {
                var type = types.Single(t => t.Name.StartsWith("__number_pair_callback_" + name + "_f", StringComparison.Ordinal));
                var function = (JsFunction)Activator.CreateInstance(type, [null, null, name, 2, "", false])!;
                if (name == "optionalIndex") {
                    if (function.InvokeNumber2(5, null) != -95) throw new Exception("Missing index reached a packed callback");
                    continue;
                }
                bool packed = name is "project" or "indexOnly" or "identity";
                if (function.SupportsPackedArrayNumberResult() != packed || function.HasPureNumericBody() != packed)
                    throw new Exception("Unexpected packed callback capabilities for " + name);
                if (!packed) continue;
                var raw = program.GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                    .Single(method => method.Name.StartsWith(name + "_f", StringComparison.Ordinal) &&
                        method.Name.EndsWith("_array_numeric", StringComparison.Ordinal))
                    .CreateDelegate<Func<double, double, double>>();
                double expected = name == "project" ? 13 : name == "indexOnly" ? 3 : 5;
                if (raw(5, 3) != expected || function.InvokePackedArrayNumberResult(5, 3) != expected)
                    throw new Exception("Wrong packed value or index for " + name);
            }
        } finally { context.Unload(); }
        Console.WriteLine("PASS packed pair callbacks use raw values and preserve missing arguments");
    }
}
