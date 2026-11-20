using System.Reflection;
using System.Runtime.Loader;

try {
    string path = Path.GetFullPath(args[0]);
    AssemblyLoadContext.Default.Resolving += (_, name) => name.Name == "Tsnet.Runtime"
        ? AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(Path.GetDirectoryName(path)!, "Tsnet.Runtime.dll")) : null;
    var program = AssemblyLoadContext.Default.LoadFromAssemblyPath(path).GetType("Program")!;
    var methods = program.GetMethods(BindingFlags.Public | BindingFlags.Static);
    var create = methods.Single(m => m.Name.StartsWith("createNumericMap_f", StringComparison.Ordinal))
        .CreateDelegate<Func<double?, object>>();
    var visit = methods.Single(m => m.Name.StartsWith("visitNumericMap_f", StringComparison.Ordinal))
        .CreateDelegate<Func<object, double?>>();
    for (int i = 0; i < 100; i++) visit(create(16));
    foreach (int count in new[] {64, 10000}) {
        object map = create(count);
        long before = GC.GetAllocatedBytesForCurrentThread();
        double? result = visit(map);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (result != (double)count * count || allocated > 4096)
            throw new Exception($"Expected {count * (double)count} with at most 4096 bytes, got {result}, {allocated} bytes");
        Console.WriteLine($"PASS first numeric Map.forEach: {count} entries, {allocated} bytes");
    }
} catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
