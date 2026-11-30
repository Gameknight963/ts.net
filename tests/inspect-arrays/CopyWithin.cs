using System.Reflection;

static class CopyWithinChecks
{
    internal static void Run()
    {
        var copy = typeof(JsArray).GetMethod("TryCopyWithin", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<JsArray, long, long, long, bool>>();
        object item = new();
        var a = new JsArray(new[] {item, JsArray.HoleValue(), Js.Undefined, null});
        if (!copy(a, 0, 1, 3) || !ReferenceEquals(a.ElementAt(1), item) || a.HasElement(2) ||
            !a.HasElement(3) || !Js.IsUndefined(a.ElementAt(3))) throw new Exception("Bulk copy changed holes or references");
        if (!copy(a, 1, 0, 3) || !ReferenceEquals(a.ElementAt(0), item) || a.HasElement(1))
            throw new Exception("Overlapping left copy failed");
        foreach (var range in new (long, long, long)[] {(-1,0,1),(0,-1,1),(0,0,-1),(0,0,0),(0,0,long.MaxValue),(4,0,1),(0,4,1)})
            if (copy(a, range.Item1, range.Item2, range.Item3)) throw new Exception("Invalid range accepted");
        if (copy(new JsArray(10000), 5000, 0, 1) || copy(new Derived(), 0, 0, 1) ||
            copy(new NumberArray(1), 0, 0, 1)) throw new Exception("Unsupported storage accepted");
        a.SetLength(1);
        if (copy(a, 0, 1, 1)) throw new Exception("Truncated destination accepted");
        var sparse = new JsArray(10000);
        sparse.SetAt(0, item); sparse.SetAt(20000, item);
        if (!copy(sparse, 0, 2, 2) || !ReferenceEquals(sparse.ElementAt(2), item) ||
            sparse.HasElement(3) || !ReferenceEquals(sparse.ElementAt(20000), item))
            throw new Exception("Dense copying changed distant sparse elements");
        Console.WriteLine("PASS guarded ordinary-array copying, overlap, holes, aliases and storage fallbacks");
    }
    sealed class Derived() : JsArray(new object[] {1d});
}
