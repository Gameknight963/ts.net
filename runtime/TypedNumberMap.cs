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

    TypedNumberMap() { }

    public static TypedNumberMap Create() => new();

    public static void Reserve(TypedNumberMap map, double first, double limit)
    {
        double count = Math.Ceiling(limit) - first;
        if (map.numbers != null || map.dense != null || count < DenseNumberIndex.MinimumCapacity ||
            count > (1 << 20) || !DenseNumberIndex.CanStart(first) || double.IsNaN(count)) return;
        map.values = new((int)count);
        map.dense = new((int)count);
    }

    public static double Size(TypedNumberMap map) =>
        (map.dense?.Count ?? map.numbers?.Count ?? 0) + (map.hasUndefinedKey ? 1d : 0d);

    public static TypedNumberMap Set(TypedNumberMap map, double? key, double? value)
    {
        if (key.HasValue) map.Write(key.GetValueOrDefault(), value);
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
        key.HasValue ? GetRaw(map, key.GetValueOrDefault()) : map.undefinedValue;

    public static double? GetRaw(TypedNumberMap map, double key) =>
        map.dense != null ? (map.dense.TryGetValue(key, out int slot) ? map.values[slot] : null) :
        map.numbers != null && map.numbers.TryGetValue(key, out var value) ? value : null;

    public static bool Has(TypedNumberMap map, double? key) =>
        key.HasValue ? HasRaw(map, key.GetValueOrDefault()) : map.hasUndefinedKey;

    public static bool HasRaw(TypedNumberMap map, double key) =>
        map.dense != null ? map.dense.TryGetValue(key, out _) : map.numbers?.ContainsKey(key) == true;

    public static bool Delete(TypedNumberMap map, double? key)
    {
        if (key.HasValue) return DeleteRaw(map, key.GetValueOrDefault());
        bool existed = map.hasUndefinedKey;
        map.hasUndefinedKey = false;
        map.undefinedValue = null;
        return existed;
    }

    public static bool DeleteRaw(TypedNumberMap map, double key)
    {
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
        map.dense?.Clear();
        map.values?.Clear();
        map.numbers?.Clear();
        map.hasUndefinedKey = false;
        map.undefinedValue = null;
    }
}
