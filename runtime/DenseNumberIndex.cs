using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

internal sealed class DenseNumberIndex
{
    // Consecutive safe integers identify unchanged insertion positions without
    // a hash table. A bitmap records deletion; reinsertion uses a dictionary.
    const double MaxInteger = 9007199254740991d;
    internal const int MinimumCapacity = 32;
    double firstKey;
    int firstSlot, span, count;
    uint[] removed;
    internal int CapacityHint {get; private set;}
    internal int Count => count;
    internal DenseNumberIndex(int capacity = 0) {CapacityHint = capacity;}
    internal static bool CanStart(double key) => key >= -MaxInteger && key <= MaxInteger && Math.Truncate(key) == key;
    internal void Reserve(int capacity) {CapacityHint = Math.Max(CapacityHint, capacity);}

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    bool FindOffset(double key, out int offset)
    {
        double distance = key - firstKey;
        if (distance >= 0 && distance < span) {
            int candidate = (int)distance;
            // Subtraction alone can round a tiny fraction onto an integer
            // offset (for example epsilon - -1). Check the actual key too.
            if (distance == candidate && key == firstKey + candidate &&
                (removed == null || (removed[candidate >> 5] & (1u << (candidate & 31))) == 0)) {
                offset = candidate; return true;
            }
        }
        offset = 0; return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetValue(double key, out int slot)
    {
        if (FindOffset(key, out int offset)) {slot = (int)((long)firstSlot + offset); return true;}
        slot = 0; return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryAppend(double key, int slot)
    {
        if (span == 0) return Start(key, slot);
        if (span == int.MaxValue || key != firstKey + span || key > MaxInteger || slot != (long)firstSlot + span) return false;
        if (removed != null && (span >> 5) >= removed.Length) GrowRemoved();
        span++; count++; return true;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    bool Start(double key, int slot)
    {
        if (!CanStart(key)) return false;
        firstKey = key == 0 ? 0d : key; firstSlot = slot; span = count = 1; removed = null; return true;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void GrowRemoved() => Array.Resize(ref removed, (int)Math.Min(((long)int.MaxValue + 31) >> 5,
        Math.Max((span >> 5) + 1, (long)removed.Length * 2)));
    internal bool Remove(double key, out int slot)
    {
        if (!FindOffset(key, out int offset)) {slot = 0; return false;}
        removed ??= new uint[((span - 1) >> 5) + 1];
        removed[offset >> 5] |= 1u << (offset & 31);
        count--; slot = (int)((long)firstSlot + offset); return true;
    }
    internal void Clear() {span = count = 0; removed = null;}
    internal Dictionary<double, int> ToDictionary()
    {
        // Keep physical positions: existing iterators still visit these slots.
        var result = new Dictionary<double, int>(Math.Max(CapacityHint, count < int.MaxValue ? count + 1 : count));
        for (int i = 0; i < span; i++)
            if (removed == null || (removed[i >> 5] & (1u << (i & 31))) == 0)
                result.Add(firstKey + i, (int)((long)firstSlot + i));
        return result;
    }
}

public sealed partial class JsKeyedCollection
{
    int NumberIndexCount => numberIndex?.Count ?? denseNumberIndex?.Count ?? 0;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    bool TryNumberPosition(double key, out int slot)
    {
        if (numberIndex != null) return numberIndex.TryGetValue(key, out slot);
        if (denseNumberIndex != null) return denseNumberIndex.TryGetValue(key, out slot);
        slot = 0; return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void AddNumberPosition(double key, int slot)
    {
        if (numberIndex != null) {numberIndex.Add(key, slot); return;}
        if (denseNumberIndex != null && denseNumberIndex.TryAppend(key, slot)) return;
        AddNumberPositionSlow(key, slot);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void AddNumberPositionSlow(double key, int slot)
    {
        if (denseNumberIndex != null) {
            var converted = denseNumberIndex.ToDictionary(); converted.Add(key, slot);
            numberIndex = converted; denseNumberIndex = null; return;
        }
        System.Diagnostics.Debug.Assert(numberIndex == null);
        // Unhinted small collections should not pay for a speculative range.
        var fresh = new Dictionary<double, int>(); fresh.Add(key, slot); numberIndex = fresh;
    }
    bool RemoveNumberPosition(double key, out int slot)
    {
        if (numberIndex != null) return numberIndex.Remove(key, out slot);
        if (denseNumberIndex != null) return denseNumberIndex.Remove(key, out slot);
        slot = 0; return false;
    }
    void ClearNumberPositions()
    {
        if (numberIndex != null) numberIndex.Clear();
        else if (denseNumberIndex != null) denseNumberIndex.Clear();
    }
}
