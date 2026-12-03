using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    sealed class CollectionForEachFunction(bool set)
        : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("Collection method requires a receiver")), null, "forEach", 1)
    {
        internal bool Matches(object receiver) => receiver is JsKeyedCollection collection && collection.IsSet == set;
        public override object InvokeWithReceiver(object receiver, object[] arguments) =>
            CollectionForEach(CollectionReceiver(receiver, set), FunctionArgument(arguments, 0), FunctionArgument(arguments, 1), 0);
        public override object InvokeReceiver0(object receiver) =>
            CollectionForEach(CollectionReceiver(receiver, set), Undefined, Undefined, 0);
        public override object InvokeReceiverArgument1(object receiver, object callback) =>
            CollectionForEach(CollectionReceiver(receiver, set), callback, Undefined, 0);
        public override double? InvokeMethodNumber0(object receiver) =>
            Cast<double?>(InvokeReceiver0(receiver), "Collection result violates number type");
        public override double? InvokeMethodNumber1(object receiver, double? first) =>
            Cast<double?>(InvokeWithReceiver(receiver, new[] {BoxNumber(first)}), "Collection result violates number type");
        public override double? InvokeMethodNumber2(object receiver, double? first, double? second) =>
            Cast<double?>(InvokeWithReceiver(receiver, new[] {BoxNumber(first), BoxNumber(second)}), "Collection result violates number type");
    }

    static object CollectionForEach(JsKeyedCollection collection, object value, object receiver, int start)
    {
        if (value is not JsFunction callback) throw new InvalidOperationException("Collection callback is not callable");
        bool numeric = callback.SupportsArrayNumber() || callback.SupportsArrayNumberSource();
        bool numericResult = numeric && callback.SupportsNumberResult();
        bool arrayNumberResult = numeric && callback.SupportsArrayNumberResult();
        var cursor = new JsCollectionIterator(collection, 2, start);
        try {
            while (cursor.TakeEntry(out var entry)) {
                if (numeric && entry.TryReadNumbers(out double second, out double first)) {
                    if (numericResult) callback.InvokeNumber2(first, second);
                    else if (arrayNumberResult) callback.InvokeArrayNumberResult(receiver, first, second, collection);
                    else callback.InvokeArrayNumber(receiver, first, second, collection);
                } else CallCollectionEntry(callback, receiver, collection, entry);
            }
        }
        finally {cursor.Finish();}
        return Undefined;
    }

    // End this frame before the next numeric callback. The cold JIT can keep
    // argument-array temporaries alive even after explicit local assignments.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void CallCollectionEntry(JsFunction callback, object receiver, JsKeyedCollection collection, CollectionSlot entry)
    {
        entry.ReadSnapshot(out object key, out object value);
        CallMethod(callback, receiver, new[] {value, key, collection});
    }

    public static bool IsCollectionForEach(object target, object receiver) =>
        target is CollectionForEachFunction function && function.Matches(receiver);

    public static int NumberCollectionLength(object receiver) => ((JsKeyedCollection)receiver).Entries.Count;
    public static bool IsSetCollection(object receiver) => ((JsKeyedCollection)receiver).IsSet;

    // Called only while a compiler-proved arithmetic callback cannot run source
    // code or mutate this collection. No property lookup or coercion occurs.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CollectionNumberView GetCollectionNumberView(object receiver) => new((JsKeyedCollection)receiver);

    public static CollectionNumberBlock MlirCollectionBlock(object receiver, int start) => GetCollectionNumberView(receiver).GetBlock(start);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CollectionNumberBlock MlirCollectionViewBlock(CollectionNumberView view, int start) => view.GetBlock(start);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirCollectionBlockLength(CollectionNumberBlock block) => block.Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryReadCollectionNumbers(object receiver, int index, out double value, out double key) =>
        GetCollectionNumberView(receiver).TryRead(index, out value, out key);

    public static object CollectionForEachFrom(object receiver, object callback, int start) =>
        CollectionForEach((JsKeyedCollection)receiver, callback, Undefined, start);
}

// The generated arithmetic helper keeps this view only while its callback
// cannot invoke source code or mutate the collection. Fallback starts after
// that helper returns, so no view survives a callback or compaction.
public readonly ref struct CollectionNumberView
{
    readonly ReadOnlySpan<CollectionSlot[]> blocks;
    readonly int length;
    readonly bool denseNumberSet;
    internal CollectionNumberView(JsKeyedCollection collection)
    {
        blocks = collection.Entries.Blocks; length = collection.Entries.Count;
        denseNumberSet = collection.IsSet && collection.HasOnlyLiveNumberKeys;
    }
    public int Length { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => length; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public CollectionNumberBlock GetBlock(int start)
    {
        if ((uint)start >= (uint)length) throw new IndexOutOfRangeException();
        var block = blocks[start >> CollectionSlots.BlockShift];
        int offset = start & CollectionSlots.BlockMask;
        int count = Math.Min(block.Length - offset, length - start);
        return new CollectionNumberBlock(block.AsSpan(offset, count), denseNumberSet);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryRead(int index, out double value, out double key)
    {
        if ((uint)index >= (uint)length) throw new IndexOutOfRangeException();
        ref readonly var entry = ref blocks[index >> CollectionSlots.BlockShift][index & CollectionSlots.BlockMask];
        return entry.TryReadNumbers(out key, out value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryReadKey(int index, out double key)
    {
        if ((uint)index >= (uint)length) throw new IndexOutOfRangeException();
        ref readonly var entry = ref blocks[index >> CollectionSlots.BlockShift][index & CollectionSlots.BlockMask];
        return entry.TryReadNumberKey(out key);
    }
}

// Like the whole view, this slice lives only inside a source-free helper.
// Its length excludes spare capacity in the final storage block.
public readonly ref struct CollectionNumberBlock
{
    readonly ReadOnlySpan<CollectionSlot> entries;
    readonly bool denseNumberSet;
    internal CollectionNumberBlock(ReadOnlySpan<CollectionSlot> entries, bool denseNumberSet)
    {
        this.entries = entries; this.denseNumberSet = denseNumberSet;
    }
    public int Length { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => entries.Length; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryRead(int index, out double value, out double key) => entries[index].TryReadNumbers(out key, out value);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryReadKey(int index, out double key)
    {
        ref readonly var entry = ref entries[index];
        // Numeric Set factories retain the canonical key inline. Matching
        // physical/live numeric counts also proves there are no deleted slots.
        if (denseNumberSet) {key = entry.KnownNumberKey; return true;}
        return entry.TryReadNumberKey(out key);
    }
}
