using System.Runtime.Loader;

static class UnaryArrayCallbackChecks
{
    internal static void Check(string path)
    {
        var context = new AssemblyLoadContext("unary array callbacks", isCollectible: true);
        try {
            var types = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetTypes();
            foreach (string name in new[] { "twice", "identity", "mutate", "missing" }) {
                var type = types.Single(t => t.Name.StartsWith("__number1_callback_" + name + "_f", StringComparison.Ordinal));
                var function = (JsFunction)Activator.CreateInstance(type, [null, null, null, name, 1, "", false])!;
                bool packed = name is "twice" or "identity";
                if (!function.SupportsArrayNumber() || !function.SupportsNumberResult() ||
                    function.HasPureNumericBody() != packed || function.SupportsPackedArrayNumberResult() != packed)
                    throw new Exception("Unexpected array callback capabilities for " + name);
                if (packed && function.InvokePackedArrayNumberResult(7, 5) != (name == "twice" ? 14 : 7))
                    throw new Exception("Wrong packed callback output for " + name);
            }
        } finally { context.Unload(); }
        Console.WriteLine("PASS only pure unary callbacks with present results use packed numbers");
    }
}
