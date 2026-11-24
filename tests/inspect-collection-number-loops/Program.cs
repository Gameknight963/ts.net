using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;

try {
    string path = Path.GetFullPath(args[0]);
    AssemblyLoadContext.Default.Resolving += (_, name) => name.Name == "Tsnet.Runtime"
        ? AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(Path.GetDirectoryName(path)!, "Tsnet.Runtime.dll")) : null;
    var program = AssemblyLoadContext.Default.LoadFromAssemblyPath(path).GetType("Program")!;
    MethodInfo Function(string name) => program.GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(method => method.Name.StartsWith(name + "_f", StringComparison.Ordinal));
    var codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => unchecked((ushort)code.Value));
    HashSet<string> Calls(MethodInfo method)
    {
        var names = new HashSet<string>();
        byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
        for (int offset = 0; offset < il.Length;) {
            ushort key = il[offset++];
            if (key == 0xfe) key = (ushort)(0xfe00 | il[offset++]);
            OpCode code = codes[key];
            if (code.OperandType == OperandType.InlineMethod)
                names.Add(method.Module.ResolveMethod(BitConverter.ToInt32(il, offset))!.Name);
            offset += code.OperandType switch {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
                _ => 4
            };
        }
        return names;
    }
    foreach (var (function, operation) in new[] {("createMap", "CollectionSetNumbers"), ("lookupSum", "CollectionGetNumber"),
        ("removeEven", "CollectionDeleteNumber"), ("lastHas", "CollectionHasNumber")}) {
        var calls = Calls(Function(function));
        if (!calls.Contains("GuardCollectionNumberMethod") || !calls.Contains(operation))
            throw new Exception($"Missing guarded native path for {function}");
    }
    foreach (string ordinary in new[] {"narrowed", "coercingSet", "multipleInitializers", "destructuredInitializer"})
        if (Calls(Function(ordinary)).Contains("GuardCollectionNumberMethod"))
            throw new Exception($"Expected ordinary loop for {ordinary}");
    var create = Function("createMap").CreateDelegate<Func<double?, object>>();
    var lookup = Function("lookupSum").CreateDelegate<Func<object, double?, double?>>();
    var check = Function("checkedSum").CreateDelegate<Func<object, double?, double?>>();
    var map = (TsObject)create(4);
    if (lookup(map, 4) != 10 || lookup(Js.GetUndefined(), 0) != 0)
        throw new Exception("Native lookup or empty receiver behavior changed");
    {
        var view = Js.GetCollectionNumberView(map);
        if (view.Length != 4 || !view.TryRead(3, out double value, out double key) || value != 4 || key != 3)
            throw new Exception("Numeric collection view returned the wrong slot");
        foreach (int index in new[] {-1, 4}) {
            bool rejected = false;
            try {view.TryRead(index, out _, out _);} catch (IndexOutOfRangeException) {rejected = true;}
            if (!rejected) throw new Exception("Numeric view exposed unused storage");
            rejected = false;
            try {view.TryReadKey(index, out _);} catch (IndexOutOfRangeException) {rejected = true;}
            if (!rejected) throw new Exception("Numeric key view exposed unused storage");
        }
    }
    for (int kind = 0; kind < 4; kind++)
        if (!Js.GuardCollectionNumberMethod(map, kind)) throw new Exception("Native data method was rejected");
    map.Set("get", null!);
    if (Js.GuardCollectionNumberMethod(map, 1)) throw new Exception("Own null method fell through to the prototype");
    map.Set("get", Js.GetUndefined());
    if (Js.GuardCollectionNumberMethod(map, 1)) throw new Exception("Own undefined method fell through to the prototype");
    map.DeleteOwn("get");
    Js.CallMethod(map.Get("set"), map, new object[] {2d, "text"});
    if (check(map, 4) != 3) throw new Exception("Strict result conversion lost the completed prefix");
    Console.WriteLine("PASS native collection guards, primitive storage, empty loops and checked prefix");
} catch (Exception error) {Console.Error.WriteLine(error); Environment.ExitCode = 1;}
