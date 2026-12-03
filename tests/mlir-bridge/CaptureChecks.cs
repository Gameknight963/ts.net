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
        var constantParent = Js.MlirFrameCreateSlots(Js.Undefined, 2);
        Js.MlirFrameDeclareSlot(constantParent, 30, 0, null!, true, true);
        Js.MlirFrameDeclareSlot(constantParent, 31, 1, Js.Undefined, true, true);
        if (Js.MlirFrameReadCachedConst(Js.MlirFrameCacheConst(constantParent, 30, 0), null!, 30, 0) != null ||
            !ReferenceEquals(Js.MlirFrameReadCachedConst(Js.MlirFrameCacheConst(constantParent, 31, 1), null!, 31, 1), Js.Undefined))
            throw new Exception("Cached null or undefined was confused with a cache miss");
        var shadowFrame = Js.MlirFrameCreate(constantParent);
        Js.MlirFrameDeclare(shadowFrame, 31, 1.0, true, false);
        Js.MlirFrameDeclare(shadowFrame, 30, Js.Undefined, false, true);
        var mutableMiss = Js.MlirFrameCacheConst(shadowFrame, 31, 1);
        var uninitializedMiss = Js.MlirFrameCacheConst(shadowFrame, 30, 0);
        Js.MlirFrameWrite(shadowFrame, 31, 2.0, false);
        Fails<InvalidOperationException>(() => Js.MlirFrameReadCachedConst(uninitializedMiss, shadowFrame, 30, 0));
        Js.MlirFrameWrite(shadowFrame, 30, 3.0, true);
        if (!Js.Equal(Js.MlirFrameReadCachedConst(mutableMiss, shadowFrame, 31, 1), 2.0) ||
            !Js.Equal(Js.MlirFrameReadCachedConst(uninitializedMiss, shadowFrame, 30, 0), 3.0))
            throw new Exception("The cache probe skipped a nearer mutable or uninitialized binding");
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
        object indexed = Js.MlirFrameCreateSlots(child, 5);
        Js.MlirFrameDeclareSlot(indexed, 0, 2, value, true, false);
        Js.MlirFrameDeclareSlot(indexed, 7, 4, Js.Undefined, false, true);
        object indexedChild = Js.MlirFrameCreateSlots(indexed, 5);
        Js.MlirFrameDeclareSlot(indexedChild, 0, 2, 17.0, true, false);
        Js.MlirFrameDeclareSlot(indexedChild, int.MinValue, 4, 18.0, true, false);
        if (!Js.Equal(Js.MlirFrameReadSlot(indexedChild, 0, 2), 17.0)) throw new Exception("Indexed shadowing lost nearest cell");
        Fails<InvalidOperationException>(() => Js.MlirFrameReadSlot(indexedChild, 7, 4));
        Js.MlirFrameWriteSlot(indexedChild, 7, 4, 19.0, true);
        Fails<InvalidOperationException>(() => Js.MlirFrameWriteSlot(indexedChild, 7, 4, 20.0, false));
        if (!Js.Equal(Js.MlirFrameRead(indexed, 7), 19.0)) throw new Exception("Indexed lookup skipped the parent cell");
        object indexedClone = Js.MlirFrameClone(indexed);
        if (!ReferenceEquals(Js.MlirFrameReadSlot(indexedClone, 0, 2), value)) throw new Exception("Indexed clone changed referenced value");
        Js.MlirFrameWriteSlot(indexedClone, 0, 2, 21.0, false);
        if (!ReferenceEquals(Js.MlirFrameReadSlot(indexed, 0, 2), value)) throw new Exception("Indexed clone shared a cell");
        Fails<InvalidOperationException>(() => Js.MlirFrameWriteSlot(indexedClone, 7, 4, 22.0, false));
        Fails<InvalidOperationException>(() => Js.MlirFrameDeclare(indexed, 9, 1.0, true, false));
        Fails<ArgumentException>(() => Js.MlirFrameDeclareSlot(indexed, 0, 1, 99.0, true, false));
        Fails<ArgumentException>(() => Js.MlirFrameDeclareSlot(indexed, 99, 2, 99.0, true, false));
        Fails<ArgumentOutOfRangeException>(() => Js.MlirFrameDeclareSlot(indexed, 99, -1, 99.0, true, false));
        Fails<ArgumentOutOfRangeException>(() => Js.MlirFrameDeclareSlot(indexed, 99, 5, 99.0, true, false));
        object legacyChild = Js.MlirFrameCreate(indexed);
        Js.MlirFrameDeclare(legacyChild, 0, 23.0, true, false);
        if (!Js.Equal(Js.MlirFrameReadSlot(legacyChild, 0, 2), 23.0) || !Js.Equal(Js.MlirFrameReadSlot(indexedChild, 1, 1), 3.0))
            throw new Exception("Indexed and legacy parent lookup changed");
        var emptyIndexed = Js.MlirFrameCreateSlots(Js.Undefined, 0);
        if (!ReferenceEquals(Js.MlirFrameRoot(emptyIndexed), emptyIndexed)) throw new Exception("Empty indexed root changed");
        Console.WriteLine("PASS lexical cell initialization, const and shallow-value/deep-cell cloning");
        var numeric = Js.MlirFrameCreateSlots(root, 2);
        Js.MlirFrameDeclareNumberSlot(numeric, 17, 0, null, false, true);
        if (Js.MlirFrameProbeReadNumber(numeric, 17, 0).HasValue)
            throw new Exception("Uninitialized numeric binding passed the probe");
        Fails<InvalidOperationException>(() => Js.MlirFrameReadNumberSlot(numeric, 17, 0));
        Fails<InvalidOperationException>(() => Js.MlirFrameRead(numeric, 17));
        Js.MlirFrameWriteNumberSlot(numeric, 17, 0, -0.0, true);
        if (Js.MlirFrameProbeNumber(numeric, 17, 0).HasValue ||
            BitConverter.DoubleToInt64Bits(Js.MlirFrameProbeReadNumber(numeric, 17, 0)!.Value) != long.MinValue)
            throw new Exception("Read and write probes disagreed on a constant signed zero");
        Fails<InvalidOperationException>(() => Js.MlirFrameWrite(numeric, 17, 2.0, false));
        var numericClone = Js.MlirFrameClone(numeric);
        if (BitConverter.DoubleToInt64Bits(Js.MlirFrameReadNumberSlot(numericClone, 17, 0)!.Value) != long.MinValue)
            throw new Exception("Numeric clone lost signed zero");
        Js.MlirFrameDeclareNumberSlot(numeric, 18, 1, null, true, false);
        if (!ReferenceEquals(Js.MlirFrameRead(numeric, 18), Js.Undefined)) throw new Exception("Missing numeric value was not undefined");
        Fails<InvalidCastException>(() => Js.MlirFrameWrite(numeric, 18, null!, false));
        Fails<InvalidCastException>(() => Js.MlirFrameWrite(numeric, 18, "wrong", false));
        Js.MlirFrameWrite(numeric, 18, double.NaN, false);
        if (!double.IsNaN(Js.MlirFrameReadNumberSlot(numeric, 18, 1)!.Value)) throw new Exception("Generic numeric write lost NaN");
        var copiedNumeric = Js.MlirFrameClone(numeric);
        Js.MlirFrameWriteNumberSlot(copiedNumeric, 18, 1, 7, false);
        if (Js.MlirFrameProbeReadNumber(copiedNumeric, 18, 1) != 7 ||
            !double.IsNaN(Js.MlirFrameProbeReadNumber(numeric, 18, 1)!.Value))
            throw new Exception("Numeric probe used another frame's binding");
        var uninitializedNumeric = Js.MlirFrameCreateSlots(numeric, 1);
        Js.MlirFrameDeclareNumberSlot(uninitializedNumeric, 17, 0, null, false, false);
        if (Js.MlirFrameProbeReadNumber(uninitializedNumeric, 17, 0).HasValue)
            throw new Exception("Uninitialized shadow did not hide the parent binding");
        if (!double.IsNaN(Js.MlirFrameReadNumberSlot(numeric, 18, 1)!.Value)) throw new Exception("Numeric clones share cells");
        Js.MlirFrameWriteNumberSlot(child, 2, 99, null, false);
        if (!ReferenceEquals(Js.MlirFrameRead(child, 2), Js.Undefined) || Js.MlirFrameReadNumberSlot(child, 2, 99).HasValue)
            throw new Exception("Numeric helper changed legacy cell behavior");
        Console.WriteLine("PASS typed numeric cells, generic interoperability and cloned values");
        Js.MlirFrameWriteValueSlot(child, 2, 99, value, false);
        if (!ReferenceEquals(Js.MlirFrameReadValueSlot(child, 2, 99), value)) throw new Exception("Value-cell path lost identity");
        var growingLegacy = Js.MlirFrameCreate(root);
        Js.MlirFrameDeclare(growingLegacy, -100, 0.0, true, false);
        for (int i = 0; i < 2048; i++) {
            Js.MlirFrameDeclare(growingLegacy, i + 1000, (double)i, true, false);
            Js.MlirFrameWriteNumberSlot(growingLegacy, 1000, 0, i, false);
            if ((i & 511) == 0) GC.Collect();
        }
        var grownClone = Js.MlirFrameClone(growingLegacy);
        Js.MlirFrameWriteNumberSlot(grownClone, 1000, 0, -1, false);
        if (Js.MlirFrameReadNumberSlot(growingLegacy, 1000, 0) != 2047 ||
            Js.MlirFrameReadNumberSlot(grownClone, 1000, 0) != -1 ||
            Js.MlirFrameReadNumberSlot(grownClone, 3047, 0) != 2047)
            throw new Exception("Dictionary growth or collection changed captured slots");
    }
}
