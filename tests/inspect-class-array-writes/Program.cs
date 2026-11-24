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
    (bool Guard, bool Store, bool Fallback, MethodInfo ElementGuard) Inspect(MethodInfo method) {
        bool guard = false, store = false, fallback = false;
        MethodInfo elementGuard = null;
        byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
        for (int offset = 0; offset < il.Length;) {
            ushort code = il[offset++];
            if (code == 0xfe) code = (ushort)(0xfe00 | il[offset++]);
            OpCode op = opcodes[code];
            if (op == OpCodes.Call && method.Module.ResolveMethod(BitConverter.ToInt32(il, offset)) is { } called) {
                if (called is MethodInfo helper && called.Name.StartsWith("Try_element_", StringComparison.Ordinal)) elementGuard = helper;
                if (called.DeclaringType == typeof(Js) && called.Name == "TryClassArrayStorage") guard = true;
                if (called.DeclaringType is { } owner && typeof(JsNumericClassInstance).IsAssignableFrom(owner) &&
                    called.Name.StartsWith("Set_", StringComparison.Ordinal)) fallback = true;
            }
            if (op == OpCodes.Stfld && method.Module.ResolveField(BitConverter.ToInt32(il, offset))?.DeclaringType is { } fieldOwner &&
                typeof(JsNumericClassInstance).IsAssignableFrom(fieldOwner)) store = true;
            offset += op.OperandType switch {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
                _ => 4
            };
        }
        return (guard, store, fallback, elementGuard);
    }
    foreach (string name in new[] {"names", "counts", "flags", "clearFlags", "nonfinite", "negativeZero", "conditional", "copies", "increment", "shifted", "wide", "transfer"}) {
        var inspected = Inspect(Method(name));
        if (!inspected.Guard || !inspected.Store || !inspected.Fallback)
            throw new Exception($"Missing guarded direct array write or ordinary fallback: {name}");
        if (inspected.ElementGuard?.GetParameters() is not {Length: 3} parameters ||
            inspected.ElementGuard.ReturnType != typeof(bool) ||
            parameters[1].ParameterType != typeof(object).MakeByRefType() ||
            parameters[2].ParameterType != inspected.ElementGuard.DeclaringType!.MakeByRefType() || !parameters[2].IsOut)
            throw new Exception($"Missing per-loop layout cache and checked element output: {name}");
    }
    var effectful = Inspect(Method("effectful"));
    if (effectful.Guard || effectful.Store) throw new Exception("Effectful RHS entered the guarded loop");
    if (Method("localWrites").GetMethodBody()!.LocalVariables.Any(local => local.LocalType == typeof(string[])))
        throw new Exception("A write loop entered read-only column storage");

    object items = Method("createItems").Invoke(null, null)!;
    object first = Js.ArrayGetAt(items, 0), second = Js.ArrayGetAt(items, 1), third = Js.ArrayGetAt(items, 2);
    MethodInfo nameGuard = Inspect(Method("names")).ElementGuard;
    object emptyLayout = TsObject.EmptyClassFieldLayoutToken();
    object[] guardArguments = {first, emptyLayout, null};
    if (!Equals(nameGuard.Invoke(null, guardArguments), true) || !ReferenceEquals(guardArguments[2], first) || guardArguments[1] == null ||
        ReferenceEquals(guardArguments[1], emptyLayout))
        throw new Exception("Defined shared fields did not populate the layout cache");
    typeof(TsObject).GetProperty("ClassParentPrototype", BindingFlags.Instance | BindingFlags.NonPublic)!
        .SetValue(first, new JsDynamicObject());
    if (!Equals(nameGuard.Invoke(null, guardArguments), true) || !ReferenceEquals(guardArguments[2], first) || !ReferenceEquals(guardArguments[1], emptyLayout))
        throw new Exception("Private mutable state entered the layout cache");
    Js.Set(first, "name", Js.GetUndefined());
    if (!Equals(nameGuard.Invoke(null, guardArguments), false) || guardArguments[1] != null || guardArguments[2] != null)
        throw new Exception("Changed field state bypassed the guard");
    Js.Set(first, "name", "restored");
    ((JsNumericClassInstance)first).MaterializeProperties();
    guardArguments[1] = emptyLayout;
    guardArguments[2] = first;
    if (!Equals(nameGuard.Invoke(null, guardArguments), false) || guardArguments[1] != null || guardArguments[2] != null)
        throw new Exception("Materialized descriptors bypassed the guard");

    // A generated CLR instance without a TypeScript header has absent fields.
    // The initial marker must not compare equal to its null property state.
    object uninitialized = Activator.CreateInstance(first.GetType())!;
    guardArguments = new[] {uninitialized, emptyLayout, first};
    if (!Equals(nameGuard.Invoke(null, guardArguments), false) || guardArguments[1] != null || guardArguments[2] != null)
        throw new Exception("Uninitialized instance bypassed the field mask");

    guardArguments = new object[] {new JsDynamicObject(), emptyLayout, first};
    if (!Equals(nameGuard.Invoke(null, guardArguments), false) || guardArguments[1] != null || guardArguments[2] != null)
        throw new Exception("Wrong CLR class retained a guard output");

    items = Method("createItems").Invoke(null, null)!;
    first = Js.ArrayGetAt(items, 0); second = Js.ArrayGetAt(items, 1); third = Js.ArrayGetAt(items, 2);
    Js.Set(first, "other", "prefix");
    Js.Set(second, "other", 42d);
    bool rejected = false;
    try { Method("transfer").Invoke(null, new[] {items}); }
    catch (TargetInvocationException error) when (error.InnerException is InvalidCastException) { rejected = true; }
    if (!rejected || !Equals(Js.Get(first, "name"), "prefix") ||
        !Equals(Js.Get(second, "name"), "initial") || !Equals(Js.Get(third, "name"), "initial"))
        throw new Exception("Checked RHS failure lost prefix writes or stored the failing item");
    items = Method("createItems").Invoke(null, null)!;
    first = Js.ArrayGetAt(items, 0); second = Js.ArrayGetAt(items, 1); third = Js.ArrayGetAt(items, 2);
    Js.Set(first, "count", 2d); Js.Set(second, "count", "bad");
    rejected = false;
    try { Method("increment").Invoke(null, new[] {items}); }
    catch (TargetInvocationException error) when (error.InnerException is InvalidCastException) { rejected = true; }
    if (!rejected || !Equals(Js.Get(first, "count"), 3d) ||
        !Equals(Js.Get(second, "count"), "bad") || !Equals(Js.Get(third, "count"), 0d))
        throw new Exception("Numeric RHS failure lost prefix writes or stored the failing item");
    Console.WriteLine("PASS guarded primitive array writes, effectful fallback and checked RHS failure");
} catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
