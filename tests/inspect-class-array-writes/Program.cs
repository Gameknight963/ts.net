using System.Reflection;
using System.Reflection.Emit;

try {
    _ = typeof(Js).Assembly;
    var assembly = Assembly.LoadFile(Path.GetFullPath(args[0]));
    var program = assembly.GetType("Program")!;
    var output = Console.Out;
    try { Console.SetOut(TextWriter.Null); program.GetMethod("Body")!.Invoke(null, null); }
    finally { Console.SetOut(output); }
    MethodInfo Method(string name) => program.GetMethods().Single(m => m.Name.StartsWith(name + "_f", StringComparison.Ordinal));
    var opcodes = typeof(OpCodes).GetFields().Where(f => f.FieldType == typeof(OpCode))
        .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(op => unchecked((ushort)op.Value));
    bool UsesArrayGuard(MethodInfo method) {
        byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
        for (int offset = 0; offset < il.Length;) {
            ushort code = il[offset++];
            if (code == 0xfe) code = (ushort)(0xfe00 | il[offset++]);
            OpCode op = opcodes[code];
            if (op == OpCodes.Call && method.Module.ResolveMethod(BitConverter.ToInt32(il, offset)) is { } called &&
                called.DeclaringType == typeof(Js) && called.Name == "TryClassArrayStorage") return true;
            offset += op.OperandType switch {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
                _ => 4
            };
        }
        return false;
    }
    foreach (string name in new[] {"names", "counts", "flags", "copies", "increment", "shifted", "wide", "transfer"})
        if (!UsesArrayGuard(Method(name))) throw new Exception($"Missing guarded array write: {name}");
    if (UsesArrayGuard(Method("effectful"))) throw new Exception("Effectful RHS entered the guarded loop");
    if (Method("localWrites").GetMethodBody()!.LocalVariables.Any(local => local.LocalType == typeof(string[])))
        throw new Exception("A write loop entered read-only column storage");

    object items = Method("createItems").Invoke(null, null)!;
    object first = Js.ArrayGetAt(items, 0), second = Js.ArrayGetAt(items, 1), third = Js.ArrayGetAt(items, 2);
    Js.Set(first, "other", "prefix");
    Js.Set(second, "other", 42d);
    bool rejected = false;
    try { Method("transfer").Invoke(null, new[] {items}); }
    catch (TargetInvocationException error) when (error.InnerException is InvalidCastException) { rejected = true; }
    if (!rejected || !Equals(Js.Get(first, "name"), "prefix") ||
        !Equals(Js.Get(second, "name"), "initial") || !Equals(Js.Get(third, "name"), "initial"))
        throw new Exception("Checked RHS failure lost prefix writes or stored the failing item");
    Console.WriteLine("PASS guarded primitive array writes, effectful fallback and checked RHS failure");
} catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
