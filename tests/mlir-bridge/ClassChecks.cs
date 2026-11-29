using System.Runtime.Loader;

static class ClassChecks
{
    internal static void Check(string path)
    {
        var context = new AssemblyLoadContext("class boundaries", isCollectible: true);
        try
        {
            var type = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetType("Program", true)!;
            var temporal = type.GetMethods().Single(m => m.Name.StartsWith("temporal_f", StringComparison.Ordinal)).CreateDelegate<Func<object, object>>();
            try { temporal(Js.MlirFrameCreate(Js.Undefined)); throw new Exception("Computed class key bypassed class-name TDZ"); }
            catch (InvalidOperationException error) when (error.Message.Contains("before initialization")) { }
        }
        finally { context.Unload(); }
        Console.WriteLine("PASS computed class key preserves class-name TDZ");
    }
}
