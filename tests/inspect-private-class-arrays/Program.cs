using System.Reflection;

try {
    _ = typeof(Js).Assembly;
    var assembly = Assembly.LoadFile(Path.GetFullPath(args[0]));
    var output = Console.Out;
    try {
        Console.SetOut(TextWriter.Null);
        if (assembly.EntryPoint!.Invoke(null, null) is int exitCode && exitCode != 0)
            throw new Exception($"Generated fixture failed with exit code {exitCode}");
    }
    finally {Console.SetOut(output);}
    var methods = assembly.GetType("Program")!.GetMethods(BindingFlags.Public | BindingFlags.Static);
    MethodInfo Method(string name) => methods.Single(m => m.Name.StartsWith(name + "_f", StringComparison.Ordinal));
    bool HasColumns(MethodInfo method) => method.GetMethodBody()!.LocalVariables.Any(local =>
        local.LocalType == typeof(double[]) || local.LocalType == typeof(string[]) || local.LocalType == typeof(bool[]));
    foreach (string name in new[] {"packed", "defaults", "flags", "nonfinite", "factory", "assignedFields"})
        if (!HasColumns(Method(name))) throw new Exception($"Missing private field storage: {name}");
    foreach (string name in new[] {"nullable", "unknownInput", "escaped", "escapedElement", "identity", "mutation", "conditional", "effectful", "partialLength"})
        if (HasColumns(Method(name))) throw new Exception($"Unproven array was packed: {name}");

    var packed = Method("packed").CreateDelegate<Func<double?, double?>>();
    if (Js.CanGuardPrivateArrayPush(new JsArray(Array.Empty<object>()), 1048577))
        throw new Exception("Large arrays must retain the ordinary path");
    for (int i = 0; i < 30; i++) packed(1000);
    long before = GC.GetAllocatedBytesForCurrentThread();
    double? result = packed(100000);
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    if (result != 20000100000 || allocated > 1800000)
        throw new Exception($"Private array result or storage changed: {result}, {allocated} bytes");
    Console.WriteLine($"PASS private field arrays: {allocated} bytes; escaping and undefined inputs retain objects");
} catch (Exception error) {Console.Error.WriteLine(error); Environment.ExitCode = 1;}
