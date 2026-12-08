using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

public sealed class TypedStringArray
{
    readonly struct MissingString : IArrayMissing<string>
    {
        public static string Missing => null;
    }

    ArrayStorage<string, MissingString> elements;
    Dictionary<double, string> numericProperties;
    string undefinedProperty;

    TypedStringArray(uint length)
    {
        elements = new((int)Math.Min(length, int.MaxValue)) { Length = length };
    }

    public static TypedStringArray Create(double? length) =>
        new(length is double size ? JsArray.CheckedLength(size) : 1);

    public static double Length(TypedStringArray array) => array.elements.Length;

    public static string Join(TypedStringArray array, string separator)
    {
        uint length = array.elements.Length;
        if (length <= array.elements.Dense.Length)
            return string.Join(separator, array.elements.Dense, 0, (int)length);
        if ((long)(length - 1) * separator.Length > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(separator), "String is too long");

        var result = new StringBuilder();
        for (uint index = 0; index < length; index++)
        {
            if (index != 0) result.Append(separator);
            result.Append(array.elements.Get(index));
        }
        return result.ToString();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string Read(TypedStringArray array, double? key)
    {
        if (key is not double number) return array.undefinedProperty;
        return JsArray.Index(number, out uint index) ? array.elements.Get(index) :
            array.numericProperties?.GetValueOrDefault(number);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string ReadAt(TypedStringArray array, int key)
    {
        // The unused dense slots start null and Pop clears a slot when it
        // shortens the array. Reading one still returns undefined.
        var dense = array.elements.Dense;
        if ((uint)key < (uint)dense.Length) return dense[key];
        return key >= 0 ? array.elements.Get((uint)key) : array.numericProperties?.GetValueOrDefault(key);
    }

    public static void Write(TypedStringArray array, double? key, string value)
    {
        if (key is not double number) array.undefinedProperty = value;
        else if (JsArray.Index(number, out uint index)) array.elements.Set(index, value);
        else (array.numericProperties ??= [])[number] = value;
    }

    public static double Push(TypedStringArray array, string value)
    {
        uint index = array.elements.Length;
        if (index != uint.MaxValue)
        {
            array.elements.Set(index, value);
            return array.elements.Length;
        }
        Write(array, index, value);
        throw new InvalidOperationException("Invalid array length");
    }

    public static string Pop(TypedStringArray array)
    {
        if (array.elements.Length == 0) return null;
        uint index = array.elements.Length - 1;
        string value = array.elements.Get(index);
        array.elements.Remove(index);
        array.elements.Length = index;
        return value;
    }
}
