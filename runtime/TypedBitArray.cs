using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

internal readonly struct ZeroBitArraySlot : IArrayMissing<int>
{
    public static int Missing => 0;
}

// A closed number[] whose elements are observed only through 32-bit bitwise operations.
public sealed class TypedBitArray
{
    ArrayStorage<int, ZeroBitArraySlot> elements = new(0);
    Dictionary<double, int> numericProperties;
    int undefinedProperty;

    public static TypedBitArray Create() => new();
    public static double Length(TypedBitArray array) => array.elements.Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ReadBitsAt(TypedBitArray array, int key) => key >= 0
        ? array.elements.Get((uint)key)
        : array.numericProperties != null && array.numericProperties.TryGetValue(key, out int value) ? value : 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WriteBitsAt(TypedBitArray array, int key, int value)
    {
        if (key >= 0) array.elements.Set((uint)key, value);
        else (array.numericProperties ??= [])[key] = value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ReadBits(TypedBitArray array, double? key)
    {
        if (key is not double number) return array.undefinedProperty;
        return JsArray.Index(number, out uint index) ? array.elements.Get(index) :
            array.numericProperties != null && array.numericProperties.TryGetValue(number, out int value) ? value : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WriteBits(TypedBitArray array, double? key, int value)
    {
        if (key is not double number) array.undefinedProperty = value;
        else if (JsArray.Index(number, out uint index)) array.elements.Set(index, value);
        else (array.numericProperties ??= [])[number] = value;
    }
}
