using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    sealed class PackedNumberCopy
    {
        internal readonly WeakReference<object[]> Buffer = new(null);
    }
    static class PackedNumberCopies
    {
        internal static readonly ConditionalWeakTable<NumberArray, PackedNumberCopy> Cache = new();
    }
    static class ReversedPackedNumberCopies
    {
        internal static readonly ConditionalWeakTable<NumberArray, PackedNumberCopy> Cache = new();
    }
    static object[] CopyReversedPackedNumbers(NumberArray source, double[] values, int count)
    {
        if (count == 0) return Array.Empty<object>();
        ReadOnlySpan<double> input = values.AsSpan(0, count);
        // Keep reversed outputs separate from ordinary copies. Both caches are
        // weak, and every reused box is checked against the current source.
        var cache = count >= 256 ? ReversedPackedNumberCopies.Cache.GetValue(source, static _ => new()) : null;
        object[] previous = null;
        if (cache != null) cache.Buffer.TryGetTarget(out previous);
        var result = new object[count];
        if (previous != null && previous.Length >= count)
        {
            ReadOnlySpan<object> prior = previous;
            prior = prior.Slice(previous.Length - count, count);
            for (int i = 0; i < result.Length; i++)
            {
                double value = input[input.Length - 1 - i];
                object boxed = prior[i];
                result[i] = boxed is double number && BitConverter.DoubleToInt64Bits(number) == BitConverter.DoubleToInt64Bits(value)
                    ? boxed : value;
            }
        }
        else
            for (int i = 0; i < result.Length; i++) result[i] = input[input.Length - 1 - i];
        cache?.Buffer.SetTarget(result);
        return result;
    }
    static object[] CopyPackedNumbers(NumberArray source, double[] values, int count)
    {
        // Neither the input nor previous output stays alive because of this cache.
        // Previous outputs are mutable: validate each immutable number box and
        // write only to the new buffer, including after raw numeric source writes.
        var cache = count >= 256 ? PackedNumberCopies.Cache.GetValue(source, static _ => new()) : null;
        object[] previous = null;
        if (cache != null) cache.Buffer.TryGetTarget(out previous);
        var result = new object[count];
        if (previous != null && previous.Length >= count)
            for (int i = 0; i < count; i++)
            {
                double value = values[i];
                object boxed = previous[i];
                result[i] = boxed is double number && BitConverter.DoubleToInt64Bits(number) == BitConverter.DoubleToInt64Bits(value)
                    ? boxed : value;
            }
        else
            for (int i = 0; i < count; i++) result[i] = values[i];
        cache?.Buffer.SetTarget(result);
        return result;
    }
}
