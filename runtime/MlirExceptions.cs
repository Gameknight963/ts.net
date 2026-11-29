using System;
using System.Runtime.ExceptionServices;

public static partial class Js
{
    public static object MlirCaught(object exception) => CaughtValue((Exception)exception);
    public static void MlirRethrow(object exception) => ExceptionDispatchInfo.Throw((Exception)exception);
}
