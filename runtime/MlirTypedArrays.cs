using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    public static uint[] MlirNewUint32Array(int length) => new uint[length];
    public static double MlirUint32ArrayLength(uint[] values) => values.Length;
    public static double MlirUint8ArrayLength(byte[] values) => values.Length;
    public static double MlirUint16ArrayLength(ushort[] values) => values.Length;
    public static double MlirInt32ArrayLength(int[] values) => values.Length;

    static int OwnedTypedArrayLength(double length, int elementSize)
    {
        if (double.IsNaN(length)) return 0;
        length = Math.Truncate(length);
        if (length < 0 || length > Array.MaxLength / elementSize)
            throw MakeThrown(new JsCaughtError("RangeError", "Invalid typed array length"));
        return (int)length;
    }

    public static byte[] MlirNewUint8Array(double length) => new byte[OwnedTypedArrayLength(length, sizeof(byte))];
    public static ushort[] MlirNewUint16Array(double length) => new ushort[OwnedTypedArrayLength(length, sizeof(ushort))];
    public static int[] MlirNewInt32Array(double length) => new int[OwnedTypedArrayLength(length, sizeof(int))];

    public static byte[] MlirMissingUint8Array() => null;
    public static ushort[] MlirMissingUint16Array() => null;
    public static int[] MlirMissingInt32Array() => null;
    public static bool MlirUint8ArrayPresent(byte[] values) => values is not null;
    public static bool MlirUint16ArrayPresent(ushort[] values) => values is not null;
    public static bool MlirInt32ArrayPresent(int[] values) => values is not null;

    public static byte[] MlirCopyByteWindow(byte[] values, double? start, double? end)
    {
        var window = ByteRange(values, start, end);
        var copy = new byte[window.Length];
        window.CopyTo(copy);
        return copy;
    }

    public static void MlirSetByteWindow(byte[] target, byte[] source, double? start, double? end, double? offset)
    {
        var window = ByteRange(source, start, end);
        double first = Math.Truncate(offset.GetValueOrDefault());
        if (double.IsNaN(first)) first = 0;
        if (first < 0 || first > target.Length - window.Length)
            throw MakeThrown(new JsCaughtError("RangeError", "offset is out of bounds"));
        window.CopyTo(target.AsSpan((int)first));
    }

    public static byte[] MlirCloneByteArray(byte[] values) => (byte[])values.Clone();

    public static byte[] MlirUint16ArrayToBytes(ushort[] values)
    {
        var bytes = new byte[values.Length];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = unchecked((byte)values[i]);
        return bytes;
    }

    public static byte[] MlirInt32ArrayToBytes(int[] values)
    {
        var bytes = new byte[values.Length];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = unchecked((byte)values[i]);
        return bytes;
    }

    static Span<byte> ByteRange(byte[] values, double? start, double? end)
    {
        int first = BufferSliceIndex(start.GetValueOrDefault(), values.Length);
        int last = end.HasValue ? BufferSliceIndex(end.Value, values.Length) : values.Length;
        return values.AsSpan(first, Math.Max(last - first, 0));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadUint32Array(uint[] values, double key)
    {
        int index = unchecked((int)key);
        return (uint)index < (uint)values.Length && index == key ? values[index] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteUint32Array(uint[] values, double key, double value)
    {
        int index = unchecked((int)key);
        if ((uint)index < (uint)values.Length && index == key)
            values[index] = unchecked((uint)ToInt32(value));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadUint16Array(ushort[] values, double key)
    {
        int index = unchecked((int)key);
        return (uint)index < (uint)values.Length && index == key ? values[index] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadInt32Array(int[] values, double key)
    {
        int index = unchecked((int)key);
        return (uint)index < (uint)values.Length && index == key ? values[index] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteUint8Array(byte[] values, double key, double value)
    {
        int index = BytePosition(values, key);
        if (index >= 0) values[index] = unchecked((byte)ToInt32(value));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteUint16Array(ushort[] values, double key, double value)
    {
        int index = unchecked((int)key);
        if ((uint)index < (uint)values.Length && index == key)
            values[index] = unchecked((ushort)ToInt32(value));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteInt32Array(int[] values, double key, double value)
    {
        int index = unchecked((int)key);
        if ((uint)index < (uint)values.Length && index == key)
            values[index] = ToInt32(value);
    }
}
