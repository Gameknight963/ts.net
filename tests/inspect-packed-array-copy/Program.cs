using System.Reflection;
using System.Runtime.Loader;
try {
    var program = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0])).GetType("Program")!;
    var methods = program.GetMethods(BindingFlags.Public | BindingFlags.Static);
    var make = methods.Single(m => m.Name.StartsWith("makePackedSource_f", StringComparison.Ordinal)).CreateDelegate<Func<double?, object>>();
    var copies = methods.Where(m => m.Name.StartsWith("copyPackedSource_f", StringComparison.Ordinal) ||
        m.Name.StartsWith("reversePackedSource_f", StringComparison.Ordinal) || m.Name.StartsWith("replacePackedSource_f", StringComparison.Ordinal) ||
        m.Name.StartsWith("replaceNumberSource_f", StringComparison.Ordinal)).ToArray();
    if (copies.Length == 0) throw new Exception("No copy fixture functions");
    foreach (var method in copies) {
        var copy = method.CreateDelegate<Func<object, object>>();
        bool reversed = method.Name.StartsWith("reverse", StringComparison.Ordinal), replaced = method.Name.StartsWith("replace", StringComparison.Ordinal);
        double expectedFirst = reversed ? 9999 : replaced ? 7 : 0, expectedLast = reversed ? 0 : 9999;
        bool numbers = method.Name.StartsWith("replaceNumberSource_f", StringComparison.Ordinal);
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
} catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
