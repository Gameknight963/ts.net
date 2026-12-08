using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

public sealed class TypedNumberMap
{
    Dictionary<double, double?> numbers;
    DenseNumberIndex dense;
    List<double?> values;
    bool hasUndefinedKey;
    double? undefinedValue;
    readonly OrderedEntries ordered;

    TypedNumberMap(bool visit) { if (visit) ordered = new(); }

    public static TypedNumberMap Create() => new(false);
    public static TypedNumberMap CreateOrdered() => new(true);

    public static void Reserve(TypedNumberMap map, double first, double limit)
    {
        double count = Math.Ceiling(limit) - first;
        if (map.ordered != null || map.numbers != null || map.dense != null || count < DenseNumberIndex.MinimumCapacity ||
            count > (1 << 20) || !DenseNumberIndex.CanStart(first) || double.IsNaN(count)) return;
        map.values = new((int)count);
        map.dense = new((int)count);
    }

    public static double Size(TypedNumberMap map) =>
        map.ordered?.Count ?? ((map.dense?.Count ?? map.numbers?.Count ?? 0) + (map.hasUndefinedKey ? 1d : 0d));

    public static TypedNumberMap Set(TypedNumberMap map, double? key, double? value)
    {
        if (map.ordered != null) map.ordered.Set(key, value);
        else if (key.HasValue) map.Write(key.GetValueOrDefault(), value);
        else
        {
            map.hasUndefinedKey = true;
            map.undefinedValue = value;
        }
        return map;
    }

    public static TypedNumberMap SetRaw(TypedNumberMap map, double key, double value)
    {
        map.Write(key, value);
        return map;
    }

    void Write(double key, double? value)
    {
        if (ordered != null) { ordered.Set(key, value); return; }
        if (dense != null)
        {
            if (dense.TryGetValue(key, out int slot))
            {
                values[slot] = value;
                return;
            }
            if (dense.TryAppend(key, values.Count))
            {
                values.Add(value);
                return;
            }
            MoveToDictionary();
        }
        (numbers ??= new())[key] = value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void MoveToDictionary()
    {
        var positions = dense.ToDictionary();
        var replacement = new Dictionary<double, double?>(positions.Count + 1);
        foreach (var (key, slot) in positions) replacement.Add(key, values[slot]);
        numbers = replacement;
        dense = null;
        values = null;
    }

    public static double? Get(TypedNumberMap map, double? key) =>
        key.HasValue ? GetRaw(map, key.GetValueOrDefault()) : map.ordered == null ? map.undefinedValue : map.ordered.Get(null);

    public static double? GetRaw(TypedNumberMap map, double key) =>
        map.ordered != null ? map.ordered.Get(key) :
        map.dense != null ? (map.dense.TryGetValue(key, out int slot) ? map.values[slot] : null) :
        map.numbers != null && map.numbers.TryGetValue(key, out var value) ? value : null;

    public static bool Has(TypedNumberMap map, double? key) =>
        key.HasValue ? HasRaw(map, key.GetValueOrDefault()) : map.ordered?.Has(null) ?? map.hasUndefinedKey;

    public static bool HasRaw(TypedNumberMap map, double key) =>
        map.ordered != null ? map.ordered.Has(key) :
        map.dense != null ? map.dense.TryGetValue(key, out _) : map.numbers?.ContainsKey(key) == true;

    public static bool Delete(TypedNumberMap map, double? key)
    {
        if (key.HasValue) return DeleteRaw(map, key.GetValueOrDefault());
        if (map.ordered != null) return map.ordered.Delete(null);
        bool existed = map.hasUndefinedKey;
        map.hasUndefinedKey = false;
        map.undefinedValue = null;
        return existed;
    }

    public static bool DeleteRaw(TypedNumberMap map, double key)
    {
        if (map.ordered != null) return map.ordered.Delete(key);
        if (map.dense == null) return map.numbers?.Remove(key) == true;
        if (!map.dense.Remove(key, out _)) return false;
        if (map.dense.Count == 0)
        {
            map.dense.Clear();
            map.values.Clear();
        }
        return true;
    }

    public static void Clear(TypedNumberMap map)
    {
        if (map.ordered != null) { map.ordered.Clear(); return; }
        map.dense?.Clear();
        map.values?.Clear();
        map.numbers?.Clear();
        map.hasUndefinedKey = false;
        map.undefinedValue = null;
    }

    public static int SlotCount(TypedNumberMap map) => map.ordered.SlotCount;
    public static bool IsLive(TypedNumberMap map, int slot) => map.ordered.IsLive(slot);
    public static double? KeyAt(TypedNumberMap map, int slot) => map.ordered.KeyAt(slot);
    public static double? ValueAt(TypedNumberMap map, int slot) => map.ordered.ValueAt(slot);
    public static double[] DenseValues(TypedNumberMap map) => map.ordered.DenseValues;
    public static double FirstKey(TypedNumberMap map) => map.ordered.FirstKey;

    sealed class OrderedEntries
    {
        internal readonly record struct Entry(double? Key, double? Value, bool Live);

        List<Entry> entries;
        Dictionary<double, int> slots;
        DenseNumberIndex dense = new();
        internal double[] DenseValues { get; private set; } = [];
        internal double FirstKey { get; private set; }
        int undefinedSlot = -1;

        internal int Count => dense?.Count ?? slots.Count + (undefinedSlot >= 0 ? 1 : 0);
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
            if (dense != null)
            {
                if (key is double numberKey && value is double numberValue)
                {
                    if (slot >= 0)
                    {
                        DenseValues[slot] = numberValue;
                        return;
                    }
                    int count = dense.Count;
                    if (count == DenseValues.Length)
                    {
                        if (count == Array.MaxLength) throw new OutOfMemoryException();
                        var buffer = DenseValues;
                        Array.Resize(ref buffer, (int)Math.Min(Array.MaxLength, Math.Max(4L, count * 2L)));
                        DenseValues = buffer;
                    }
                    if (dense.TryAppend(numberKey, count))
                    {
                        if (count == 0) FirstKey = numberKey;
                        DenseValues[count] = numberValue;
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
                orderedEntries.Add(new(key, DenseValues[i], true));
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
}
