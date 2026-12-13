using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    sealed class StringRangeFunction(bool substring, string name) : JsFunction(
        (FunctionBody)(static _ => throw new InvalidOperationException("String range method requires a receiver")), null, name, 2)
    {
        internal readonly bool Substring = substring;
        public override double? InvokeMethodNumber0(object receiver) => Cast<double?>(StringRangePrimitive(this, receiver, null, null), "Function result violates number type");
        public override double? InvokeMethodNumber1(object receiver, double? first) => Cast<double?>(StringRangePrimitive(this, receiver, first, null), "Function result violates number type");
        public override double? InvokeMethodNumber2(object receiver, double? first, double? second) => Cast<double?>(StringRangePrimitive(this, receiver, first, second), "Function result violates number type");
        public override object InvokeReceiver0(object receiver) => StringRangePrimitive(this, receiver, null, null);
        public override object InvokeReceiverNumber1(object receiver, double? value) => StringRangePrimitive(this, receiver, value, null);
        public override object InvokeReceiverArgument1(object receiver, object value) => StringRangeConverted(this, receiver, value, Undefined);
        public override object InvokeWithReceiver(object receiver, object[] arguments) => StringRangeConverted(this, receiver, FunctionArgument(arguments, 0), FunctionArgument(arguments, 1));
    }
    sealed class StringSubstrFunction() : JsFunction(
        (FunctionBody)(static _ => throw new InvalidOperationException("String method requires a receiver")), null, "substr", 2)
    {
        public override object InvokeWithReceiver(object receiver, object[] arguments)
        {
            string text = AtString(receiver);
            double first = Number(FunctionArgument(arguments, 0));
            object requested = FunctionArgument(arguments, 1);
            return MlirSubstrText(text, first, IsUndefined(requested) ? null : Number(requested));
        }
    }
    static class StringRangeFunctions
    {
        internal static readonly StringRangeFunction Slice = new(false, "slice");
        internal static readonly StringRangeFunction Substring = new(true, "substring");
    }
    static object StringRangeTarget(string name) => name == "slice" ? StringRangeFunctions.Slice : StringRangeFunctions.Substring;
    // Only an own data method on the intrinsic prototype can be reused without
    // invoking a getter. Primitive indexed characters and length shadow it.
    public static string TryStringRangeValue(object receiver, object key, double first)
    {
        if (receiver is not string text || key is not string name || name == "length" ||
            JsArray.Index(name, out uint index) && index < text.Length) return null;
        return PrimitivePrototype(text) is JsBoxedPrimitive prototype && prototype.OwnDataValue(name) is StringRangeFunction method
            ? StringRange(text, first, text.Length, method.Substring) : null;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int StringRangeBound(double value, int length, bool substring)
    {
        value = CharacterPosition(value);
        if (!substring && value < 0) value += length;
        return value <= 0 ? 0 : value >= length ? length : ToInt32(value);
    }
    static string StringRange(string text, double first, double last, bool substring)
    {
        int start = StringRangeBound(first, text.Length, substring);
        int end = StringRangeBound(last, text.Length, substring);
        if (substring && start > end) (start, end) = (end, start);
        int count = end > start ? end - start : 0;
        return count == 1 ? Iteration.CodeUnit(text[start]) : text.Substring(start, count);
    }
    public static string MlirSliceText(string text, double? first, double? last) =>
        StringRange(text, first.GetValueOrDefault(), last ?? text.Length, false);
    public static string MlirSubstringText(string text, double? first, double? last) =>
        StringRange(text, first.GetValueOrDefault(), last ?? text.Length, true);
    public static string MlirSubstrText(string text, double? first, double? requested)
    {
        int start = StringRangeBound(first.GetValueOrDefault(), text.Length, false);
        double length = requested is double value ? CharacterPosition(value) : text.Length;
        int count = length <= 0 ? 0 : length >= text.Length - start ? text.Length - start : (int)length;
        return count == 1 ? Iteration.CodeUnit(text[start]) : text.Substring(start, count);
    }

    static string StringRangePrimitive(StringRangeFunction method, object receiver, double? first, double? last)
    {
        string text = AtString(receiver);
        return StringRange(text, first.GetValueOrDefault(), last ?? text.Length, method.Substring);
    }
    static string StringRangeConverted(StringRangeFunction method, object receiver, object first, object last)
    {
        string text = AtString(receiver);
        double start = Number(first);
        double end = IsUndefined(last) ? text.Length : Number(last);
        return StringRange(text, start, end, method.Substring);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object CallMethodIndices(object target, object receiver, double? first, double? last) => target is StringRangeFunction range
        ? StringRangePrimitive(range, receiver, first, last)
        : CallMethod(target, receiver, new[]{BoxNumber(first), BoxNumber(last)});
}
