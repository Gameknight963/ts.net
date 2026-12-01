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
        static void Fails<T>(Action action) where T : Exception
        {
            try { action(); } catch (T) { return; }
            throw new Exception("Expected lexical operation to throw " + typeof(T).Name);
        }
        Fails<InvalidOperationException>(() => Js.MlirFrameRead(root, 0));
        var emptyClone = Js.MlirFrameClone(root);
        if (ReferenceEquals(emptyClone, root) || !ReferenceEquals(Js.MlirFrameRoot(emptyClone), emptyClone))
            throw new Exception("Cloning an empty root changed its identity or parent");
        Js.MlirFrameDeclare(root, 0, null!, true, false);
        if (Js.MlirFrameRead(child, 0) != null) throw new Exception("Symbol zero or null captured value was lost");
        var singleClone = Js.MlirFrameClone(root);
        Js.MlirFrameWrite(singleClone, 0, 5.0, false);
        if (Js.MlirFrameRead(root, 0) != null) throw new Exception("Single-cell clone shared a mutable cell");
        Js.MlirFrameDeclare(child, 0, 6.0, true, false);
        Js.MlirFrameDeclare(child, 3, Js.Undefined, false, true);
        foreach (int symbol in new[] { 1, 2, 0, 3 })
            Fails<ArgumentException>(() => Js.MlirFrameDeclare(child, symbol, 99.0, true, false));
        if (!Js.Equal(Js.MlirFrameRead(child, 1), 3.0) || !ReferenceEquals(Js.MlirFrameRead(child, 2), value) ||
            !Js.Equal(Js.MlirFrameRead(child, 0), 6.0)) throw new Exception("Duplicate declaration mutated a cell");
        var manyClone = Js.MlirFrameClone(child);
        Fails<InvalidOperationException>(() => Js.MlirFrameRead(manyClone, 3));
        Fails<InvalidOperationException>(() => Js.MlirFrameWrite(manyClone, 1, 10.0, false));
        Js.MlirFrameWrite(manyClone, 3, 11.0, true);
        Fails<InvalidOperationException>(() => Js.MlirFrameWrite(manyClone, 3, 12.0, false));
        Fails<InvalidOperationException>(() => Js.MlirFrameRead(child, 3));
        Js.MlirFrameWrite(manyClone, 0, 13.0, false);
        if (!Js.Equal(Js.MlirFrameRead(child, 0), 6.0) || !ReferenceEquals(Js.MlirFrameRoot(manyClone), root))
            throw new Exception("Cloning changed shadowed bindings or the parent/root relationship");
        Fails<InvalidOperationException>(() => Js.MlirFrameRead(manyClone, 999));
        // Exercise the small-scope boundary and the dictionary spill, including
        // symbol IDs that cannot serve as occupancy sentinels.
        foreach (int size in new[] { 3, 4, 5, 9 }) {
            object scope = Js.MlirFrameCreate(root);
            var symbols = new[] { int.MinValue, 0, int.MaxValue, -1, 7, 8, 9, 10, 11 };
            for (int i = 0; i < size; i++) Js.MlirFrameDeclare(scope, symbols[i], (double)i, i != 2, i == 2);
            var copied = Js.MlirFrameClone(scope);
            for (int i = 0; i < size; i++) {
                int symbol = symbols[i];
                Fails<ArgumentException>(() => Js.MlirFrameDeclare(scope, symbol, 99.0, true, false));
                if (i == 2) {
                    Fails<InvalidOperationException>(() => Js.MlirFrameRead(copied, symbol));
                    Js.MlirFrameWrite(copied, symbol, 12.0, true);
                    Fails<InvalidOperationException>(() => Js.MlirFrameWrite(copied, symbol, 13.0, false));
                    Fails<InvalidOperationException>(() => Js.MlirFrameRead(scope, symbol));
                } else {
                    Js.MlirFrameWrite(copied, symbol, 20.0 + i, false);
                    if (!Js.Equal(Js.MlirFrameRead(scope, symbol), (double)i)) throw new Exception("Scope clone shared a cell");
                }
            }
            if (Js.MlirFrameRead(scope, 0) is not double shadow || shadow != 1.0)
                throw new Exception("Small or spilled scope lost a shadowed binding");
        }
        Console.WriteLine("PASS lexical cell initialization, const and shallow-value/deep-cell cloning");
    }
}
