using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    public static object MlirArray() => new JsArray(0);
    public static object MlirObject() => new JsDynamicObject();
    public static void MlirDefineOwn(object target, string key, object value) => ((TsObject)target).DefineOwn(key, value);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirCheckedNumber(object value) => Cast<double?>(value, "Expected number or undefined");
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool? MlirCheckedBoolean(object value) => CastBoolean(value, "Expected boolean or undefined");
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirCheckedString(object value) => value is string || IsUndefined(value) ? value :
        throw new InvalidCastException("Expected string or undefined");
}
