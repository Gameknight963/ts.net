using System.Numerics;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

internal sealed class CollectionKeyComparer : IEqualityComparer<object>, IAlternateEqualityComparer<double, object>
{
    internal static readonly CollectionKeyComparer Instance = new();
    public new bool Equals(object first, object second) => ReferenceEquals(first, second) || ((first, second) switch
    {
        (double a, double b) => a == b || double.IsNaN(a) && double.IsNaN(b),
        (string a, string b) => StringComparer.Ordinal.Equals(a, b),
        (bool a, bool b) => a == b,
        (BigInteger a, BigInteger b) => a == b,
        _ => false
    });
    public int GetHashCode(object value) => value switch
    {
        double number => number.GetHashCode(),
        string text => StringComparer.Ordinal.GetHashCode(text),
        bool boolean => boolean.GetHashCode(),
        BigInteger integer => integer.GetHashCode(),
        _ => RuntimeHelpers.GetHashCode(value)
    };
    public bool Equals(double first, object second) => second is double number && (first == number || double.IsNaN(first) && double.IsNaN(number));
    public int GetHashCode(double value) => value.GetHashCode();
    public object Create(double value) => value;
}

internal class CollectionEntry(object key, object value)
{
    // Numeric Map entries materialize immutable boxes only for object reads.
    // Updating the raw value invalidates its cache without mutating earlier reads.
    internal static readonly object NumberTag = new();
    object storedValue = value;
    object storedKey = key;
    internal object Key
    {
        get => ReferenceEquals(storedKey, NumberTag)
            ? storedKey = ((NumberCollectionEntry)this).NumberKey : storedKey;
        set => storedKey = value;
    }
    internal object Value
    {
        get => ReferenceEquals(storedValue, NumberTag)
            ? storedValue = ((NumberCollectionEntry)this).Number : storedValue;
        set => storedValue = value;
    }
    internal double? ReadNumberValue() => ReferenceEquals(storedValue, NumberTag)
        ? ((NumberCollectionEntry)this).Number : Js.Cast<double?>(storedValue, "Collection result violates number type");
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryReadNumberKey(out double key)
    {
        if (storedKey is double number) {key = number; return true;}
        if (this is NumberCollectionEntry numeric) {key = numeric.NumberKey; return true;}
        key = 0; return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryReadNumbers(out double key, out double value)
    {
        // Both callers have checked Active, so a numeric entry's immutable key
        // is still valid even after an object read materialized its cached box.
        if (this is NumberCollectionEntry numeric) {
            key = numeric.NumberKey;
            if (ReferenceEquals(storedValue, NumberTag)) { value = numeric.Number; return true; }
            if (storedValue is double current) { value = current; return true; }
            value = 0; return false;
        }
        if (storedKey is double numberKey) key = numberKey;
        else if (ReferenceEquals(storedKey, NumberTag)) key = ((NumberCollectionEntry)this).NumberKey;
        else { key = value = 0; return false; }
        if (storedValue is double numberValue) { value = numberValue; return true; }
        if (ReferenceEquals(storedValue, NumberTag)) { value = ((NumberCollectionEntry)this).Number; return true; }
        value = 0; return false;
    }
    protected void UseNumberPayload()
    {
        // Typed updates usually have no cached box to invalidate.
        if (!ReferenceEquals(storedValue, NumberTag)) storedValue = NumberTag;
    }
    internal bool Active = true;
    internal void Remove() { Active = false; Key = Value = Js.Undefined; }
}
internal sealed class NumberCollectionEntry(double key, double value) : CollectionEntry(NumberTag, NumberTag)
{
    internal readonly double NumberKey = key == 0 ? 0d : key;
    internal double Number = value;
    internal void SetNumber(double value) { Number = value; UseNumberPayload(); }
}

// Numeric pairs stay inline until an object observer needs the existing boxed
// representation. Slot references never survive a callback or storage growth.
internal struct CollectionSlot
{
    static readonly CollectionEntry Removed = new(null, null) {Active = false};
    readonly double numberKey;
    double number;
    // null: raw Map pair; boxed double: Set's existing key box;
    // CollectionEntry: general data or an already observed numeric pair.
    object storage;
    internal CollectionSlot(double key, double value) {numberKey = key == 0 ? 0d : key; number = value; storage = null;}
    internal CollectionSlot(CollectionEntry entry) {numberKey = number = 0; storage = entry;}
    internal CollectionSlot(double key, object boxedSetKey)
    {
        System.Diagnostics.Debug.Assert(boxedSetKey is double);
        numberKey = number = key == 0 ? 0d : key;
        storage = boxedSetKey;
    }
    internal readonly bool Active
    {
        get {object current = storage; return current == null || current is double || ((CollectionEntry)current).Active;}
    }
    internal readonly double KnownNumberKey => numberKey;
    internal CollectionEntry Materialize()
    {
        object current = storage;
        if (current == null) {
            var entry = new NumberCollectionEntry(numberKey, number);
            storage = entry; return entry;
        }
        if (current is double) {
            var entry = new CollectionEntry(current, current);
            storage = entry; return entry;
        }
        return (CollectionEntry)current;
    }
    internal void ReadSnapshot(out object key, out object value)
    {
        if (storage is double) {key = value = storage; return;}
        var entry = Materialize();
        key = entry.Key; value = entry.Value;
    }
    internal readonly double? ReadNumberValue()
    {
        object current = storage;
        return current == null || current is double ? number : ((CollectionEntry)current).ReadNumberValue();
    }
    internal void SetNumber(double value)
    {
        if (storage == null) {number = value; return;}
        var entry = Materialize();
        if (entry is NumberCollectionEntry numeric) numeric.SetNumber(value);
        else entry.Value = value;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly bool TryReadNumberKey(out double key)
    {
        object current = storage;
        if (current == null || current is double) {key = numberKey; return true;}
        var entry = (CollectionEntry)current;
        if (entry.Active) return entry.TryReadNumberKey(out key);
        key = 0; return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly bool TryReadNumbers(out double key, out double value)
    {
        object current = storage;
        if (current == null || current is double) {key = numberKey; value = number; return true;}
        var entry = (CollectionEntry)current;
        if (entry.Active && entry.TryReadNumbers(out key, out value)) return true;
        key = value = 0; return false;
    }
    internal void Remove()
    {
        object current = storage;
        if (current != null && current is not double) {
            var entry = (CollectionEntry)current;
            if (entry.Active) entry.Remove();
        }
        storage = Removed; number = 0;
    }
}

public sealed partial class JsKeyedCollection : JsDescriptorObject
{
    static readonly object NullKey = new();
    internal readonly bool IsSet;
    internal CollectionSlots Entries = new();
    Dictionary<object, int> index = new(CollectionKeyComparer.Instance);
    // At most one index is active. Typed fields keep ordinary hash lookups
    // free of representation casts; reservations can choose the range index.
    Dictionary<double, int> numberIndex;
    DenseNumberIndex denseNumberIndex;
    readonly List<WeakReference<JsCollectionIterator>> iterators = new();
    int pruneAt = 64;
    internal JsKeyedCollection(bool set) { IsSet = set; }
    internal override TsObject PropertyPrototype => TryExplicitPrototype(out var prototype) ? prototype : Js.KeyedCollectionPrototype(IsSet);
    internal int Size => index.Count + NumberIndexCount;
    internal bool HasOnlyLiveNumberKeys => index.Count == 0 && NumberIndexCount == Entries.Count;
    static object Key(object value) => value ?? NullKey;
    internal bool Contains(object key) => key is double number ? ContainsNumber(number) : index.ContainsKey(Key(key));
    internal bool ContainsNumber(double key) => TryNumberPosition(key, out _);
    internal void ReserveNumbers(int capacity)
    {
        if (IsSet || Entries.Count != 0 || Size != 0) return;
        if (numberIndex != null) numberIndex.EnsureCapacity(capacity);
        else if (denseNumberIndex != null) denseNumberIndex.Reserve(capacity);
        else if (capacity >= DenseNumberIndex.MinimumCapacity) denseNumberIndex = new DenseNumberIndex(capacity);
        else numberIndex = new Dictionary<double, int>(capacity);
    }
    internal object Read(object key) => key is double number ? ReadNumber(number) : index.TryGetValue(Key(key), out int slot)
        ? Entries[slot].Materialize().Value : Js.Undefined;
    internal object ReadNumber(double key) => TryNumberPosition(key, out int slot)
        ? Entries[slot].Materialize().Value : Js.Undefined;
    internal double? ReadNumberValue(double key) => TryNumberPosition(key, out int slot)
        ? Entries[slot].ReadNumberValue() : Js.Cast<double?>(Js.Undefined, "Collection result violates number type");
    void ReserveEntry()
    {
        Entries.Reserve();
    }
    internal void Write(object key, object value)
    {
        if (key is double number) { WriteNumber(number, value, key); return; }
        object lookup = Key(key);
        if (index.TryGetValue(lookup, out int slot)) { if (!IsSet) Entries[slot].Materialize().Value = value; return; }
        var entry = new CollectionSlot(new CollectionEntry(key, IsSet ? key : value));
        ReserveEntry();
        index.Add(lookup, Entries.Count);
        Entries.AddReserved(entry);
    }
    internal void WriteNumber(double key, object value, object boxedKey = null)
    {
        if (TryNumberPosition(key, out int slot)) { if (!IsSet) Entries[slot].Materialize().Value = value; return; }
        // Reuse boxes already supplied by the general calling convention.
        object boxed = key == 0 ? 0d : boxedKey ?? key;
        var entry = IsSet ? new CollectionSlot(key, boxed) : new CollectionSlot(new CollectionEntry(boxed, value));
        ReserveEntry();
        AddNumberPosition(key, Entries.Count);
        Entries.AddReserved(entry);
    }
    // Map.set's numeric entry point can retain the value without first boxing it.
    internal void WriteMapNumbers(double key, double? value)
    {
        if (!value.HasValue) { WriteNumber(key, Js.Undefined); return; }
        double number = value.GetValueOrDefault();
        if (TryNumberPosition(key, out int slot))
        {
            Entries[slot].SetNumber(number);
            return;
        }
        var entry = new CollectionSlot(key, number);
        ReserveEntry();
        AddNumberPosition(key, Entries.Count);
        Entries.AddReserved(entry);
    }
    internal bool Remove(object key)
    {
        if (key is double number) return RemoveNumber(number);
        if (!index.Remove(Key(key), out int slot)) return false;
        Entries[slot].Remove(); Compact(); return true;
    }
    internal bool RemoveNumber(double key)
    {
        if (!RemoveNumberPosition(key, out int slot)) return false;
        Entries[slot].Remove(); Compact(); return true;
    }
    internal void ClearEntries()
    {
        for (int i = 0; i < Entries.Count; i++) Entries[i].Remove();
        index.Clear(); ClearNumberPositions(); Compact();
    }
    internal void Register(JsCollectionIterator iterator)
    {
        if (iterators.Count >= pruneAt)
        {
            iterators.RemoveAll(reference => !reference.TryGetTarget(out var cursor) || cursor.Owner != this);
            pruneAt = Math.Max(64, iterators.Count * 2);
        }
        iterators.Add(new(iterator));
    }
    void Compact()
    {
        if (Entries.Count <= (long)Size * 2 + 64) return;
        CompactEntries();
    }
    // Keep the captured cursor-remapping state off ordinary deletion paths.
    [MethodImpl(MethodImplOptions.NoInlining)]
    void CompactEntries()
    {
        var positions = new int[Entries.Count + 1];
        var live = new CollectionSlots(Size);
        var lookup = new Dictionary<object, int>(index.Count, CollectionKeyComparer.Instance);
        var numbers = numberIndex == null && denseNumberIndex == null ? null : new Dictionary<double, int>(NumberIndexCount);
        for (int i = 0; i < Entries.Count; i++)
        {
            positions[i] = live.Count;
            var entry = Entries[i];
            if (!entry.Active) continue;
            if (entry.TryReadNumberKey(out double number)) numbers.Add(number, live.Count);
            else lookup.Add(Key(entry.Materialize().Key), live.Count);
            live.Add(entry);
        }
        positions[Entries.Count] = live.Count;
        iterators.RemoveAll(reference =>
        {
            if (!reference.TryGetTarget(out var cursor) || cursor.Owner != this) return true;
            cursor.Position = positions[cursor.Position]; return false;
        });
        Entries = live; index = lookup; numberIndex = numbers; denseNumberIndex = null;
    }
}

public sealed class JsCollectionIterator : JsDescriptorObject
{
    internal JsKeyedCollection Owner;
    internal int Position;
    readonly int mode; // 0: keys, 1: values, 2: entries
    readonly bool set;
    internal bool IsSetIterator => set;
    bool cached;
    object key, value;
    internal JsCollectionIterator(JsKeyedCollection owner, int mode, int position = 0)
    {
        Owner = owner; this.mode = mode; set = owner.IsSet; Position = position; owner.Register(this);
    }
    internal override TsObject PropertyPrototype => TryExplicitPrototype(out var prototype) ? prototype : Js.KeyedIteratorPrototype(set);
    internal bool Ensure()
    {
        if (cached) return true;
        if (Owner == null) return false;
        while (Position < Owner.Entries.Count)
        {
            ref var slot = ref Owner.Entries[Position++];
            if (!slot.Active) continue;
            slot.ReadSnapshot(out key, out value); cached = true; return true;
        }
        Finish(); return false;
    }
    internal bool Take(out object first, out object second)
    {
        if (!Ensure()) { first = second = Js.Undefined; return false; }
        first = key; second = value; key = value = null; cached = false; return true;
    }
    // forEach owns this cursor and never caches an iterator result. Keep its
    // registered position so deletion and compaction still adjust the next slot.
    internal bool TakeEntry(out CollectionSlot entry)
    {
        while (Owner != null && Position < Owner.Entries.Count)
        {
            ref var slot = ref Owner.Entries[Position++];
            if (slot.Active) {
                // Map observations cache mutable values in the actual slot.
                // A numeric Set already holds its complete immutable box.
                if (!Owner.IsSet) slot.Materialize();
                entry = slot; return true;
            }
        }
        entry = default; Finish(); return false;
    }
    internal object TakeValue()
    {
        if (!Take(out object first, out object second)) return Js.Undefined;
        return mode == 0 ? first : mode == 1 ? second : new JsArray(new[] { first, set ? first : second });
    }
    internal void Finish() { Owner = null; cached = false; key = value = null; }
    internal object Next()
    {
        bool more = Ensure();
        var result = new JsDynamicObject();
        result.DefineOwn("value", more ? TakeValue() : Js.Undefined);
        result.DefineOwn("done", Js.BoxBoolean(!more)); return result;
    }
}

public static partial class Js
{
    interface ICollectionNumberKeyMethod
    {
        object InvokeNumberKey(object receiver, double? key);
    }
    public static object CallCollectionNumberKey(object target, object receiver, double? key) =>
        target is ICollectionNumberKeyMethod method ? method.InvokeNumberKey(SuperReceiver(receiver), key)
        : target is INumberArgumentFunction function ? function.InvokeNumberArgument(key)
        : InvokeReceiver(target, receiver, new[] { BoxNumber(key) });
    sealed class CollectionKeyFunction(bool set, bool remove) : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("Collection method requires a receiver")), null, remove ? "delete" : "has", 1), ICollectionNumberKeyMethod
    {
        internal bool Matches(bool expectedSet, bool expectedRemove) => set == expectedSet && remove == expectedRemove;
        internal static bool NumberKey(JsKeyedCollection collection, double? key, bool remove) => key.HasValue
            ? remove ? collection.RemoveNumber(key.Value) : collection.ContainsNumber(key.Value)
            : remove ? collection.Remove(Undefined) : collection.Contains(Undefined);
        public override object InvokeWithReceiver(object receiver, object[] arguments)
        {
            var collection = CollectionReceiver(receiver, set);
            object key = FunctionArgument(arguments, 0);
            return BoxBoolean(remove ? collection.Remove(key) : collection.Contains(key));
        }
        public override object InvokeReceiverArgument1(object receiver, object value)
        {
            var collection = CollectionReceiver(receiver, set);
            return BoxBoolean(remove ? collection.Remove(value) : collection.Contains(value));
        }
        public object InvokeNumberKey(object receiver, double? key)
        {
            var collection = CollectionReceiver(receiver, set);
            return BoxBoolean(NumberKey(collection, key, remove));
        }
    }
    public static object CallCollectionNumberPair(object target, object receiver, double? first, double? second) =>
        target is MapSetFunction method ? method.InvokeNumbers(SuperReceiver(receiver), first, second)
        : InvokeReceiver(target, receiver, new[] { BoxNumber(first), BoxNumber(second) });
    sealed class MapSetFunction() : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("Map.set requires a receiver")), null, "set", 2)
    {
        static object Set(object receiver, object key, object value)
        {
            var map = CollectionReceiver(receiver, false); map.Write(key, value); return map;
        }
        public override object InvokeWithReceiver(object receiver, object[] arguments) => Set(receiver, FunctionArgument(arguments, 0), FunctionArgument(arguments, 1));
        internal object InvokeNumbers(object receiver, double? first, double? second)
        {
            var map = CollectionReceiver(receiver, false);
            return SetNumbers(map, first, second);
        }
        internal static object SetNumbers(JsKeyedCollection map, double? first, double? second)
        {
            if (first.HasValue) map.WriteMapNumbers(first.Value, second);
            else map.Write(Undefined, BoxNumber(second));
            return map;
        }
        public override double? InvokeMethodNumber0(object receiver) => Cast<double?>(Set(receiver, Undefined, Undefined), "Collection result violates number type");
        public override double? InvokeMethodNumber1(object receiver, double? first) => Cast<double?>(Set(receiver, BoxNumber(first), Undefined), "Collection result violates number type");
        public override double? InvokeMethodNumber2(object receiver, double? first, double? second) => Cast<double?>(InvokeNumbers(receiver, first, second), "Collection result violates number type");
    }
    sealed class MapGetFunction() : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("Map.get requires a receiver")), null, "get", 1), ICollectionNumberKeyMethod
    {
        public override object InvokeWithReceiver(object receiver, object[] arguments) => CollectionReceiver(receiver, false).Read(FunctionArgument(arguments, 0));
        public override object InvokeReceiverArgument1(object receiver, object value) => CollectionReceiver(receiver, false).Read(value);
        public object InvokeNumberKey(object receiver, double? first)
        {
            var map = CollectionReceiver(receiver, false);
            return first.HasValue ? map.ReadNumber(first.Value) : map.Read(Undefined);
        }
        public override double? InvokeMethodNumber1(object receiver, double? first)
        {
            var map = CollectionReceiver(receiver, false);
            return ReadNumber(map, first);
        }
        internal static double? ReadNumber(JsKeyedCollection map, double? first)
        {
            return first.HasValue ? map.ReadNumberValue(first.Value)
                : Cast<double?>(map.Read(Undefined), "Collection result violates number type");
        }
    }
    sealed class CollectionMethod(string name, int length, Func<object, object[], object> action)
        : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("Collection method requires a receiver")), null, name, length)
    {
        internal bool HasAction(Func<object, object[], object> expected) => action == expected;
        public override object InvokeWithReceiver(object receiver, object[] arguments) => action(receiver, arguments);
        public override double? InvokeMethodNumber0(object receiver) => Cast<double?>(action(receiver, Array.Empty<object>()), "Collection result violates number type");
        public override double? InvokeMethodNumber1(object receiver, double? first) => Cast<double?>(action(receiver, new[] { BoxNumber(first) }), "Collection result violates number type");
        public override double? InvokeMethodNumber2(object receiver, double? first, double? second) => Cast<double?>(action(receiver, new[] { BoxNumber(first), BoxNumber(second) }), "Collection result violates number type");
    }
    static JsKeyedCollection CollectionReceiver(object receiver, bool set) => receiver is JsKeyedCollection collection && collection.IsSet == set ? collection : throw new InvalidOperationException("Incompatible collection receiver");
    sealed class CollectionConstructor : NativeNamespaceFunction
    {
        readonly bool set;
        internal CollectionConstructor(bool set) : base(set ? "Set" : "Map", static _ => throw new InvalidOperationException("Collection constructor requires new"), 0)
        {
            this.set = set;
            string speciesKey = PropertyKey(SpeciesSymbol);
            var speciesGetter = new ConstructorSpeciesGetter();
            Member(speciesKey, Undefined); DefineAccessor(speciesKey, speciesGetter, 1);
            speciesGetter.InferPropertyName("get [Symbol.species]");
            var prototype = new JsCreatedObject();
            prototype.SetPrototype(DefaultClassObjectPrototype);
            prototype.DefineMethod("constructor", this);
            prototype.DefineMethod(PropertyKey(ToStringTagSymbol), set ? "Set" : "Map", false);
            CollectionMethod Method(string name, int length, Func<JsKeyedCollection, object[], object> action) =>
                new(name, length, (receiver, arguments) => action(CollectionReceiver(receiver, set), arguments));
            prototype.Define(new("size", Undefined, Method("get size", 0, (collection, _) => (double)collection.Size), null, true, false, false, true));
            prototype.DefineMethod("has", new CollectionKeyFunction(set, false));
            prototype.DefineMethod("delete", new CollectionKeyFunction(set, true));
            prototype.DefineMethod("clear", Method("clear", 0, (collection, _) => { collection.ClearEntries(); return Undefined; }));
            prototype.DefineMethod(set ? "add" : "set", set
                ? Method("add", 1, (collection, args) => { collection.Write(FunctionArgument(args, 0), Undefined); return collection; })
                : new MapSetFunction());
            if (!set) prototype.DefineMethod("get", new MapGetFunction());
            if (!set) foreach (bool computed in new[] {false,true}) {
                string name = computed ? "getOrInsertComputed" : "getOrInsert";
                prototype.DefineMethod(name,Method(name,2,(collection,args) => {
                    object key = FunctionArgument(args,0);
                    JsFunction callback = computed ? FunctionArgument(args,1) as JsFunction ?? throw new InvalidOperationException("Map callback must be callable") : null;
                    if (key is double number && number == 0) key = 0d;
                    if (collection.Contains(key)) return collection.Read(key);
                    object value = computed ? callback.InvokeWithReceiver(Undefined,new[] {key}) : FunctionArgument(args,1);
                    collection.Write(key,value); return value;
                }));
            }
            var values = Method("values", 0, (collection, _) => new JsCollectionIterator(collection, 1));
            prototype.DefineMethod("values", values);
            prototype.DefineMethod("keys", set ? values : Method("keys", 0, (collection, _) => new JsCollectionIterator(collection, 0)));
            var entries = Method("entries", 0, (collection, _) => new JsCollectionIterator(collection, 2));
            prototype.DefineMethod("entries", entries);
            prototype.DefineMethod(PropertyKey(IteratorSymbol), set ? values : entries);
            prototype.DefineMethod("forEach", new CollectionForEachFunction(set));
            if (set)
            {
                prototype.DefineMethod("symmetricDifference", Method("symmetricDifference", 1, (collection, args) => SetSymmetricDifference(collection, FunctionArgument(args, 0))));
                prototype.DefineMethod("isSubsetOf", Method("isSubsetOf", 1, (collection, args) => TestSetRelation(collection, FunctionArgument(args, 0), SetRelation.Subset)));
                prototype.DefineMethod("isSupersetOf", Method("isSupersetOf", 1, (collection, args) => TestSetRelation(collection, FunctionArgument(args, 0), SetRelation.Superset)));
                prototype.DefineMethod("isDisjointFrom", Method("isDisjointFrom", 1, (collection, args) => TestSetRelation(collection, FunctionArgument(args, 0), SetRelation.Disjoint)));
            }
            if (set) prototype.DefineMethod("intersection", Method("intersection", 1, (collection, args) => SetIntersection(collection, FunctionArgument(args, 0))));
            if (set) prototype.DefineMethod("difference", Method("difference", 1, (collection, args) => SetDifference(collection, FunctionArgument(args, 0))));
            if (set) prototype.DefineMethod("union", Method("union", 1, (collection, args) => SetUnion(collection, FunctionArgument(args, 0))));
            if (!set) Member("groupBy", new JsFunction((FunctionBody)(args => MapGroupBy(FunctionArgument(args, 0), FunctionArgument(args, 1))), null, "groupBy", 2));
            UseObjectPrototype(prototype);
        }
        object Create(object[] arguments, TsObject prototype)
        {
            var result = new JsKeyedCollection(set); if (prototype != null) result.SetPrototype(prototype);
            object input = FunctionArgument(arguments, 0);
            if (IsNullish(input)) return result;
            object adder = result.Get(set ? "add" : "set");
            if (adder is not JsFunction) throw new InvalidOperationException("Collection adder is not callable");
            object source = Iteration.Start(input);
            int position = 0; bool closeable = false;
            try
            {
                while (true)
                {
                    closeable = false;
                    if (position >= Iteration.Length(source)) break;
                    object value = Iteration.Value(source, position);
                    position += Iteration.Step(source, position); closeable = true;
                    if (set) CallMethod(adder, result, new[] { value });
                    else
                    {
                        if (value is not TsObject) throw new InvalidOperationException("Map entry is not an object");
                        object key = Js.Get(value, "0"), item = Js.Get(value, "1");
                        CallMethod(adder, result, new[] { key, item });
                    }
                }
            }
            catch { if (closeable) CloseIterationAt(source, position, true); throw; }
            return result;
        }
        public override object Construct(object[] arguments) => Create(arguments, null);
        internal override bool CanInitializeDerived => true;
        internal override object InitializeDerived(object instance, object[] arguments) => Create(arguments, ((TsObject)instance).PropertyPrototype);
    }
    static class CollectionIteratorPrototypes
    {
        internal static readonly JsFunction MapNext = Next(false), SetNext = Next(true);
        internal static readonly TsObject Map = Create(false), Set = Create(true);
        static JsFunction Next(bool set) => new CollectionMethod("next", 0, (receiver, _) => receiver is JsCollectionIterator iterator && iterator.IsSetIterator == set ? iterator.Next() : throw new InvalidOperationException("Incompatible iterator receiver"));
        static TsObject Create(bool set)
        {
            var prototype = new JsCreatedObject();
            prototype.SetPrototype(NativeIteratorPrototype);
            prototype.DefineMethod("next", set ? SetNext : MapNext);
            prototype.DefineMethod(PropertyKey(ToStringTagSymbol), set ? "Set Iterator" : "Map Iterator", false);
            return prototype;
        }
    }
    internal static TsObject KeyedIteratorPrototype(bool set) => set ? CollectionIteratorPrototypes.Set : CollectionIteratorPrototypes.Map;
    internal static JsFunction KeyedIteratorIntrinsicNext(bool set) => set ? CollectionIteratorPrototypes.SetNext : CollectionIteratorPrototypes.MapNext;
    internal static TsObject KeyedCollectionPrototype(bool set) => (TsObject)(set ? RuntimeNamespaces.Set : RuntimeNamespaces.Map).Get("prototype");
}
