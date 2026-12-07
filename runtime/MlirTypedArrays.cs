using System.Runtime.CompilerServices;

public static partial class Js
{
    public static uint[] MlirNewUint32Array(int length) => new uint[length];
    public static double MlirUint32ArrayLength(uint[] values) => values.Length;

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
}
