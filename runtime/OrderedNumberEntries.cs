using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

internal sealed class OrderedNumberEntries(bool keysOnly = false)
{
    internal readonly record struct Entry(double? Key, double? Value, bool Live);

    List<Entry> entries;
    Dictionary<double, int> slots;
    DenseNumberIndex dense = new();
    internal double[] DenseValues { get; private set; } = [];
    internal double FirstKey { get; private set; }
    int undefinedSlot = -1;

    internal int Count => dense?.Count ?? slots.Count + (undefinedSlot >= 0 ? 1 : 0);
    internal bool IsDense => dense != null;
    internal int SlotCount => dense?.Count ?? entries.Count;
    internal bool IsLive(int slot) => dense != null || entries[slot].Live;
    internal double? KeyAt(int slot) => dense != null ? FirstKey + slot : entries[slot].Key;
    internal double? ValueAt(int slot) => dense != null ? DenseValues[slot] : entries[slot].Value;

    int Find(double? key)
    {
        if (key is not double number) return undefinedSlot;
        return dense != null ? (dense.TryGetValue(number, out int slot) ? slot : -1)
            : slots.GetValueOrDefault(number, -1);
    }
    internal bool Has(double? key) => Find(key) >= 0;
    internal double? Get(double? key)
    {
        int slot = Find(key);
        return slot >= 0 ? ValueAt(slot) : null;
    }

    internal void Set(double? key, double? value)
    {
        if (key == 0) key = 0d;
        int slot = Find(key);
        if (keysOnly && slot >= 0) return;
        if (dense != null)
        {
            if (key is double numberKey && (keysOnly || value.HasValue))
            {
                if (slot >= 0)
                {
                    DenseValues[slot] = value.GetValueOrDefault();
                    return;
                }
                int count = dense.Count;
                if (!keysOnly && count == DenseValues.Length)
                {
                    if (count == Array.MaxLength) throw new OutOfMemoryException();
                    var buffer = DenseValues;
                    Array.Resize(ref buffer, (int)Math.Min(Array.MaxLength, Math.Max(4L, count * 2L)));
                    DenseValues = buffer;
                }
                if (dense.TryAppend(numberKey, count))
                {
                    if (count == 0) FirstKey = numberKey;
                    if (!keysOnly) DenseValues[count] = value.GetValueOrDefault();
                    return;
                }
            }
            MakeSparse();
        }
        var entry = new Entry(key, value, true);
        if (slot >= 0)
        {
            entries[slot] = entry;
            return;
        }
        entries.EnsureCapacity(checked(entries.Count + 1));
        if (key is double number) slots.Add(number, entries.Count);
        else undefinedSlot = entries.Count;
        entries.Add(entry);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void MakeSparse()
    {
        int count = dense.Count;
        var orderedEntries = new List<Entry>(count);
        var positions = new Dictionary<double, int>(count);
        for (int i = 0; i < count; i++)
        {
            double key = FirstKey + i;
            orderedEntries.Add(new(key, keysOnly ? null : DenseValues[i], true));
            positions.Add(key, i);
        }
        entries = orderedEntries;
        slots = positions;
        dense = null;
        DenseValues = null;
    }

    internal bool Delete(double? key)
    {
        int slot = Find(key);
        if (slot < 0) return false;
        if (dense != null) MakeSparse();
        if (key is double number) slots.Remove(number);
        else undefinedSlot = -1;
        entries[slot] = default;
        if (Count == 0) entries.Clear();
        else if (entries.Count >= 64 && Count <= entries.Count / 2) Compact();
        return true;
    }

    // No typed visitor can mutate this map, so there is no live cursor
    // to update when deleted entries are removed.
    void Compact()
    {
        int next = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (!entry.Live) continue;
            entries[next] = entry;
            if (entry.Key is double key) slots[key] = next;
            else undefinedSlot = next;
            next++;
        }
        entries.RemoveRange(next, entries.Count - next);
    }

    internal void Clear()
    {
        dense?.Clear();
        entries?.Clear();
        slots?.Clear();
        undefinedSlot = -1;
    }
}
