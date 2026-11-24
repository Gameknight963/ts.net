using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

static class Program
{
    static IEnumerable<string> Calls(MethodInfo method)
    {
        var codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)!)
            .ToDictionary(op => unchecked((ushort)op.Value));
        byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
        for (int offset = 0; offset < il.Length;) {
            ushort key = il[offset++];
            if (key == 0xfe) key = (ushort)(0xfe00 | il[offset++]);
            OpCode code = codes[key];
            if (code == OpCodes.Call || code == OpCodes.Callvirt)
                yield return method.Module.ResolveMethod(BitConverter.ToInt32(il, offset))!.Name;
            offset += code.OperandType switch {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
                _ => 4
            };
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static (object Callback, WeakReference Witness) Create(Func<double?, object, object> make)
    {
        var target = new JsDynamicObject();
        var pair = make(2, target);
        return (Js.Get(pair, "pure"), new WeakReference(target));
    }

    static void Collect()
    {
        for (int i = 0; i < 3; i++) {GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();}
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (JsArray Array, WeakReference Witness, JsFunction Release) Prepare(Func<double?, object, object> make, bool after = false)
    {
        var pair = Create(make);
        var witness = pair.Witness;
        var array = new JsArray(new object[2]);
        array.Set("0", pair.Callback);
        var fallback = new JsFunction((FunctionBody)(_ => {
            // Replace the backing buffer, then release the current elements.
            // An obsolete cached buffer would still retain the pure prefix.
            Js.ArrayAppend(array, Js.Undefined);
            array.Set("length", 0d);
            Collect();
            if (witness.IsAlive) throw new Exception("Callback fallback retains an obsolete backing buffer");
            return 3d;
        }), null, "", 0);
        array.Set("1", after ? pair.Callback : fallback);
        return (array, witness, fallback);
    }

    static int Main(string[] args)
    {
        try {Run(args); return 0;}
        catch (Exception error) {Console.Error.WriteLine(error); return 1;}
    }

    static void Run(string[] args)
    {
        _ = typeof(Js).Assembly;
        var assembly = Assembly.LoadFile(Path.GetFullPath(args[0]));
        var program = assembly.GetType("Program")!;
        MethodInfo Method(string name) => assembly.GetTypes().SelectMany(t => t.GetMethods(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Single(m => m.Name.StartsWith(name + "_f"));
        foreach (string name in new[] {"traverse", "after", "nestedInner"})
            if (!Calls(Method(name)).Contains("SumPureNumberCallbacksDeferred"))
                throw new Exception($"Unobserved accumulator did not use deferred publication: {name}");
        foreach (string name in new[] {"caught", "finalize", "insideFinally", "insideCatch"}) {
            string[] calls = Calls(Method(name)).ToArray();
            if (!calls.Contains("SumPureNumberCallbacks") || calls.Contains("SumPureNumberCallbacksDeferred"))
                throw new Exception($"Exception handler lost observable accumulator updates: {name}");
        }
        var make = program.GetMethods().Single(m => m.Name.StartsWith("make_f")).CreateDelegate<Func<double?, object, object>>();
        var traverse = program.GetMethods().Single(m => m.Name.StartsWith("traverse_f")).CreateDelegate<Func<object, double?>>();
        var after = program.GetMethods().Single(m => m.Name.StartsWith("after_f")).CreateDelegate<Func<object, object, double?>>();
        var pair = Prepare(make);
        Collect();
        if (!pair.Witness.IsAlive) throw new Exception("The live callback must retain its capture");
        if (traverse(pair.Array) != 5) throw new Exception("Callback fallback replayed or skipped an iteration");
        var completed = Prepare(make, after: true);
        if (after(completed.Array, completed.Release) != 7) throw new Exception("Successful callback traversal changed its result");
        var makeBoolean = program.GetMethods().Single(m => m.Name.StartsWith("makeBoolean_f")).CreateDelegate<Func<double?, object>>();
        object boolean = makeBoolean(1);
        if (Js.TryPureNumberCallback(boolean) is null) throw new Exception("Pure boolean callback lost its purity proof");
        if (((JsFunction)boolean).TryReadPureNumber0(out _)) throw new Exception("Boolean callback advertised a numeric entry");
        if (((JsFunction)boolean).SupportsPureNumber0()) throw new Exception("Boolean callback advertised a raw numeric result");
        int nativeCalls = 0;
        var native = new JsFunction((FunctionBody)(_ => {nativeCalls++; return 7d;}), null, "", 0);
        if (native.TryReadPureNumber0(out _) || nativeCalls != 0) throw new Exception("Rejected numeric entry invoked source code");
        if (native.SupportsPureNumber0() || nativeCalls != 0) throw new Exception("Rejected raw numeric entry invoked source code");
        var numeric = (JsFunction)Create(make).Callback;
        if (!numeric.GetType().GetMethod("TryReadPureNumber0")!.GetParameters()[0].IsOut)
            throw new Exception("Generated numeric entry lost its out parameter metadata");
        if (!numeric.TryReadPureNumber0(out double numericValue) || numericValue != 2)
            throw new Exception("Pure numeric entry changed its result");
        if (!numeric.SupportsPureNumber0() || numeric.ReadPureNumber0() != 2)
            throw new Exception("Pure raw numeric entry changed its result");
        // Invalidate a captured numeric binding to exercise a throwing typed
        // entry, rather than falling back before the invocation.
        object environment = numeric.GetType().GetField("environment", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(numeric)!;
        var capturedNumber = environment.GetType().GetFields().Single(f => f.FieldType == typeof(double?));
        environment.GetType().GetField("i" + capturedNumber.Name[1..])!.SetValue(environment, false);
        double failedValue = 9;
        try {numeric.TryReadPureNumber0(out failedValue); throw new Exception("Uninitialized numeric entry did not fail");}
        catch (InvalidOperationException) {if (failedValue != 9) throw new Exception("Failing numeric entry stored an output value");}
        try {numeric.ReadPureNumber0(); throw new Exception("Uninitialized raw numeric entry did not fail");}
        catch (InvalidOperationException) { }
        static Exception Reject(Action call) {try {call();} catch (Exception error) {return error;} throw new Exception("Expected a checked number conversion failure");}
        var ordinaryError = Reject(() => Js.CallMethodNumber0(boolean, pair.Array));
        var typedError = Reject(() => traverse(new JsArray(new[] {boolean})));
        if (ordinaryError.GetType() != typedError.GetType() || ordinaryError.Message != typedError.Message)
            throw new Exception("Pure callback calls changed checked result conversion");
        var caught = Method("caught").CreateDelegate<Func<object, double?>>();
        var prefix = Create(make);
        var failures = new JsArray(new[] {prefix.Callback, boolean});
        if (caught(failures) != 2) throw new Exception("Catch lost completed pure callback additions");
        if (caught(new JsArray(new object[] {prefix.Callback, numeric})) != 2)
            throw new Exception("Throwing numeric entry lost completed callback additions");
        double? observed = null;
        var observe = new JsFunction((FunctionBody)(values => {observed = Js.Cast<double?>(values[0], "Expected numeric total"); return Js.Undefined;}), null, "", 1);
        Reject(() => Method("finalize").Invoke(null, new object[] {failures, observe}));
        if (observed != 2) throw new Exception("Finally lost completed pure callback additions");
        GC.KeepAlive(pair.Array);
        GC.KeepAlive(completed.Array);
        Console.WriteLine("PASS callback cache lifetime, checked results, and observable/deferred accumulator updates");
    }
}
