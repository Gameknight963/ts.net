using System;

public readonly struct StringOrByteView
{
    readonly string text;
    readonly ArraySegment<byte> bytes;

    StringOrByteView(string text, ArraySegment<byte> bytes)
    {
        this.text = text;
        this.bytes = bytes;
    }

    public static StringOrByteView FromString(string text) => new(text, default);
    public static StringOrByteView FromBytes(ArraySegment<byte> bytes) => new(null, bytes);
    public static ArraySegment<byte> AsBytes(StringOrByteView value) => value.bytes;
    public static bool IsTruthy(StringOrByteView value) =>
        !string.IsNullOrEmpty(value.text) || Js.MlirByteViewPresent(value.bytes);
    public static string TypeOf(StringOrByteView value) =>
        value.text != null ? "string" : value.bytes.Array != null ? "object" : "undefined";

    public static bool EqualsString(StringOrByteView value, string text) =>
        value.bytes.Array == null && value.text == text;

    public static double Length(StringOrByteView value)
    {
        if (value.text != null) return value.text.Length;
        Js.CheckOwnedArrayProperty(value.bytes.Array, "length");
        return value.bytes.Count;
    }

    public static PrimitiveValue ShortCircuitValue(StringOrByteView value) =>
        value.bytes.Array == null ? PrimitiveValue.String(value.text) : PrimitiveValue.Null();
}
