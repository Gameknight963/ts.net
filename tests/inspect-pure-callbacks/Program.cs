using System.Reflection;
using System.Runtime.CompilerServices;

static class Program
{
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
        static Exception Reject(Action call) {try {call();} catch (Exception error) {return error;} throw new Exception("Expected a checked number conversion failure");}
        var ordinaryError = Reject(() => Js.CallMethodNumber0(boolean, pair.Array));
        var typedError = Reject(() => traverse(new JsArray(new[] {boolean})));
        if (ordinaryError.GetType() != typedError.GetType() || ordinaryError.Message != typedError.Message)
            throw new Exception("Pure callback calls changed checked result conversion");
        GC.KeepAlive(pair.Array);
        GC.KeepAlive(completed.Array);
        Console.WriteLine("PASS callback fallback and completion release cached storage; checked numeric results are preserved");
    }
}
