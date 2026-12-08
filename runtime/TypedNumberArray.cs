using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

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

    public static TypedNumberArray Create(double? length)
    {
        if (length is not double size) return new TypedNumberArray(1);
        if (!double.IsFinite(size) || size < 0 || size > uint.MaxValue || Math.Truncate(size) != size)
            throw new InvalidOperationException("Invalid array length");
        return new TypedNumberArray((uint)size);
    }

    public static double Length(TypedNumberArray array) => array.elements.Length;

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

    static bool TryIndex(double key, out uint index)
    {
        index = unchecked((uint)key);
        return index != uint.MaxValue && index == key;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Read(TypedNumberArray array, double? key)
    {
        if (key is not double number) return array.undefinedProperty;
        if (!TryIndex(number, out uint index)) return array.numericProperties?.GetValueOrDefault(number);
        double value = array.elements.Get(index);
        if (BitConverter.DoubleToInt64Bits(value) == NumberArrayMissing.MissingBits && index < array.filledLength)
            return array.filledValue;
        return NumberArrayMissing.Decode(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Write(TypedNumberArray array, double? key, double? value)
    {
        if (key is not double number)
        {
            array.undefinedProperty = value;
            return;
        }
        if (!TryIndex(number, out uint index))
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
