using System.Runtime.Loader;

static class ParameterChecks
{
    internal static void Check(string path)
    {
        var context = new AssemblyLoadContext("parameter boundary checks", isCollectible: true);
        try
        {
            var type = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetType("Program", true)!;
            var missing = type.GetMethods().Single(m => m.Name.StartsWith("numberMissing_f", StringComparison.Ordinal)).CreateDelegate<Func<double?>>();
            if (missing() != 1) throw new Exception("Sparse spread did not activate numeric default");
            var bad = type.GetMethods().Single(m => m.Name.StartsWith("badSpread_f", StringComparison.Ordinal)).CreateDelegate<Func<double?>>();
            try { bad(); throw new Exception("Incompatible numeric spread crossed checked scalar boundary"); }
            catch (InvalidCastException) { }
        }
        finally { context.Unload(); }
        Console.WriteLine("PASS sparse spread/default and incompatible checked scalar spread boundary");
    }
}
