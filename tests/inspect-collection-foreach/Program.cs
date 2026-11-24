using System.Reflection;
using System.Runtime.Loader;

try {
    string path = Path.GetFullPath(args[0]);
    AssemblyLoadContext.Default.Resolving += (_, name) => name.Name == "Tsnet.Runtime"
        ? AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(Path.GetDirectoryName(path)!, "Tsnet.Runtime.dll")) : null;
    var program = AssemblyLoadContext.Default.LoadFromAssemblyPath(path).GetType("Program")!;
    var methods = program.GetMethods(BindingFlags.Public | BindingFlags.Static);
    var helpers = program.Assembly.GetTypes().SelectMany(type => type.GetMethods(
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        .Where(method => method.Name.StartsWith("Visit_numbers_", StringComparison.Ordinal)).ToArray();
    if (helpers.Length == 0 || helpers.Any(method => (method.GetMethodImplementationFlags() & MethodImplAttributes.NoInlining) == 0))
        throw new Exception("Expected a separate non-inlined numeric collection loop");
    if (helpers.Any(method => method.GetMethodBody()!.LocalVariables.Count(local =>
        local.LocalType == typeof(CollectionNumberView) && local.LocalType.IsByRefLike) != 1))
        throw new Exception("Expected one stack-confined collection span per numeric helper");
    var create = methods.Single(m => m.Name.StartsWith("createNumericMap_f", StringComparison.Ordinal))
        .CreateDelegate<Func<double?, object>>();
    var visit = methods.Single(m => m.Name.StartsWith("visitNumericMap_f", StringComparison.Ordinal))
        .CreateDelegate<Func<object, double?>>();
    var createSet = methods.Single(method => method.Name.StartsWith("createNumericSet_f", StringComparison.Ordinal))
        .CreateDelegate<Func<double?, object>>();
    var checkSet = methods.Single(method => method.Name.StartsWith("visitNumericSetChecked_f", StringComparison.Ordinal))
        .CreateDelegate<Func<object, double?>>();
    for (int i = 0; i < 100; i++) visit(create(16));
    foreach (int count in new[] {64, 10000}) {
        object map = create(count);
        long before = GC.GetAllocatedBytesForCurrentThread();
        double? result = visit(map);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (result != (double)count * count || allocated > 128)
            throw new Exception($"Expected {count * (double)count} with at most 128 bytes, got {result}, {allocated} bytes");
        Console.WriteLine($"PASS first numeric Map.forEach: {count} entries, {allocated} bytes");
    }
    object moving = create(10000);
    object movingSet = createSet(10000);
    using var stop = new ManualResetEventSlim();
    using var collected = new ManualResetEventSlim();
    var collector = new Thread(() => {
        for (int i = 0; i < 32 && !stop.IsSet; i++) {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            collected.Set();
            Thread.Sleep(1);
        }
    }) {IsBackground = true};
    collector.Start();
    try {
        collected.Wait();
        for (int i = 0; i < 100; i++)
            if (visit(moving) != 100000000 || checkSet(movingSet) != 99990000)
                throw new Exception("Collection span changed during compacting GC");
    } finally {stop.Set(); collector.Join();}
    Console.WriteLine("PASS collection span during compacting GC");
    var check = methods.Single(method => method.Name.StartsWith("visitNumericMapChecked_f", StringComparison.Ordinal))
        .CreateDelegate<Func<object, double?>>();
    var mixed = (TsObject)create(4);
    Js.CallMethod(mixed.Get("set"), mixed, new object[] {2d, "text"});
    if (check(mixed) != 4) throw new Exception("Mixed entry did not preserve the numeric prefix on error");
    Js.CallMethod(mixed.Get("set"), mixed, new object[] {2d, 8d});
    if (check(mixed) != 21) throw new Exception("Generic numeric update read stale unboxed data");
    Js.CallMethod(mixed.Get("get"), mixed, new object[] {2d});
    Js.CallCollectionNumberPair(mixed.Get("set"), mixed, 2d, 10d);
    if (check(mixed) != 23) throw new Exception("Typed numeric update failed to invalidate cached data");
    Console.WriteLine("PASS numeric prefix publication and generic/cached payload updates");
    var shared = (TsObject)create(0);
    object same = 2d;
    Js.CallMethod(shared.Get("set"), shared, new[] {same, same});
    if (check(shared) != 4) throw new Exception("Shared numeric box changed key or value");
    Js.CallMethod(shared.Get("set"), shared, new[] {same, (object)8d});
    if (check(shared) != 10) throw new Exception("Distinct numeric value reused the old shared box");
    Js.CallMethod(shared.Get("set"), shared, new[] {same, "text"});
    if (check(shared) != 0) throw new Exception("Mixed value reused the old shared box");
    Console.WriteLine("PASS shared and replaced numeric boxes");
    var mixedSet = (TsObject)createSet(0);
    foreach (object value in new object[] {1d, "text", 3d})
        Js.CallMethod(mixedSet.Get("add"), mixedSet, new[] {value});
    if (checkSet(mixedSet) != 2) throw new Exception("Mixed Set key did not preserve the numeric prefix on error");
    Js.CallMethod(mixedSet.Get("delete"), mixedSet, new object[] {"text"});
    if (checkSet(mixedSet) != 8) throw new Exception("Deleted Set key did not resume ordinary traversal");
    Console.WriteLine("PASS Set key conversion and prefix publication");
} catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
