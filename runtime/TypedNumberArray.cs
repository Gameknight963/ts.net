using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

public sealed class TypedNumberArray
{
    // Materialize modest fills while keeping very large ones sparse.
    const uint MaxDenseFill = 65_536;
    NumberArrayStorage elements;
    Dictionary<double, double?> numericProperties;
    double? undefinedProperty;
    uint filledLength;
    double? filledValue;

    TypedNumberArray(uint length)
    {
        elements = new NumberArrayStorage((int)Math.Min(length, int.MaxValue)) { Length = length };
    }

    TypedNumberArray(double[] values) => elements = new NumberArrayStorage(values);

    public static TypedNumberArray Create(double? length) =>
        new(length is double size ? JsArray.CheckedLength(size) : 1);

    public static TypedNumberArray Missing() => null;

    public static bool IsMissing(TypedNumberArray array) => array == null;

    public static TypedNumberArray FromBytes(byte[] values)
    {
        if (!Js.MlirUint8ArrayPresent(values))
            throw Js.MakeThrown(new JsCaughtError("TypeError", values == null
                ? "undefined is not iterable (cannot read property Symbol(Symbol.iterator))"
                : "object null is not iterable (cannot read property Symbol(Symbol.iterator))"));
        return FromByteSpan(values);
    }

    public static TypedNumberArray FromByteView(ArraySegment<byte> values) => FromByteSpan(values.AsSpan());

    static TypedNumberArray FromByteSpan(ReadOnlySpan<byte> values)
    {
        var copy = new double[values.Length];
        for (int i = 0; i < copy.Length; i++) copy[i] = values[i];
        return new(copy);
    }

    public static double Length(TypedNumberArray array) => array.elements.Length;

    readonly struct IndexMatch(double? needle, bool implicitFillMatches) : IArrayMatch<double>
    {
        public bool Matches(double candidate)
        {
            if (candidate == needle) return true;
            long bits = BitConverter.DoubleToInt64Bits(candidate);
            return bits == NumberArrayMissing.MissingBits
                ? implicitFillMatches
                : !needle.HasValue && bits == NumberArrayMissing.MissingBits + 1;
        }
    }

    public static double IndexOf(TypedNumberArray array, double? value, double? fromIndex)
    {
        if (value is double number && double.IsNaN(number)) return -1;
        uint length = array.elements.Length;
        uint start = JsArray.SliceBound(fromIndex.GetValueOrDefault(), length);
        uint filled = Math.Min(length, array.filledLength);
        if (start < filled)
        {
            var prefix = new IndexMatch(value, array.filledValue == value);
            double found = array.elements.Find(start, filled, ref prefix);
            if (found >= 0) return found;
            start = filled;
        }
        var suffix = new IndexMatch(value, implicitFillMatches: false);
        return array.elements.Find(start, length, ref suffix);
    }

    public static string Join(TypedNumberArray array, string separator)
    {
        uint length = array.elements.Length;
        if (length == 0) return "";
        long separators = (long)(length - 1) * separator.Length;
        if (separators > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(separator), "String is too long");
        double[] dense = array.elements.Dense;
        if (array.filledLength == 0 && length <= dense.Length &&
            TryJoinDenseIntegers(dense, (int)length, separator, separators) is {} result)
            return result;

        var builder = new StringBuilder();
        for (uint index = 0; index < length; index++)
        {
            if (index != 0) builder.Append(separator);
            if (Read(array, index) is double number) builder.Append(Js.MlirNumberText(number));
        }
        return builder.ToString();
    }

    static string TryJoinDenseIntegers(double[] dense, int length, string separator, long total)
    {
        var cached = SmallIntegerText.Values;
        foreach (double value in dense.AsSpan(0, length))
        {
            int integer = unchecked((int)value);
            if (value == integer)
            {
                if ((uint)integer < (uint)cached.Length)
                {
                    total += cached[integer].Length;
                    continue;
                }
                total++;
                uint magnitude = (uint)(integer < 0 ? -(long)integer : integer);
                if (integer < 0) total++;
                while (magnitude >= 10)
                {
                    magnitude /= 10;
                    total++;
                }
            }
            else if (NumberArrayMissing.Decode(value).HasValue) return null;
        }
        if (total > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(separator), "String is too long");
        return string.Create((int)total, (dense, length, separator, cached), static (output, state) =>
        {
            int offset = 0;
            var delimiter = state.separator.AsSpan();
            for (int index = 0; index < state.length; index++)
            {
                if (index != 0)
                {
                    if (delimiter.Length == 1) output[offset++] = delimiter[0];
                    else
                    {
                        delimiter.CopyTo(output[offset..]);
                        offset += delimiter.Length;
                    }
                }
                double value = state.dense[index];
                int integer = unchecked((int)value);
                if (value != integer) continue;
                if ((uint)integer < (uint)state.cached.Length)
                {
                    var text = state.cached[integer];
                    text.AsSpan().CopyTo(output[offset..]);
                    offset += text.Length;
                    continue;
                }
                integer.TryFormat(output[offset..], out int written, provider: CultureInfo.InvariantCulture);
                offset += written;
            }
        });
    }

    static class SmallIntegerText
    {
        internal static readonly string[] Values = Create();

        static string[] Create()
        {
            var values = new string[256];
            for (int i = 0; i < values.Length; i++) values[i] = i.ToString(CultureInfo.InvariantCulture);
            return values;
        }
    }

    // Only closed arrays with one defined result for each pushed closure use these calls.
    public static double CallStoredClosure(TypedNumberArray array, double? index) =>
        Read(array, index) ?? throw Js.MakeThrown(new JsCaughtError("TypeError", "Array element is not callable"));

    public static double? SumStoredClosures(TypedNumberArray array, double? initial)
    {
        uint length = array.elements.Length;
        if (length == 0) return initial;
        double sum = Js.NumberValue(initial);
        var buffer = array.elements.Dense;
        int denseCount = (int)Math.Min((uint)buffer.Length, length);
        foreach (double result in buffer.AsSpan(0, denseCount)) sum += result;
        for (uint i = (uint)denseCount; i < length; i++) sum += array.elements.Get(i);
        return sum;
    }

    public static double Push(TypedNumberArray array, double? value)
    {
        uint index = array.elements.Length;
        if (index < uint.MaxValue)
        {
            array.elements.Set(index, NumberArrayMissing.Encode(value));
            return array.elements.Length;
        }

        // The property at 2^32-1 is written before the final length assignment fails.
        Write(array, index, value);
        return CheckPushLength((double)index + 1);
    }

    public static double CheckPushLength(double length) => length <= uint.MaxValue
        ? length : throw new InvalidOperationException("Invalid array length");

    public static double? Pop(TypedNumberArray array)
    {
        if (array.elements.Length == 0) return null;
        uint index = array.elements.Length - 1;
        var result = Read(array, index);
        array.elements.Remove(index);
        array.elements.Length = index;
        array.filledLength = Math.Min(array.filledLength, index);
        return result;
    }

    public static TypedNumberArray CopyWithin(TypedNumberArray array, double? targetValue, double? startValue, double? endValue)
    {
        long length = array.elements.Length;
        long target = Js.CopyWithinPosition(targetValue.GetValueOrDefault(), length);
        long start = Js.CopyWithinPosition(startValue.GetValueOrDefault(), length);
        long end = endValue is double limit ? Js.CopyWithinPosition(limit, length) : length;
        long count = Math.Min(end - start, length - target);
        if (count <= 0 || target == start) return array;

        var buffer = array.elements.Dense;
        bool sameFill = (start >= array.filledLength && target >= array.filledLength) ||
            (start + count <= array.filledLength && target + count <= array.filledLength);
        if (sameFill && JsArray.CopyWithinFits(start, target, count, buffer.Length))
        {
            Array.Copy(buffer, (int)start, buffer, (int)target, (int)count);
            return array;
        }

        long step = 1;
        if (start < target && target < start + count)
        {
            start += count - 1;
            target += count - 1;
            step = -1;
        }
        double encodedFill = NumberArrayMissing.Encode(array.filledValue);
        for (; count > 0; count--, start += step, target += step)
        {
            double value = array.elements.Get((uint)start);
            long bits = BitConverter.DoubleToInt64Bits(value);
            if (bits == NumberArrayMissing.MissingBits && start < array.filledLength)
                array.elements.Set((uint)target, encodedFill);
            else if (bits != NumberArrayMissing.MissingBits && bits != NumberArrayMissing.ClearedFillBits)
                array.elements.Set((uint)target, value);
            else if (target < array.filledLength)
                array.elements.Set((uint)target, BitConverter.Int64BitsToDouble(NumberArrayMissing.ClearedFillBits));
            else
                array.elements.Remove((uint)target);
        }
        return array;
    }

    public static double[] TryGetDenseWriteBuffer(TypedNumberArray array, int count)
    {
        if (array == null || count <= 0 || (uint)count > array.elements.Length) return null;
        double[] buffer = array.elements.Dense;
        return count <= buffer.Length ? buffer : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Read(TypedNumberArray array, double? key)
    {
        if (key is not double number) return array.undefinedProperty;
        if (!JsArray.Index(number, out uint index)) return array.numericProperties?.GetValueOrDefault(number);
        double value = array.elements.Get(index);
        if (BitConverter.DoubleToInt64Bits(value) == NumberArrayMissing.MissingBits && index < array.filledLength)
            return array.filledValue;
        return NumberArrayMissing.Decode(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ReadBits(TypedNumberArray array, double? key) =>
        Js.ToInt32(Read(array, key).GetValueOrDefault());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ReadBitsAt(TypedNumberArray array, int key)
    {
        if (key < 0)
            return Js.ToInt32(array.numericProperties != null &&
                array.numericProperties.TryGetValue(key, out double? property) ? property.GetValueOrDefault() : 0);
        uint index = (uint)key;
        double value = array.elements.Get(index);
        long bits = BitConverter.DoubleToInt64Bits(value);
        if (bits == NumberArrayMissing.MissingBits && index < array.filledLength)
            return Js.ToInt32(array.filledValue.GetValueOrDefault());
        return unchecked((ulong)(bits - NumberArrayMissing.MissingBits)) <= 2 ? 0 : Js.ToInt32(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Write(TypedNumberArray array, double? key, double? value)
    {
        if (key is not double number)
        {
            array.undefinedProperty = value;
            return;
        }
        if (!JsArray.Index(number, out uint index))
        {
            (array.numericProperties ??= [])[number] = value;
            return;
        }
        array.elements.Set(index, NumberArrayMissing.Encode(value));
    }

    public static TypedNumberArray Fill(TypedNumberArray array, double? value)
    {
        uint length = array.elements.Length;
        if (array.elements.SparseCount != 0) array.elements = new NumberArrayStorage(0) { Length = length };
        if (length <= MaxDenseFill) array.elements.Reserve((int)length);
        Array.Fill(array.elements.Dense, NumberArrayMissing.Encode(value), 0,
            (int)Math.Min((uint)array.elements.Dense.Length, length));
        array.filledLength = length;
        array.filledValue = value;
        return array;
    }
}
