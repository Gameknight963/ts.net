using System.Reflection;
using System.Runtime.Loader;

static class NumericPropertyChecks
{
    internal static void Check(string path)
    {
        var context = new AssemblyLoadContext("numeric property boundaries", isCollectible: true);
        try {
            var type = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetType("Program", true)!;
            object? Invoke(string name) {
                var method = type.GetMethods().Single(m => m.Name.StartsWith(name + "_f", StringComparison.Ordinal));
                return method.Invoke(null, method.GetParameters().Length == 0 ? [] : [Js.MlirFrameCreate(Js.Undefined)]);
            }
            foreach (string name in new[] { "wrongString", "wrongNull", "wrongProxy", "wrongStringReceiver", "unusedWrong" }) {
                try { Invoke(name); throw new Exception($"Invalid numeric property accepted: {name}"); }
                catch (TargetInvocationException error) when (error.InnerException is InvalidCastException) { }
            }
            if (Invoke("missing") != null) throw new Exception("Undefined numeric property lost its presence flag");
        }
        finally { context.Unload(); }
        Console.WriteLine("PASS checked numeric getter/proxy results, unused reads and missing values");
    }
}
