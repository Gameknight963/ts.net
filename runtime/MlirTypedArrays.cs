using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

public static partial class Js
{
    public static uint[] MlirNewUint32Array(int length) => new uint[length];
    public static uint[] MlirNewUint32ArrayNumber(double length) => new uint[OwnedTypedArrayLength(length, sizeof(uint))];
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

    static class NullArray<T>
    {
        // An actual empty array is truthy. Only this private instance is null.
        internal static readonly T[] Value = new T[0];
    }

    public static byte[] MlirNullUint8Array() => NullArray<byte>.Value;
    public static ushort[] MlirNullUint16Array() => NullArray<ushort>.Value;
    public static int[] MlirNullInt32Array() => NullArray<int>.Value;
    public static bool MlirUint8ArrayPresent(byte[] values) => OwnedArrayPresent(values);
    public static bool MlirUint16ArrayPresent(ushort[] values) => OwnedArrayPresent(values);
    public static bool MlirInt32ArrayPresent(int[] values) => OwnedArrayPresent(values);

    static bool OwnedArrayPresent<T>(T[] values) => values != null && !ReferenceEquals(values, NullArray<T>.Value);

    public static void MlirCheckByteJoinReceiver(byte[] values) => CheckOwnedArrayProperty(values, "join");

    public static double MlirCheckedUint8ArrayLength(byte[] values) => CheckedOwnedArrayLength(values);
    public static double MlirCheckedUint16ArrayLength(ushort[] values) => CheckedOwnedArrayLength(values);
    public static double MlirCheckedInt32ArrayLength(int[] values) => CheckedOwnedArrayLength(values);

    static double CheckedOwnedArrayLength<T>(T[] values)
    {
        CheckOwnedArrayProperty(values, "length");
        return values.Length;
    }

    internal static void CheckOwnedArrayProperty<T>(T[] values, string property)
    {
        if (OwnedArrayPresent(values)) return;
        string receiver = values == null ? "undefined" : "null";
        throw MakeThrown(new JsCaughtError("TypeError", $"Cannot read properties of {receiver} (reading '{property}')"));
    }

    public static string MlirJoinByteArray(byte[] values, string separator) => JoinByteSpan(values, separator);

    public static string MlirJoinByteView(ArraySegment<byte> values, string separator) => JoinByteSpan(values.AsSpan(), separator);

    static string JoinByteSpan(ReadOnlySpan<byte> values, string separator)
    {
        if (values.IsEmpty) return "";
        separator ??= "null";
        var result = new StringBuilder();
        Span<char> digits = stackalloc char[3];
        for (int i = 0; i < values.Length; i++)
        {
            if (i != 0) result.Append(separator);
            values[i].TryFormat(digits, out int written, provider: CultureInfo.InvariantCulture);
            result.Append(digits[..written]);
        }
        return result.ToString();
    }

    public static byte[] MlirRequireUint8ArrayIndex(byte[] values, double? index) => RequireOwnedArrayIndex(values, index);
    public static ushort[] MlirRequireUint16ArrayIndex(ushort[] values, double? index) => RequireOwnedArrayIndex(values, index);
    public static int[] MlirRequireInt32ArrayIndex(int[] values, double? index) => RequireOwnedArrayIndex(values, index);

    static T[] RequireOwnedArrayIndex<T>(T[] values, double? index)
    {
        if (!OwnedArrayPresent(values)) throw NullishIndexError(values != null, index);
        return values;
    }

    public static byte[] MlirCopyByteWindow(byte[] values, double? start, double? end)
    {
        var window = ByteRange(values, start, end);
        var copy = new byte[window.Length];
        window.CopyTo(copy);
        return copy;
    }

    public static void MlirSetByteWindow(byte[] target, byte[] source, double? start, double? end, double? offset)
        => SetByteRange(target, ByteRange(source, start, end), offset);

    public static ArraySegment<byte> MlirWholeByteView(byte[] values) => new(values);

    public static ArraySegment<byte> MlirSubarrayByteView(ArraySegment<byte> values, double? start, double? end) =>
        SubarrayView(values, start, end);

    public static ArraySegment<ushort> MlirWholeUint16View(ushort[] values) => new(values);

    public static ArraySegment<ushort> MlirSubarrayUint16View(ArraySegment<ushort> values, double? start, double? end) =>
        SubarrayView(values, start, end);

    static ArraySegment<T> SubarrayView<T>(ArraySegment<T> values, double? start, double? end)
    {
        var (first, length) = ByteWindowBounds(values.Count, start, end);
        return values.Slice(first, length);
    }

    public static double MlirByteViewLength(ArraySegment<byte> values) => values.Count;
    public static double MlirCheckedByteViewLength(ArraySegment<byte> values)
    {
        RequirePropertyReceiver(values.Array != null, "length");
        return values.Count;
    }

    public static ArraySegment<byte> MlirRequireByteViewIndex(ArraySegment<byte> values, double? index)
    {
        if (values.Array == null) throw NullishIndexError(false, index);
        return values;
    }

    public static double MlirUint16ViewLength(ArraySegment<ushort> values) => values.Count;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadByteView(ArraySegment<byte> values, double key)
    {
        int index = unchecked((int)key);
        return (uint)index < (uint)values.Count && index == key ? values.Array[values.Offset + index] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadByteViewBits(ArraySegment<byte> values, double key)
    {
        int index = unchecked((int)key);
        return index == key ? MlirReadByteViewBitsAt(values, index) : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadByteViewBitsAt(ArraySegment<byte> values, int index) =>
        (uint)index < (uint)values.Count ? values.Array[values.Offset + index] : 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteByteView(ArraySegment<byte> values, double key, double value)
    {
        int index = unchecked((int)key);
        if ((uint)index < (uint)values.Count && index == key)
            values.Array[values.Offset + index] = unchecked((byte)ToInt32(value));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadUint16View(ArraySegment<ushort> values, double key)
    {
        int index = unchecked((int)key);
        return (uint)index < (uint)values.Count && index == key ? values.Array[values.Offset + index] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteUint16View(ArraySegment<ushort> values, double key, double value)
    {
        int index = unchecked((int)key);
        if ((uint)index < (uint)values.Count && index == key)
            values.Array[values.Offset + index] = unchecked((ushort)ToInt32(value));
    }

    public static byte[] MlirCopyByteView(ArraySegment<byte> values, double? start, double? end)
    {
        var window = MlirSubarrayByteView(values, start, end).AsSpan();
        var copy = new byte[window.Length];
        window.CopyTo(copy);
        return copy;
    }

    public static void MlirSetByteView(ArraySegment<byte> target, ArraySegment<byte> source, double? start, double? end, double? offset)
        => SetByteRange(target.AsSpan(), MlirSubarrayByteView(source, start, end).AsSpan(), offset);

    static void SetByteRange(Span<byte> target, ReadOnlySpan<byte> source, double? offset)
    {
        double first = Math.Truncate(offset.GetValueOrDefault());
        if (double.IsNaN(first)) first = 0;
        if (first < 0 || first > target.Length - source.Length)
            throw MakeThrown(new JsCaughtError("RangeError", "offset is out of bounds"));
        source.CopyTo(target[(int)first..]);
    }

    public static byte[] MlirCloneByteArray(byte[] values) => (byte[])values.Clone();

    public static byte[] MlirUint16ArrayToBytes(ushort[] values) => Uint16ElementsToBytes(values);

    public static byte[] MlirUint16ViewToBytes(ArraySegment<ushort> values) => Uint16ElementsToBytes(values.AsSpan());

    static byte[] Uint16ElementsToBytes(ReadOnlySpan<ushort> values)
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
        var (first, length) = ByteWindowBounds(values.Length, start, end);
        return values.AsSpan(first, length);
    }

    static (int First, int Length) ByteWindowBounds(int length, double? start, double? end)
    {
        int first = BufferSliceIndex(start.GetValueOrDefault(), length);
        int last = end.HasValue ? BufferSliceIndex(end.Value, length) : length;
        return (first, Math.Max(last - first, 0));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadUint32Array(uint[] values, double key)
    {
        int index = unchecked((int)key);
        return (uint)index < (uint)values.Length && index == key ? values[index] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadUint32ArrayAt(uint[] values, int index) =>
        (uint)index < (uint)values.Length ? values[index] : null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadUint32Bits(uint[] values, double key)
    {
        int index = unchecked((int)key);
        return index == key ? MlirReadUint32BitsAt(values, index) : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadUint32BitsAt(uint[] values, int index) =>
        (uint)index < (uint)values.Length ? unchecked((int)values[index]) : 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteUint32Array(uint[] values, double key, double value)
    {
        int index = unchecked((int)key);
        if ((uint)index < (uint)values.Length && index == key)
            values[index] = unchecked((uint)ToInt32(value));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteUint32ArrayAt(uint[] values, int index, double value)
    {
        if ((uint)index < (uint)values.Length)
            values[index] = unchecked((uint)ToInt32(value));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteUint32Bits(uint[] values, double key, int value)
    {
        int index = unchecked((int)key);
        if ((uint)index < (uint)values.Length && index == key)
            values[index] = unchecked((uint)value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteUint32BitsAt(uint[] values, int index, int value)
    {
        if ((uint)index < (uint)values.Length)
            values[index] = unchecked((uint)value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadUint16Array(ushort[] values, double key)
    {
        int index = unchecked((int)key);
        return (uint)index < (uint)values.Length && index == key ? values[index] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadUint16ArrayAt(ushort[] values, int index) =>
        (uint)index < (uint)values.Length ? values[index] : null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadInt32Array(int[] values, double key)
    {
        int index = unchecked((int)key);
        return (uint)index < (uint)values.Length && index == key ? values[index] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadUint16Bits(ushort[] values, double key)
    {
        int index = unchecked((int)key);
        return index == key ? MlirReadUint16BitsAt(values, index) : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadUint16BitsAt(ushort[] values, int index) =>
        (uint)index < (uint)values.Length ? values[index] : 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadInt32Bits(int[] values, double key)
    {
        int index = unchecked((int)key);
        return index == key ? MlirReadInt32BitsAt(values, index) : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadInt32BitsAt(int[] values, int index) =>
        (uint)index < (uint)values.Length ? values[index] : 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteUint16BitsAt(ushort[] values, int index, int value)
    {
        if ((uint)index < (uint)values.Length) values[index] = unchecked((ushort)value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteInt32BitsAt(int[] values, int index, int value)
    {
        if ((uint)index < (uint)values.Length) values[index] = value;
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
    public static void MlirUpdateUint16Array(ushort[] values, double key, int delta)
    {
        int index = unchecked((int)key);
        if ((uint)index < (uint)values.Length && index == key)
            values[index] = unchecked((ushort)(values[index] + delta));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteInt32Array(int[] values, double key, double value)
    {
        int index = unchecked((int)key);
        if ((uint)index < (uint)values.Length && index == key)
            values[index] = ToInt32(value);
    }
}
