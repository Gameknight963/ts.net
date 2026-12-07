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
