using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

public static partial class Js
{
    static readonly object UncachedMlirConst = new();
    struct MlirSlot
    {
        internal object Value;
        internal double? Number;
        internal int Symbol;
        internal bool Occupied, Initialized, Constant, Numeric;
        internal static MlirSlot General(int symbol, object value, bool initialized, bool constant)
            => new() { Symbol = symbol, Value = value, Occupied = true, Initialized = initialized, Constant = constant };
        internal static MlirSlot NumericValue(int symbol, double? value, bool initialized, bool constant)
            => new() { Symbol = symbol, Number = value, Numeric = true,
                Occupied = true, Initialized = initialized, Constant = constant };
    }
    sealed class MlirLegacyCell(MlirSlot data) { internal MlirSlot Data = data; }
    sealed class MlirFrame(MlirFrame parent)
    {
        internal readonly MlirFrame Parent = parent;
        internal readonly MlirFrame Root = parent == null ? null : parent.Root ?? parent;
        MlirSlot first;
        object more;
        internal MlirFrame(MlirFrame parent, int count) : this(parent)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            if (count != 0) more = count == 1 ? Array.Empty<MlirSlot>() : new MlirSlot[count - 1];
        }
        internal void Declare(MlirSlot value)
        {
            if (more is MlirSlot[]) throw new InvalidOperationException("Indexed lexical layout cannot be changed");
            if (!first.Occupied) { first = value; return; }
            if (first.Symbol == value.Symbol) throw new ArgumentException("A lexical binding with the same symbol already exists", "symbol");
            if (more == null) more = new Dictionary<int, MlirLegacyCell>();
            ((Dictionary<int, MlirLegacyCell>)more).Add(value.Symbol, new(value));
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ref MlirSlot OwnSlot(int slot) => ref (slot == 0 ? ref first : ref ((MlirSlot[])more)[slot - 1]);
        internal object ProbeOwnValue(int symbol, int slot)
        {
            if (slot != 0 && (more is not MlirSlot[] slots || (uint)(slot - 1) >= (uint)slots.Length)) return null;
            ref var value = ref OwnSlot(slot);
            return value.Occupied && value.Initialized && !value.Numeric && value.Symbol == symbol ? value.Value : null;
        }

        internal void DeclareSlot(int slot, MlirSlot value)
        {
            if (more is not MlirSlot[] slots || slot < 0 || slot > slots.Length) throw new ArgumentOutOfRangeException(nameof(slot));
            if (first.Occupied && first.Symbol == value.Symbol)
                throw new ArgumentException("A lexical binding with the same symbol already exists", "symbol");
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Occupied && slots[i].Symbol == value.Symbol)
                    throw new ArgumentException("A lexical binding with the same symbol already exists", "symbol");
            if (slot == 0) {
                if (first.Occupied) throw new ArgumentException("Lexical slot is occupied", nameof(slot));
                first = value;
            } else {
                if (slots[slot - 1].Occupied) throw new ArgumentException("Lexical slot is occupied", nameof(slot));
                slots[slot - 1] = value;
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ref MlirSlot FindSlot(int symbol, int slot)
        {
            if (first.Occupied && first.Symbol == symbol) return ref first;
            if (more is MlirSlot[] slots && slot > 0 && (uint)(slot - 1) < (uint)slots.Length &&
                slots[slot - 1].Occupied && slots[slot - 1].Symbol == symbol)
                return ref slots[slot - 1];
            // The common parameter capture is the first slot in the parent.
            // A dictionary in this frame could shadow it at any ordinal.
            if (slot == 0 && more is not Dictionary<int, MlirLegacyCell> && Parent is { } parent &&
                parent.first.Occupied && parent.first.Symbol == symbol) return ref parent.first;
            return ref FindSlotSlow(symbol, slot);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        ref MlirSlot FindSlotSlow(int symbol, int slot)
        {
            // Indexed reads require the compiler's globally aligned symbol
            // ordinal. Legacy frames search by symbol regardless of ordinal.
            for (var frame = this; frame != null; frame = frame.Parent) {
                if (frame.first.Occupied && frame.first.Symbol == symbol) return ref frame.first;
                if (frame.more is MlirSlot[] slots) {
                    if (slot > 0 && (uint)(slot - 1) < (uint)slots.Length && slots[slot - 1].Occupied && slots[slot - 1].Symbol == symbol)
                        return ref slots[slot - 1];
                } else if (frame.more is Dictionary<int, MlirLegacyCell> dictionary && dictionary.TryGetValue(symbol, out var cell)) return ref cell.Data;
            }
            throw new InvalidOperationException("Lexical binding has no environment");
        }
        internal object CacheConst(int symbol, int slot)
        {
            static object Snapshot(ref MlirSlot value) => value.Initialized && value.Constant && !value.Numeric
                ? value.Value : UncachedMlirConst;
            for (var frame = this; frame != null; frame = frame.Parent) {
                if (frame.first.Occupied && frame.first.Symbol == symbol) return Snapshot(ref frame.first);
                if (frame.more is MlirSlot[] slots) {
                    if (slot > 0 && (uint)(slot - 1) < (uint)slots.Length && slots[slot - 1].Occupied && slots[slot - 1].Symbol == symbol)
                        return Snapshot(ref slots[slot - 1]);
                } else if (frame.more is Dictionary<int, MlirLegacyCell> dictionary && dictionary.TryGetValue(symbol, out var cell))
                    return Snapshot(ref cell.Data);
            }
            return UncachedMlirConst;
        }
        internal object ProbeValue(int symbol, int slot)
        {
            static object ReadyValue(in MlirSlot value) => value.Initialized && !value.Numeric ? value.Value : null;
            // Use the same scope order as FindSlot. A matching binding that
            // cannot be read must stop the search so it still shadows parents.
            for (var frame = this; frame != null; frame = frame.Parent) {
                if (frame.first.Occupied && frame.first.Symbol == symbol) return ReadyValue(in frame.first);
                if (frame.more is MlirSlot[] slots) {
                    if (slot > 0 && (uint)(slot - 1) < (uint)slots.Length && slots[slot - 1].Occupied && slots[slot - 1].Symbol == symbol)
                        return ReadyValue(in slots[slot - 1]);
                } else if (frame.more is Dictionary<int, MlirLegacyCell> dictionary && dictionary.TryGetValue(symbol, out var cell))
                    return ReadyValue(in cell.Data);
            }
            return null;
        }

        internal double? ProbeNumber(int symbol, int slot, bool requireWritable)
        {
            static double? Snapshot(ref MlirSlot value, bool requireWritable) =>
                value.Initialized && value.Numeric && (!requireWritable || !value.Constant) ? value.Number : null;
            for (var frame = this; frame != null; frame = frame.Parent) {
                if (frame.first.Occupied && frame.first.Symbol == symbol) return Snapshot(ref frame.first, requireWritable);
                if (frame.more is MlirSlot[] slots) {
                    if (slot > 0 && (uint)(slot - 1) < (uint)slots.Length && slots[slot - 1].Occupied && slots[slot - 1].Symbol == symbol)
                        return Snapshot(ref slots[slot - 1], requireWritable);
                } else if (frame.more is Dictionary<int, MlirLegacyCell> dictionary && dictionary.TryGetValue(symbol, out var cell))
                    return Snapshot(ref cell.Data, requireWritable);
            }
            return null;
        }
        internal ref MlirSlot Find(int symbol)
        {
            for (var frame = this; frame != null; frame = frame.Parent) {
                if (frame.first.Occupied && frame.first.Symbol == symbol) return ref frame.first;
                if (frame.more is Dictionary<int, MlirLegacyCell> dictionary && dictionary.TryGetValue(symbol, out var cell)) return ref cell.Data;
                if (frame.more is MlirSlot[] slots)
                    for (int i = 0; i < slots.Length; i++)
                        if (slots[i].Occupied && slots[i].Symbol == symbol) return ref slots[i];
            }
            throw new InvalidOperationException("Lexical binding has no environment");
        }
        internal MlirFrame Clone()
        {
            var copy = new MlirFrame(Parent) { first = first };
            if (more is MlirSlot[] slots) copy.more = slots.Length == 0 ? Array.Empty<MlirSlot>() : (MlirSlot[])slots.Clone();
            else if (more is Dictionary<int, MlirLegacyCell> dictionary) {
                var copied = new Dictionary<int, MlirLegacyCell>(dictionary.Count);
                foreach (var (symbol, cell) in dictionary) copied.Add(symbol, new(cell.Data));
                copy.more = copied;
            }
            return copy;
        }
    }
    public static object MlirFrameCreate(object parent) => new MlirFrame(IsUndefined(parent) ? null : (MlirFrame)parent);
    public static object MlirFrameCreateSlots(object parent, int count) => new MlirFrame(IsUndefined(parent) ? null : (MlirFrame)parent, count);
    public static object MlirFrameRoot(object environment)
    {
        var frame = (MlirFrame)environment; return frame.Root ?? frame;
    }
    public static void MlirFrameDeclare(object environment, int symbol, object value, bool initialized, bool constant)
        => ((MlirFrame)environment).Declare(MlirSlot.General(symbol, value, initialized, constant));
    public static void MlirFrameDeclareSlot(object environment, int symbol, int slot, object value, bool initialized, bool constant)
        => ((MlirFrame)environment).DeclareSlot(slot, MlirSlot.General(symbol, value, initialized, constant));
    public static void MlirFrameDeclareNumberSlot(object environment, int symbol, int slot, double? value, bool initialized, bool constant)
        => ((MlirFrame)environment).DeclareSlot(slot, MlirSlot.NumericValue(symbol, value, initialized, constant));
    public static object MlirFrameRead(object environment, int symbol) => ReadMlirSlot(ref ((MlirFrame)environment).Find(symbol));
    public static object MlirFrameReadSlot(object environment, int symbol, int slot) => ReadMlirSlot(ref ((MlirFrame)environment).FindSlot(symbol, slot));
    static object ReadMlirSlot(ref MlirSlot value)
    {
        CheckInitialized(value.Initialized);
        return value.Numeric ? BoxNumber(NumberInSlot(ref value)) : value.Value;
    }
    static double? NumberInSlot(ref MlirSlot value) => value.Number;
    static void CheckMlirSlotWrite(ref MlirSlot value, bool initialize)
    {
        if (!initialize) CheckInitialized(value.Initialized);
        if (value.Constant && value.Initialized) throw new InvalidOperationException("Cannot assign to a constant binding");
    }
    static void SetNumberInSlot(ref MlirSlot target, double? value)
    {
        target.Number = value; target.Initialized = true;
    }
    static void WriteMlirSlot(ref MlirSlot target, object value, bool initialize)
    {
        CheckMlirSlotWrite(ref target, initialize);
        if (target.Numeric) SetNumberInSlot(ref target, MlirCheckedNumber(value));
        else { target.Value = value; target.Initialized = true; }
    }
    public static void MlirFrameWrite(object environment, int symbol, object value, bool initialize)
        => WriteMlirSlot(ref ((MlirFrame)environment).Find(symbol), value, initialize);
    public static void MlirFrameWriteSlot(object environment, int symbol, int slot, object value, bool initialize)
        => WriteMlirSlot(ref ((MlirFrame)environment).FindSlot(symbol, slot), value, initialize);
    // These source-only paths trust the compiler's all-alias storage decision.
    // Generic frame APIs retain numeric/value interoperability for legacy code.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirFrameReadValueSlot(object environment, int symbol, int slot)
    {
        ref var value = ref ((MlirFrame)environment).FindSlot(symbol, slot);
        CheckInitialized(value.Initialized); return value.Value;
    }
    public static object MlirFrameCacheConst(object environment, int symbol, int slot) => environment is MlirFrame frame
        ? frame.CacheConst(symbol, slot) : UncachedMlirConst;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool MlirConstCacheMiss(object cached) => ReferenceEquals(cached, UncachedMlirConst);
    public static double? MlirFrameProbeNumber(object environment, int symbol, int slot) =>
        environment is MlirFrame frame ? frame.ProbeNumber(symbol, slot, requireWritable: true) : null;
    public static double? MlirFrameProbeReadNumber(object environment, int symbol, int slot) =>
        environment is MlirFrame frame ? frame.ProbeNumber(symbol, slot, requireWritable: false) : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirFrameReadCachedConst(object cached, object environment, int symbol, int slot) =>
        ReferenceEquals(cached, UncachedMlirConst) ? MlirFrameReadValueSlot(environment, symbol, slot) : cached;
    public static void MlirFrameWriteValueSlot(object environment, int symbol, int slot, object value, bool initialize)
    {
        ref var target = ref ((MlirFrame)environment).FindSlot(symbol, slot);
        CheckMlirSlotWrite(ref target, initialize); target.Value = value; target.Initialized = true;
    }
    public static double? MlirFrameReadNumberSlot(object environment, int symbol, int slot)
    {
        ref var value = ref ((MlirFrame)environment).FindSlot(symbol, slot);
        CheckInitialized(value.Initialized);
        return value.Numeric ? NumberInSlot(ref value) : MlirCheckedNumber(value.Value);
    }
    public static void MlirFrameWriteNumberSlot(object environment, int symbol, int slot, double? value, bool initialize)
    {
        ref var target = ref ((MlirFrame)environment).FindSlot(symbol, slot);
        CheckMlirSlotWrite(ref target, initialize);
        if (target.Numeric) SetNumberInSlot(ref target, value);
        else { target.Value = BoxNumber(value); target.Initialized = true; }
    }
    public static double? MlirFrameReadTypedNumberSlot(object environment, int symbol, int slot)
    {
        ref var value = ref ((MlirFrame)environment).FindSlot(symbol, slot);
        CheckInitialized(value.Initialized); return NumberInSlot(ref value);
    }
    public static void MlirFrameWriteTypedNumberSlot(object environment, int symbol, int slot, double? value, bool initialize)
    {
        ref var target = ref ((MlirFrame)environment).FindSlot(symbol, slot);
        CheckMlirSlotWrite(ref target, initialize); SetNumberInSlot(ref target, value);
    }
    // The emitter proves the binding belongs to this frame at the given slot.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirReadOwnFrameValue(object environment, int slot)
    {
        ref var value = ref ((MlirFrame)environment).OwnSlot(slot);
        CheckInitialized(value.Initialized);
        return value.Value;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadOwnFrameNumber(object environment, int slot)
    {
        ref var value = ref ((MlirFrame)environment).OwnSlot(slot);
        CheckInitialized(value.Initialized);
        return NumberInSlot(ref value);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteOwnFrameValue(object environment, int slot, object value, bool initialize)
    {
        ref var target = ref ((MlirFrame)environment).OwnSlot(slot);
        CheckMlirSlotWrite(ref target, initialize);
        target.Value = value;
        target.Initialized = true;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteOwnFrameNumber(object environment, int slot, double? value, bool initialize)
    {
        ref var target = ref ((MlirFrame)environment).OwnSlot(slot);
        CheckMlirSlotWrite(ref target, initialize);
        SetNumberInSlot(ref target, value);
    }
    public static object MlirFrameClone(object environment) => ((MlirFrame)environment).Clone();
}
