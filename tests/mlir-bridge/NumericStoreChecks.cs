using System.Reflection;
using System.Runtime.Loader;

static class NumericStoreChecks
{
    internal static void Check(string path)
    {
        var context = new AssemblyLoadContext("numeric store boundaries", isCollectible: true);
        try {
            var type = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetType("Program", true)!;
            foreach (string name in new[] { "nullStore", "undefinedStore", "nullKeyStore" }) {
                var method = type.GetMethods().Single(m => System.Text.RegularExpressions.Regex.IsMatch(m.Name, "^" + name + "_f[0-9]+$"));
                try {
                    method.Invoke(null, method.GetParameters().Length == 0 ? [] : [Js.MlirFrameCreate(Js.Undefined)]);
                    throw new Exception("Nullish numeric store succeeded: " + name);
                }
                catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException failure &&
                    failure.Message == "Cannot write property of null or undefined") { }
            }
        } finally { context.Unload(); }
        Console.WriteLine("PASS numeric store nullish errors and key coercion guard");
    }
}
