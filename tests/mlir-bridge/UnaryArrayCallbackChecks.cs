using System.Runtime.Loader;

static class UnaryArrayCallbackChecks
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
}
