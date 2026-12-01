using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    // Compiler-private buffers. These never replace TypeScript array values.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirCallArguments(int length) => length == 0 ? Array.Empty<object>() : new object[length];
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirStoreCallArgument(object arguments, int index, object value) => ((object[])arguments)[index] = value;
    public static object MlirCallFunctionArguments(object target, object arguments) => CallFunction(target, (object[])arguments);
    public static object MlirCallMethodArguments(object target, object receiver, object arguments) => CallMethod(target, receiver, (object[])arguments);
    public static object MlirConstructArguments(object target, object arguments) => Construct(target, (object[])arguments);
    public static void MlirLogArguments(object arguments) => ConsoleLog((object[])arguments);
}
