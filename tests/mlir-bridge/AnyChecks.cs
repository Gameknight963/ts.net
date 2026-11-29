using System.Runtime.Loader;

static class AnyChecks
{
    internal static void Check(string path)
    {
        var context = new AssemblyLoadContext("any conversion boundaries", isCollectible: true);
        try
        {
            var type = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetType("Program", true)!;
            T Bind<T>(string name) where T : Delegate => type.GetMethods().Single(m => m.Name.StartsWith(name + "_f", StringComparison.Ordinal)).CreateDelegate<T>();
            void Reject(Action action)
            {
                try { action(); throw new Exception("Invalid scalar assignment accepted"); }
                catch (InvalidCastException) { }
            }
            foreach (string name in new[] { "assignment", "initializer", "argument", "returned", "unused" })
            {
                var call = Bind<Func<object, double?>>(name);
                foreach (object value in new object[] { "bad", true, null! }) Reject(() => call(value));
                if (call(Js.Undefined) != (name == "unused" ? 1 : null)) throw new Exception("Missing numeric value became defined");
            }
            var conditional = Bind<Func<bool?, object, double?>>("conditional");
            Reject(() => conditional(false, "bad"));
            if (conditional(true, "unused") != 42) throw new Exception("Unselected conditional value was checked");
            Reject(() => Bind<Func<object, double?>>("arithmetic")("bad"));
            var boolean = Bind<Func<object, bool?>>("boolean");
            foreach (object value in new object[] { 1.0, "bad", null! }) Reject(() => boolean(value));
            if (boolean(Js.Undefined) != null || boolean(false) != false) throw new Exception("Boolean presence flag changed");
        }
        finally { context.Unload(); }
        Console.WriteLine("PASS checked implicit any conversions, missing flags and unused check effects");
    }
}
