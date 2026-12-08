using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

internal readonly struct MissingReference<T> : IArrayMissing<T> where T : class
{
    public static T Missing => null;
}

internal struct ReferenceArrayStorage<T> where T : class
{
    internal ArrayStorage<T, MissingReference<T>> Elements;
    Dictionary<double, T> numericProperties;
    T undefinedProperty;

    internal ReferenceArrayStorage(uint length) =>
        Elements = new((int)Math.Min(length, int.MaxValue)) { Length = length };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal T Read(double? key)
    {
        if (key is not double number) return undefinedProperty;
        return JsArray.Index(number, out uint index) ? Elements.Get(index) :
            numericProperties?.GetValueOrDefault(number);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal T ReadAt(int key)
    {
        // Unused dense slots start null, and shortening clears the old slot.
        var dense = Elements.Dense;
        if ((uint)key < (uint)dense.Length) return dense[key];
        return key >= 0 ? Elements.Get((uint)key) : numericProperties?.GetValueOrDefault(key);
    }

    internal void Write(double? key, T value)
    {
        if (key is not double number) undefinedProperty = value;
        else if (JsArray.Index(number, out uint index)) Elements.Set(index, value);
        else (numericProperties ??= [])[number] = value;
    }
}
