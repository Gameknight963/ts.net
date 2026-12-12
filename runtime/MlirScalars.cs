using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirNumberPack(double value, bool defined) => defined ? value : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double MlirNumberPayload(double? value) => value.GetValueOrDefault();
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool MlirNumberDefined(double? value) => value.HasValue;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool? MlirBooleanPack(bool value, bool defined) => defined ? value : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool MlirBooleanPayload(bool? value) => value.GetValueOrDefault();
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool MlirBooleanDefined(bool? value) => value.HasValue;

    // This ABI admits only primitive strings and the undefined singleton.
    // Null belongs to the general value ABI, not this representation.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirStringPack(string value, bool defined) => defined ? value : Undefined;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string MlirStringPayload(object value) => value is string text ? text :
        ReferenceEquals(value, Undefined) ? "" : throw new InvalidCastException("Expected string or undefined");
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool MlirStringDefined(object value) => !ReferenceEquals(value, Undefined);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirBoxOptionalString(object value) => value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string MlirPackNullableString(string value, bool defined) => defined ? value : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string MlirNullableStringPayload(string value) => value ?? "";
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool MlirNullableStringDefined(string value) => value != null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirBoxNullableString(string value) => (object)value ?? Undefined;
    public static string MlirCheckedNullableString(object value) => value is string text ? text :
        ReferenceEquals(value, Undefined) ? null : throw new InvalidCastException("Expected string or undefined");

    // Keep this an ordinary, potentially throwing call in MLIR. In particular,
    // evaluating an unused .length on undefined must still throw.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string MlirRequireString(string payload, bool defined) => defined ? payload :
        throw new InvalidOperationException("Cannot read property of undefined");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string MlirRequireNullableString(string value) => value ??
        throw new InvalidOperationException("Cannot read property of undefined");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirStringDispatchLength(string value) => value?.Length ?? -1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirStringDispatchCharacter(string value, int index) => value[index];
}
