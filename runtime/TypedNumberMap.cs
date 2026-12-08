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
    readonly OrderedNumberEntries ordered;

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
}
