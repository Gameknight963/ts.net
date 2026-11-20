using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.CompilerServices;
try {
    var program = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0])).GetType("Program")!;
    var methods = program.GetMethods(BindingFlags.Public | BindingFlags.Static);
    var make = methods.Single(m => m.Name.StartsWith("makePackedSource_f", StringComparison.Ordinal)).CreateDelegate<Func<double?, object>>();
    var copies = methods.Where(m => m.Name.StartsWith("copyPackedSource_f", StringComparison.Ordinal) ||
        m.Name.StartsWith("reversePackedSource_f", StringComparison.Ordinal) || m.Name.StartsWith("replacePackedSource_f", StringComparison.Ordinal) ||
        m.Name.StartsWith("replaceNumberSource_f", StringComparison.Ordinal) || m.Name.StartsWith("reverseNumberSource_f", StringComparison.Ordinal)).ToArray();
    if (copies.Length == 0) throw new Exception("No copy fixture functions");
    foreach (var method in copies) {
        var copy = method.CreateDelegate<Func<object, object>>();
        bool reversed = method.Name.StartsWith("reverse", StringComparison.Ordinal), replaced = method.Name.StartsWith("replace", StringComparison.Ordinal);
        double expectedFirst = reversed ? 9999 : replaced ? 7 : 0, expectedLast = reversed ? 0 : 9999;
        bool numbers = method.Name.Contains("NumberSource_f", StringComparison.Ordinal);
        var create = numbers ? methods.Single(m => m.Name.StartsWith("makeNumberSource_f", StringComparison.Ordinal)).CreateDelegate<Func<double?, object>>() : make;
        var source = create(10000);
        if (numbers ? source is not NumberArray : source is not TaggedArray) throw new Exception("Fixture did not create the expected numeric storage");
        for (int i = 0; i < 50; i++) copy(source);
        object previous = copy(source);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var result = (JsArray)copy(source);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(previous);
        if (result.GetType() != typeof(JsArray) || allocated > 85000 || !Equals(result.ElementAt(0), expectedFirst) || !Equals(result.ElementAt(9999), expectedLast))
            throw new Exception($"Expected a general copy within 85000 bytes, got {result.GetType().Name}, {allocated} bytes");
        result.Set("0", "text");
        result.Set("5000", "text");
        if (!Equals(((JsArray)source).ElementAt(0), 0d) || !Equals(((JsArray)copy(source)).ElementAt(0), expectedFirst))
            throw new Exception("Output writes changed the source cache");
        if (!Equals(((JsArray)source).ElementAt(5000), 5000d) || !Equals(((JsArray)copy(source)).ElementAt(5000), reversed ? 4999d : 5000d))
            throw new Exception("Output writes changed a cached middle element");
        GC.KeepAlive(result);
        Console.WriteLine($"PASS {method.Name}: independent general array copy of 10000 numbers, {allocated} bytes");
    }
    var reverseMethod = methods.SingleOrDefault(m => m.Name.StartsWith("reverseNumberSource_f", StringComparison.Ordinal));
    if (reverseMethod != null) {
        var reverse = reverseMethod.CreateDelegate<Func<object, object>>();
        var forward = methods.Single(m => m.Name.StartsWith("copyNumberSource_f", StringComparison.Ordinal)).CreateDelegate<Func<object, object>>();
        var makeNumber = methods.Single(m => m.Name.StartsWith("makeNumberSource_f", StringComparison.Ordinal)).CreateDelegate<Func<double?, object>>();
        object shared = makeNumber(10000), previousReverse = reverse(shared), previousForward = forward(shared);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var result = (JsArray)reverse(shared);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(previousReverse); GC.KeepAlive(previousForward);
        if (allocated > 85000 || !Equals(result.ElementAt(0), 9999d)) throw new Exception("Forward copies disturbed reversed box reuse");
        object owner = makeNumber(10000);
        var marker = WeakenOutput(reverse, owner);
        var source = WeakenSource(makeNumber, reverse);
        for (int i = 0; i < 5 && (marker.IsAlive || source.IsAlive); i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        if (marker.IsAlive || source.IsAlive) throw new Exception("Reverse copy cache retained an output reference or source");
        GC.KeepAlive(owner);
        Console.WriteLine($"PASS independent forward/reverse caches: {allocated} bytes; source and output references are collectible");
    }
} catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }

[MethodImpl(MethodImplOptions.NoInlining)]
static WeakReference WeakenOutput(Func<object, object> reverse, object source)
{
    var result = (JsArray)reverse(source);
    object marker = new(); result.Set("0", marker);
    return new WeakReference(marker);
}
[MethodImpl(MethodImplOptions.NoInlining)]
static WeakReference WeakenSource(Func<double?, object> make, Func<object, object> reverse)
{
    object source = make(10000); reverse(source);
    return new WeakReference(source);
}
