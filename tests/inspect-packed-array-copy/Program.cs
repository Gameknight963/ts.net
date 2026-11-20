using System.Reflection;
using System.Runtime.Loader;
try {
    var program = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0])).GetType("Program")!;
    var methods = program.GetMethods(BindingFlags.Public | BindingFlags.Static);
    var make = methods.Single(m => m.Name.StartsWith("makePackedSource_f", StringComparison.Ordinal)).CreateDelegate<Func<double?, object>>();
    var copy = methods.Single(m => m.Name.StartsWith("copyPackedSource_f", StringComparison.Ordinal)).CreateDelegate<Func<object, object>>();
    var source = make(10000);
    if (source is not TaggedArray) throw new Exception("Fixture did not create packed map storage");
    for (int i = 0; i < 50; i++) copy(source);
    long before = GC.GetAllocatedBytesForCurrentThread();
    var result = (JsArray)copy(source);
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    if (result.GetType() != typeof(JsArray) || allocated > 85000 || !Equals(result.ElementAt(9999), 9999d))
        throw new Exception($"Expected a general copy within 85000 bytes, got {result.GetType().Name}, {allocated} bytes");
    result.Set("0", "text");
    if (!Equals(((JsArray)source).ElementAt(0), 0d) || !Equals(((JsArray)copy(source)).ElementAt(0), 0d))
        throw new Exception("Output writes changed the source cache");
    Console.WriteLine($"PASS independent general array copy of 10000 mapped numbers: {allocated} bytes");
} catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
