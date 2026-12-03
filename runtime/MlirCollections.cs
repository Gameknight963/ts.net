using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    public static object MlirArray() => new JsArray(0);
    public static object MlirNumericArrayLiteral() => new TaggedArray(0);
    public static void MlirAppendLiteralNumber(object target, double value) => ((TaggedArray)target).AppendUnexposedNumber(value);
    public static object MlirConstructNumericArray0(object target) => ReferenceEquals(target, RuntimeNamespaces.Array)
        ? new TaggedArray(0) : Construct0(target);
    public static object MlirConstructNumericArray1(object target, double? value)
    {
        if (!ReferenceEquals(target, RuntimeNamespaces.Array)) return ConstructNumberArgument(target, value);
        var array = new TaggedArray(0);
        if (value.HasValue) array.SetLength(value.Value);
        else array.Append(Undefined);
        return array;
    }
    public static object MlirObject() => new JsDynamicObject();
    public static void MlirDefineOwn(object target, string key, object value) => ((TsObject)target).DefineOwn(key, value);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirCheckedNumber(object value) => Cast<double?>(value, "Expected number or undefined");
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool? MlirCheckedBoolean(object value) => CastBoolean(value, "Expected boolean or undefined");
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirCheckedString(object value) => value is string || IsUndefined(value) ? value :
        throw new InvalidCastException("Expected string or undefined");
    // Reference assertions accept null, like Check<string>. The paired string
    // ABI above remains narrower; asserted null needs general value storage.
    public static object MlirAssertString(object value) => value is null or string || IsUndefined(value) ? value :
        throw new InvalidCastException("Expected string, null or undefined");
}
