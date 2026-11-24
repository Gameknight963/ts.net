using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;

try {
    AssemblyLoadContext.Default.Resolving += (_, name) => name.Name == "Tsnet.Runtime" ? typeof(Js).Assembly : null;
    var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
    var output = Console.Out;
    try {
        Console.SetOut(TextWriter.Null);
        if (assembly.EntryPoint!.Invoke(null, null) is int code && code != 0) throw new Exception($"Fixture failed: {code}");
    } finally {Console.SetOut(output);}
    var codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => unchecked((ushort)code.Value));
    IEnumerable<MethodBase> Calls(MethodInfo method) {
        byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
        for (int offset = 0; offset < il.Length;) {
            ushort key = il[offset++]; if (key == 0xfe) key = (ushort)(0xfe00 | il[offset++]);
            OpCode op = codes[key];
            if (op.OperandType == OperandType.InlineMethod) yield return method.Module.ResolveMethod(BitConverter.ToInt32(il, offset))!;
            offset += op.OperandType switch {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
                _ => 4
            };
        }
    }
    var methods = assembly.GetType("Program")!.GetMethods(BindingFlags.Public | BindingFlags.Static);
    MethodInfo Find(string name) => methods.Single(method => method.Name.StartsWith(name + "_f", StringComparison.Ordinal));
    bool HasWorker(string name) => Calls(Find(name)).Any(method => method.Name.StartsWith("Sum_class_array_", StringComparison.Ordinal));
    foreach (string name in new[] {"sum", "offset", "weighted", "caught", "selectedSum", "zeroOnThrow"})
        if (!HasWorker(name)) throw new Exception($"Missing nonthrowing method sum worker: {name}");
    foreach (string name in new[] {"fieldsOnly", "strings", "literalString", "parameter", "captured"})
        if (HasWorker(name)) throw new Exception($"Unsupported sum was outlined: {name}");
    var workers = assembly.GetTypes().SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
        .Where(method => method.Name.StartsWith("Sum_class_array_", StringComparison.Ordinal)).ToArray();
    foreach (var worker in workers) {
        const MethodImplAttributes flags = MethodImplAttributes.NoInlining | MethodImplAttributes.AggressiveOptimization;
        if ((worker.GetMethodImplementationFlags() & flags) != flags || worker.ReturnType != typeof(int) ||
            !worker.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(
                new[] {typeof(object[]), typeof(int), typeof(int), typeof(double).MakeByRefType()}))
            throw new Exception($"Unexpected worker contract: {worker}");
        if (Calls(worker).Any(method => method.DeclaringType == assembly.GetType("Program")))
            throw new Exception($"Traversal worker called source functions: {worker}");
    }
    Console.WriteLine($"PASS {workers.Length} scalar method-sum workers; throwing, captured and parameter cases stay inline");
} catch (Exception error) {Console.Error.WriteLine(error); Environment.ExitCode = 1;}
