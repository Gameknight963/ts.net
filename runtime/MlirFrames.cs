using System;
using System.Collections.Generic;

public static partial class Js
{
    sealed class MlirCell(object value, bool initialized, bool constant)
    {
        internal object Value = value;
        internal bool Initialized = initialized;
        internal readonly bool Constant = constant;
    }
    sealed class MlirFrame(MlirFrame parent)
    {
        internal readonly MlirFrame Parent = parent;
        internal readonly MlirFrame Root = parent == null ? null : parent.Root ?? parent;
        int firstSymbol;
        MlirCell first;
        object more;
        readonly struct Slot(int symbol, MlirCell cell)
        {
            internal readonly int Symbol = symbol;
            internal readonly MlirCell Cell = cell;
        }
        internal MlirFrame(MlirFrame parent, int count) : this(parent)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            if (count != 0) more = count == 1 ? Array.Empty<Slot>() : new Slot[count - 1];
        }
        internal void Declare(int symbol, MlirCell cell)
        {
            if (more is Slot[]) throw new InvalidOperationException("Indexed lexical layout cannot be changed");
            if (first == null) { firstSymbol = symbol; first = cell; return; }
            if (firstSymbol == symbol) throw new ArgumentException("A lexical binding with the same symbol already exists", nameof(symbol));
            if (more == null) more = new Dictionary<int, MlirCell>();
            ((Dictionary<int, MlirCell>)more).Add(symbol, cell);
        }
        internal void DeclareSlot(int symbol, int slot, MlirCell cell)
        {
            if (more is not Slot[] slots || slot < 0 || slot > slots.Length) throw new ArgumentOutOfRangeException(nameof(slot));
            if (first != null && firstSymbol == symbol)
                throw new ArgumentException("A lexical binding with the same symbol already exists", nameof(symbol));
            foreach (var entry in slots)
                if (entry.Cell != null && entry.Symbol == symbol)
                    throw new ArgumentException("A lexical binding with the same symbol already exists", nameof(symbol));
            if (slot == 0) {
                if (first != null) throw new ArgumentException("Lexical slot is occupied", nameof(slot));
                firstSymbol = symbol; first = cell;
            } else {
                if (slots[slot - 1].Cell != null) throw new ArgumentException("Lexical slot is occupied", nameof(slot));
                slots[slot - 1] = new(symbol, cell);
            }
        }
        internal MlirCell FindSlot(int symbol, int slot)
        {
            // Capture analysis assigns each symbol the same ordinal in every
            // scope declaring it, including parameter/body-var aliases.
            // Indexed reads require that compiler ordinal; legacy frames use
            // only the symbol. Find remains the arbitrary-symbol lookup API.
            for (var frame = this; frame != null; frame = frame.Parent) {
                if (frame.first != null && frame.firstSymbol == symbol) return frame.first;
                if (frame.more is Slot[] slots) {
                    if (slot > 0 && (uint)(slot - 1) < (uint)slots.Length) {
                        var entry = slots[slot - 1];
                        if (entry.Cell != null && entry.Symbol == symbol) return entry.Cell;
                    }
                } else if (frame.more is Dictionary<int, MlirCell> dictionary && dictionary.TryGetValue(symbol, out var cell)) return cell;
            }
            throw new InvalidOperationException("Lexical binding has no environment");
        }
        internal MlirCell Find(int symbol)
        {
            for (var frame = this; frame != null; frame = frame.Parent)
            {
                if (frame.first != null && frame.firstSymbol == symbol) return frame.first;
                if (frame.more is Dictionary<int, MlirCell> dictionary && dictionary.TryGetValue(symbol, out var cell)) return cell;
                if (frame.more is Slot[] slots)
                    foreach (var entry in slots)
                        if (entry.Cell != null && entry.Symbol == symbol) return entry.Cell;
            }
            throw new InvalidOperationException("Lexical binding has no environment");
        }
        internal MlirFrame Clone()
        {
            if (more is Slot[] slots) {
                var indexedCopy = new MlirFrame(Parent, slots.Length + 1);
                if (first != null) { indexedCopy.firstSymbol = firstSymbol; indexedCopy.first = new(first.Value, first.Initialized, first.Constant); }
                var copiedSlots = (Slot[])indexedCopy.more;
                for (int i = 0; i < slots.Length; i++) {
                    var entry = slots[i];
                    if (entry.Cell != null) copiedSlots[i] = new(entry.Symbol, new(entry.Cell.Value, entry.Cell.Initialized, entry.Cell.Constant));
                }
                return indexedCopy;
            }
            var copy = new MlirFrame(Parent);
            if (first != null) copy.Declare(firstSymbol, new MlirCell(first.Value, first.Initialized, first.Constant));
            if (more is Dictionary<int, MlirCell> dictionary)
                foreach (var (symbol, cell) in dictionary)
                    copy.Declare(symbol, new MlirCell(cell.Value, cell.Initialized, cell.Constant));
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
        => ((MlirFrame)environment).Declare(symbol, new MlirCell(value, initialized, constant));
    public static void MlirFrameDeclareSlot(object environment, int symbol, int slot, object value, bool initialized, bool constant)
        => ((MlirFrame)environment).DeclareSlot(symbol, slot, new MlirCell(value, initialized, constant));
    public static object MlirFrameReadSlot(object environment, int symbol, int slot) => ReadMlirCell(((MlirFrame)environment).FindSlot(symbol, slot));
    public static void MlirFrameWriteSlot(object environment, int symbol, int slot, object value, bool initialize)
        => WriteMlirCell(((MlirFrame)environment).FindSlot(symbol, slot), value, initialize);
    public static object MlirFrameRead(object environment, int symbol)
        => ReadMlirCell(((MlirFrame)environment).Find(symbol));
    static object ReadMlirCell(MlirCell cell)
    {
        CheckInitialized(cell.Initialized); return cell.Value;
    }
    public static void MlirFrameWrite(object environment, int symbol, object value, bool initialize)
        => WriteMlirCell(((MlirFrame)environment).Find(symbol), value, initialize);
    static void WriteMlirCell(MlirCell cell, object value, bool initialize)
    {
        if (!initialize) CheckInitialized(cell.Initialized);
        if (cell.Constant && cell.Initialized) throw new InvalidOperationException("Cannot assign to a constant binding");
        cell.Value = value; cell.Initialized = true;
    }
    public static object MlirFrameClone(object environment) => ((MlirFrame)environment).Clone();
}
