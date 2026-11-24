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
    var numberIndex = typeof(JsKeyedCollection).GetField("numberIndex", BindingFlags.NonPublic | BindingFlags.Instance)!;
    var denseNumberIndex = typeof(JsKeyedCollection).GetField("denseNumberIndex", BindingFlags.NonPublic | BindingFlags.Instance)!;
    object? IndexStorage(object target)
    {
        object? dictionary = numberIndex.GetValue(target), dense = denseNumberIndex.GetValue(target);
        if (dictionary != null && dense != null) throw new Exception("Both numeric indexes are active");
        return dictionary ?? dense;
    }
    if (args.Contains("--dense-index")) {
        var seeded = (TsObject)Function("emptyDenseMap").Invoke(null, null)!;
        if (IndexStorage(seeded)?.GetType().Name != "DenseNumberIndex" || Convert.ToDouble(seeded.Get("size")) != 0)
            throw new Exception("Dense edge fixture did not retain the reserved empty representation");
        Js.CollectionSetRawNumbers(seeded, -1, 7); Js.CollectionSetRawNumbers(seeded, 0, 8);
        if (Js.CollectionHasNumberKey(seeded, double.Epsilon) || Js.CollectionHasNumberKey(seeded, -double.Epsilon))
            throw new Exception("Fractional key aliased a dense integer");
        Js.CollectionSetRawNumbers(seeded, double.Epsilon, 9);
        if (IndexStorage(seeded) is not Dictionary<double, int> || Js.CollectionGetNumberKey(seeded, 0) != 8 ||
            Js.CollectionGetNumberKey(seeded, double.Epsilon) != 9)
            throw new Exception("Fractional key conversion lost the dense prefix");
        foreach (double key in new[] {3d, 0.5}) {
            var unhinted = Js.Construct0(Js.BuiltinNamespaceById(1));
            Js.CollectionSetRawNumbers(unhinted, key, 1);
            if (IndexStorage(unhinted) is not Dictionary<double, int>)
                throw new Exception("Unhinted Map allocated a speculative range index");
        }
        var set = Js.Construct0(Js.BuiltinNamespaceById(2));
        Js.CallMethod(Js.Get(set, "add"), set, [3d]);
        if (IndexStorage(set) is not Dictionary<double, int>)
            throw new Exception("Unhinted Set allocated a speculative range index");
        var compacted = (TsObject)Function("emptyDenseMap").Invoke(null, null)!;
        for (int i = 0; i < 129; i++) Js.CollectionSetRawNumbers(compacted, i, i);
        for (int i = 0; i < 127; i++) Js.CollectionDeleteNumberKey(compacted, i);
        if (IndexStorage(compacted) is not Dictionary<double, int> || Convert.ToDouble(compacted.Get("size")) != 2 ||
            Js.CollectionGetNumberKey(compacted, 128) != 128)
            throw new Exception("Compaction did not retire the dense index");
        Console.WriteLine("PASS seeded dense fixture, exact keys and unhinted dictionary storage");
        return;
    }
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
    foreach (var (function, operation) in new[] {("createMap", "CollectionSetRawNumbers"), ("lookupSum", "CollectionGetNumberKey"),
        ("removeEven", "CollectionDeleteNumberKey"), ("lastHas", "CollectionHasNumberKey")}) {
        var calls = Calls(Function(function));
        if (!calls.Contains("GuardCollectionNumberMethod") || !calls.Contains(operation))
            throw new Exception($"Missing guarded native path for {function}");
    }
    foreach (string ordinary in new[] {"narrowed", "coercingSet", "multipleInitializers", "destructuredInitializer"})
        if (Calls(Function(ordinary)).Contains("GuardCollectionNumberMethod"))
            throw new Exception($"Expected ordinary loop for {ordinary}");
    foreach (var (function, operation) in new[] {("nullableWrite", "CollectionSetNumbers"), ("fillValue", "CollectionSetNumbers"),
        ("optionalKey", "CollectionGetNumber"), ("nullablePresence", "CollectionHasNumber"), ("nullableRemove", "CollectionDeleteNumber"),
        ("assignedValue", "CollectionSetNumbers"), ("logicalValue", "CollectionSetNumbers"),
        ("logicalOrValue", "CollectionSetNumbers"), ("nullishValue", "CollectionSetNumbers"),
        ("nestedAssignment", "CollectionSetNumbers"), ("nestedCompound", "CollectionSetRawNumbers"),
        ("updatedKey", "CollectionSetRawNumbers"), ("compoundValue", "CollectionSetRawNumbers"),
        ("missingLookup", "CollectionGetNumberKey"), ("discardMissing", "CollectionGetNumberKey")})
        if (!Calls(Function(function)).Contains(operation)) throw new Exception($"Wrong argument storage for {function}");
    foreach (string function in new[] {"createMap", "fillMap", "fillValue", "fillFromTwo"})
        if (!Calls(Function(function)).Contains("ReserveEmptyMapNumbers"))
            throw new Exception($"Missing counted insertion capacity hint: {function}");
    foreach (string function in new[] {"lookupSum", "constantKey", "multipleSets", "steppedKeys", "changedCounter"})
        if (Calls(Function(function)).Contains("ReserveEmptyMapNumbers"))
            throw new Exception($"Unexpected capacity hint: {function}");
    var create = Function("createMap").CreateDelegate<Func<double?, object>>();
    var lookup = Function("lookupSum").CreateDelegate<Func<object, double?, double?>>();
    var check = Function("checkedSum").CreateDelegate<Func<object, double?, double?>>();
    var map = (TsObject)create(4);
    int Capacity(object storage) => storage is Dictionary<double, int> dictionary ? dictionary.EnsureCapacity(0) :
        (int)storage.GetType().GetProperty("CapacityHint", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(storage)!;
    int IndexCount(object storage) => storage is Dictionary<double, int> dictionary ? dictionary.Count :
        (int)storage.GetType().GetProperty("Count", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(storage)!;
    var empty = (TsObject)create(0);
    Js.ReserveEmptyMapNumbers(empty, 0, 0);
    foreach (double limit in new[] {-1, 0, double.NaN, double.PositiveInfinity, (double)(1 << 20) + 1}) {
        long before = GC.GetAllocatedBytesForCurrentThread();
        Js.ReserveEmptyMapNumbers(empty, 0, limit);
        if (GC.GetAllocatedBytesForCurrentThread() != before || IndexStorage(empty) != null)
            throw new Exception("Invalid capacity hint allocated storage");
    }
    Js.ReserveEmptyMapNumbers(empty, 2, 6.5);
    var reserved = IndexStorage(empty)!;
    if (IndexCount(reserved) != 0 || Capacity(reserved) < 5 || Convert.ToDouble(empty.Get("size")) != 0)
        throw new Exception("Capacity hint changed logical contents or failed to reserve");
    if (reserved is not Dictionary<double, int>) throw new Exception("Small hint allocated a speculative range index");
    var denseEmpty = (TsObject)create(0);
    Js.ReserveEmptyMapNumbers(denseEmpty, 2, 38.5);
    if (IndexStorage(denseEmpty)?.GetType().Name != "DenseNumberIndex" ||
        Capacity(IndexStorage(denseEmpty)!) < 37 || Convert.ToDouble(denseEmpty.Get("size")) != 0)
        throw new Exception("Dense reservation changed contents or lost its hint");
    Js.CollectionSetRawNumbers(denseEmpty, 0.5, 11);
    if (IndexStorage(denseEmpty) is not Dictionary<double, int> converted || converted.EnsureCapacity(0) < 37 ||
        converted.Count != 1 || Js.CollectionGetNumberKey(denseEmpty, 0.5) != 11 || Convert.ToDouble(denseEmpty.Get("size")) != 1)
        throw new Exception("Dictionary conversion lost the capacity hint or logical contents");
    var emptySet = Js.Construct0(Js.BuiltinNamespaceById(2));
    Js.ReserveEmptyMapNumbers(emptySet, 0, 100);
    if (IndexStorage(emptySet) != null)
        throw new Exception("Map capacity hint allocated Set storage");
    int capacity = Capacity(IndexStorage(map)!);
    Js.ReserveEmptyMapNumbers(map, 0, 1000);
    if (Capacity(IndexStorage(map)!) != capacity)
        throw new Exception("Capacity hint changed a populated Map");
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
    {
        var view = Js.GetCollectionNumberView(create(5));
        var block = view.GetBlock(3);
        if (block.Length != 2 || !block.TryRead(1, out double value, out double key) || value != 5 || key != 4)
            throw new Exception("Collection block did not clip unused storage");
        foreach (int index in new[] {-1, 2}) {
            bool rejected = false;
            try {block.TryReadKey(index, out _);} catch (IndexOutOfRangeException) {rejected = true;}
            if (!rejected) throw new Exception("Collection block exposed unused storage");
        }
        foreach (int start in new[] {-1, 5}) {
            bool rejected = false;
            try {view.GetBlock(start);} catch (IndexOutOfRangeException) {rejected = true;}
            if (!rejected) throw new Exception("Collection block accepted an invalid start");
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
