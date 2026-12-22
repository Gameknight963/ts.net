using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    enum CharacterKind { CharAt, CharCodeAt, CodePointAt }
    sealed class CharacterFunction(CharacterKind kind, string name) : JsFunction(
        (FunctionBody)(static _ => throw new InvalidOperationException("String character method requires a receiver")), null, name, 1)
    {
        internal readonly CharacterKind Kind = kind;
        public override double? InvokeMethodNumber0(object receiver) => CharacterNumericResult(this, receiver, 0);
        public override double? InvokeMethodNumber1(object receiver, double? value) => CharacterNumericResult(this, receiver, value.GetValueOrDefault());
        public override double? InvokeMethodNumber2(object receiver, double? first, double? second) => InvokeMethodNumber1(receiver, first);
        public override object InvokeReceiver0(object receiver) => CharacterValue(AtString(receiver), 0, Kind);
        public override object InvokeReceiverNumber1(object receiver, double? value) => CharacterValue(AtString(receiver), value.GetValueOrDefault(), Kind);
        public override object InvokeReceiverArgument1(object receiver, object value) => CharacterConverted(this, receiver, value);
        public override object InvokeWithReceiver(object receiver, object[] arguments) => CharacterConverted(this, receiver, FunctionArgument(arguments, 0));
    }
    static class CharacterFunctions
    {
        internal static readonly CharacterFunction CharAt = new(CharacterKind.CharAt, "charAt");
        internal static readonly CharacterFunction CharCodeAt = new(CharacterKind.CharCodeAt, "charCodeAt");
        internal static readonly CharacterFunction CodePointAt = new(CharacterKind.CodePointAt, "codePointAt");
    }
    public static string TryStringCodeUnitLoop(object receiver) =>
        receiver is string text && PrimitivePrototype(text) is JsBoxedPrimitive prototype &&
        ReferenceEquals(prototype.OwnDataValue("charCodeAt"), CharacterFunctions.CharCodeAt) ? text : null;
    public static string TryStringCodePointLoop(object receiver) =>
        receiver is string text && PrimitivePrototype(text) is JsBoxedPrimitive prototype &&
        ReferenceEquals(prototype.OwnDataValue("codePointAt"), CharacterFunctions.CodePointAt) ? text : null;
    // Both readers require an index within the guarded string's length.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double ReadStringCodeUnit(string text, int index) => text[index];
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double ReadStringCodePoint(string text, int index)
    {
        char first = text[index];
        return char.IsHighSurrogate(first) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1])
            ? char.ConvertToUtf32(first, text[index + 1]) : first;
    }
    static object CharacterTarget(string name) => name switch {
        "charAt" => CharacterFunctions.CharAt,
        "charCodeAt" => CharacterFunctions.CharCodeAt,
        "codePointAt" => CharacterFunctions.CodePointAt,
        _ => Undefined
    };
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double CharacterPosition(double position) => double.IsNaN(position) ? 0 : Math.Truncate(position);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int CharacterIndex(string text, double position)
    {
        // A position strictly between -1 and 0 truncates to the first code unit.
        if (position <= -1) return -1;
        int length = text.Length;
        if (length == 0) return -1;
        if (position < length) return (int)position;
        return double.IsNaN(position) ? 0 : -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double? CharacterNumber(string text, double position, CharacterKind kind)
    {
        int index = CharacterIndex(text, position);
        if (index < 0) return kind == CharacterKind.CharCodeAt ? double.NaN : null;
        char first = text[index];
        if (kind == CharacterKind.CodePointAt && char.IsHighSurrogate(first) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            return char.ConvertToUtf32(first, text[index + 1]);
        return first;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double MlirReadCharCode(string text, double? position) =>
        MlirReadCharCodeAt(text, position.GetValueOrDefault());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double MlirReadCharCodeAt(string text, double position)
    {
        int index = CharacterIndex(text, position);
        return index < 0 ? double.NaN : text[index];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double MlirReadCharCodeAtInt(string text, int index) =>
        (uint)index < (uint)text.Length ? text[index] : double.NaN;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double MlirReadCharCodeAtBounded(string text, double index) => text[(int)index];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double MlirReadCharCodeAtBoundedInt(string text, int index) => text[index];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadCharCodeAtBoundedInt32(string text, double index) => text[(int)index];

    public static double MlirScanCodeUnit(string text, double start, double needle)
    {
        int length = text.Length;
        if (!(start < length)) return start;

        if (start >= 0 && start == (int)start)
        {
            if (!IsCodeUnit(needle)) return length;
            int match = text.AsSpan((int)start).IndexOf((char)needle);
            // Return the original value when the first code unit matches, preserving -0.
            return match == 0 ? start : match < 0 ? length : start + match;
        }

        while (start < length && MlirReadCharCode(text, start) != needle) start += 1;
        return start;
    }

    public static double MlirScanAnyCodeUnit(string text, double start, double first, double second, double third)
    {
        int length = text.Length;
        if (!(start < length)) return start;

        if (start >= 0 && start == (int)start && IsCodeUnit(first) && IsCodeUnit(second) && IsCodeUnit(third))
        {
            int match = text.AsSpan((int)start).IndexOfAny((char)first, (char)second, (char)third);
            return match == 0 ? start : match < 0 ? length : start + match;
        }

        while (start < length)
        {
            double code = MlirReadCharCode(text, start);
            if (code == first || code == second || code == third) break;
            start += 1;
        }
        return start;
    }

    static bool IsCodeUnit(double value) => value >= char.MinValue && value <= char.MaxValue && value == (int)value;

    public static double? MlirReadCodePoint(string text, double? position) =>
        CharacterNumber(text, position.GetValueOrDefault(), CharacterKind.CodePointAt);
    public static string MlirReadChar(string text, double? position) =>
        CharacterAt(text, position.GetValueOrDefault());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double? CharacterNumericResult(CharacterFunction method, object receiver, double position)
    {
        string text = AtString(receiver);
        return method.Kind == CharacterKind.CharAt
            ? Cast<double?>(CharacterValue(text, position, method.Kind), "Function result violates number type")
            : CharacterNumber(text, position, method.Kind);
    }
    static object CharacterValue(string text, double position, CharacterKind kind)
    {
        if (kind != CharacterKind.CharAt) return BoxNumber(CharacterNumber(text, position, kind));
        return CharacterAt(text, position);
    }
    static string CharacterAt(string text, double position)
    {
        int index = CharacterIndex(text, position);
        return index >= 0 ? Iteration.CodeUnit(text[index]) : "";
    }
    static object CharacterConverted(CharacterFunction method, object receiver, object index)
    {
        // ToString(this) must precede observable conversion of the index.
        string text = AtString(receiver);
        return CharacterValue(text, Number(index), method.Kind);
    }
}
