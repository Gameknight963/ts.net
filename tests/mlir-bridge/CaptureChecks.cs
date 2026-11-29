using System.Runtime.Loader;

static class CaptureChecks
{
    internal static void Boundaries(string path)
    {
        var context = new AssemblyLoadContext("capture boundaries", isCollectible: true);
        try
        {
            var type = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetType("Program", true)!;
            T Bind<T>(string name) where T : Delegate => type.GetMethods().Single(m => m.Name.StartsWith(name + "_f", StringComparison.Ordinal)).CreateDelegate<T>();
            void Reject(Action action)
            {
                try { action(); throw new Exception("Uninitialized captured binding was observable"); }
                catch (InvalidOperationException error) when (error.Message.Contains("before initialization")) { }
            }
            Reject(() => Bind<Func<object, object>>("temporal")(Js.MlirFrameCreate(Js.Undefined)));
            Reject(() => Bind<Func<object, double?>>("writeTemporal")(Js.MlirFrameCreate(Js.Undefined)));
            Reject(() => Bind<Func<object, object, double?, object>>("defaultTemporal")(Js.MlirFrameCreate(Js.Undefined), Js.Undefined, null));
            if (!ReferenceEquals(Bind<Func<object, object>>("variableHoist")(Js.MlirFrameCreate(Js.Undefined)), Js.Undefined))
                throw new Exception("Captured var was not initialized to undefined");
        }
        finally { context.Unload(); }
        Console.WriteLine("PASS captured read/write/default TDZ and var hoisting");
    }

    internal static void Roots(string path)
    {
        var context = new AssemblyLoadContext("capture roots", isCollectible: true);
        var console = Js.BuiltinNamespace("console");
        var previous = Js.Get(console, "log");
        var functions = new List<JsFunction>();
        try
        {
            Js.Set(console, "log", new JsFunction((FunctionBody)(args => { functions.Add((JsFunction)args[0]); return Js.Undefined; }), null, "capture", 1));
            var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(path));
            var run = assembly.EntryPoint!.CreateDelegate<Func<int>>();
            if (run() != 0 || run() != 0 || functions.Count != 2 || ReferenceEquals(functions[0], functions[1]) ||
                functions[0].InvokeNumber0() != 1 || functions[0].InvokeNumber0() != 2 || functions[1].InvokeNumber0() != 1)
                throw new Exception("Separate entry runs shared captured root state");
            var initialize = assembly.GetType("Program", true)!.GetMethod("__tsnet_initialize")!.CreateDelegate<Func<object>>();
            object first = Js.Undefined, second = Js.Undefined;
            if (Js.Run(() => first = initialize()) != 0 || Js.Run(() => second = initialize()) != 0 ||
                ReferenceEquals(first, second) || !ReferenceEquals(Js.MlirFrameRoot(first), first) || !ReferenceEquals(Js.MlirFrameRoot(second), second) ||
                functions.Count != 4 || functions[2].InvokeNumber0() != 1 || functions[2].InvokeNumber0() != 2 || functions[3].InvokeNumber0() != 1)
                throw new Exception("Source initialization did not return independent entry roots");
        }
        finally { Js.Set(console, "log", previous); context.Unload(); }
        Console.WriteLine("PASS entry runs and source initialization retain independent captured roots");
    }

    internal static void RuntimeCells()
    {
        object root = Js.MlirFrameCreate(Js.Undefined), child = Js.MlirFrameCreate(root);
        if (!ReferenceEquals(Js.MlirFrameRoot(child), root)) throw new Exception("Wrong lexical root");
        Js.MlirFrameDeclare(child, 1, Js.Undefined, false, true);
        try { Js.MlirFrameRead(child, 1); throw new Exception("Uninitialized cell read"); } catch (InvalidOperationException) { }
        Js.MlirFrameWrite(child, 1, 3.0, true);
        try { Js.MlirFrameWrite(child, 1, 4.0, false); throw new Exception("Constant cell write"); } catch (InvalidOperationException) { }
        var value = new JsDynamicObject();
        Js.MlirFrameDeclare(child, 2, value, true, false);
        var clone = Js.MlirFrameClone(child);
        if (!ReferenceEquals(Js.MlirFrameRead(clone, 2), value)) throw new Exception("Cloning changed referenced value identity");
        Js.MlirFrameWrite(clone, 2, 9.0, false);
        if (!ReferenceEquals(Js.MlirFrameRead(child, 2), value)) throw new Exception("Cloned frames shared mutable cells");
        Console.WriteLine("PASS lexical cell initialization, const and shallow-value/deep-cell cloning");
    }
}
