using System.Runtime.Loader;

static class AssertionChecks
{
    internal static void Check(string path)
    {
        var context = new AssemblyLoadContext("assertion boundary checks", isCollectible: true);
        try
        {
            var type = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetType("Program", true)!;
            T Bind<T>(string name) where T : Delegate => type.GetMethods().Single(m => m.Name.StartsWith(name + "_f", StringComparison.Ordinal)).CreateDelegate<T>();
            if (Bind<Func<object>>("representation")() is not double value || !double.IsNaN(value))
                throw new Exception("Inferred generic string result lost numeric NaN");
            void Reject(Action action)
            {
                try { action(); throw new Exception("Incompatible assertion was accepted"); }
                catch (InvalidCastException) { }
            }
            Reject(() => Bind<Func<double?>>("badNumber")());
            Reject(() => Bind<Func<bool?>>("badBoolean")());
            Reject(() => Bind<Func<object>>("badString")());
            if (Bind<Func<object>>("nullString")() != null) throw new Exception("Reference assertion lost null");
            Reject(() => Bind<Func<object>>("badDeferredString")());
        }
        finally { context.Unload(); }
        Console.WriteLine("PASS checked scalar assertions in general string mode and inferred generic NaN");
    }
}
