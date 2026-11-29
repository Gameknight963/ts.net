using System.Runtime.Loader;

static class PrivateChecks
{
    internal static void Check(string path)
    {
        var context = new AssemblyLoadContext("private boundaries", isCollectible: true);
        try
        {
            var type = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetType("Program", true)!;
            T Bind<T>(string name) where T : Delegate => type.GetMethods().Single(m => m.Name.StartsWith(name + "_f", StringComparison.Ordinal)).CreateDelegate<T>();
            void Reject(Action action, string message)
            {
                try { action(); throw new Exception("Invalid private receiver was accepted"); }
                catch (Exception error) when (Js.Get(Js.CaughtValue(error), "name") is string name && name == "TypeError" &&
                    Js.Get(Js.CaughtValue(error), "message") is string detail && detail.Contains(message, StringComparison.Ordinal)) { }
            }
            foreach (string name in new[] { "wrongField", "wrongMethod", "wrongAccessor", "staticBrand" })
                Reject(() => Bind<Func<object, double?>>(name)(Js.MlirFrameCreate(Js.Undefined)), "Receiver does not declare this private member");
            Reject(() => Bind<Func<object, bool?>>("primitive")(Js.MlirFrameCreate(Js.Undefined)), "Private member receiver must be an object");
            Reject(() => Bind<Func<object, object>>("wrongAuto")(Js.MlirFrameCreate(Js.Undefined)), "Auto-accessor backing storage is not initialized");
        }
        finally { context.Unload(); }
        Console.WriteLine("PASS private field/method/accessor/static/primitive brands and borrowed instance auto-accessor checks");
    }
}
