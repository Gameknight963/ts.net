global using ObjectArrayStorage = ArrayStorage<object, ObjectArrayMissing>;
global using NumberArrayStorage = ArrayStorage<double, NumberArrayMissing>;
using System.Runtime.CompilerServices;

interface IArrayMissing<T>
{
    static abstract T Missing { get; }
}
readonly struct ObjectArrayMissing : IArrayMissing<object>
{
    public static object Missing => JsArray.HoleValue();
}
readonly struct NumberArrayMissing : IArrayMissing<double>
{
    // Keep holes and explicit undefined distinct from user-supplied NaN.
    internal const long MissingBits = 0x7ff8000000000001;
    internal const long ClearedFillBits = MissingBits + 2; // An actual hole in a lazily filled range.
    public static double Missing { get; } = System.BitConverter.Int64BitsToDouble(MissingBits);
    static readonly double Undefined = System.BitConverter.Int64BitsToDouble(MissingBits + 1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double Encode(double? value) =>
        !value.HasValue ? Undefined : double.IsNaN(value.Value) ? double.NaN : value.Value;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double? Decode(double value) =>
        unchecked((ulong)(System.BitConverter.DoubleToInt64Bits(value) - MissingBits)) <= 2 ? null : value;
}
