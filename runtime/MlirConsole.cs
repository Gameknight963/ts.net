public static partial class Js
{
    // Typed entry for the numeric MLIR backend; retain the existing console
    // implementation and formatting rather than using Console.WriteLine(double).
    public static void ConsoleLogNumber(double value) => ConsoleLog([BoxNumber(value)]);
    public static void ConsoleLogBoolean(bool value) => ConsoleLog([BoxBoolean(value)]);
    public static void ConsoleLogString(string value) => ConsoleLog([value]);
    public static string MlirNumberText(double value) => NumberKeyString(value);
    public static string MlirBooleanText(bool value) => value ? "true" : "false";
    public static string MlirConsoleNumberText(double value) =>
        value == 0 && double.IsNegative(value) ? "-0" : MlirNumberText(value);
    public static void MlirWriteNumber(double value) => System.Console.WriteLine(MlirConsoleNumberText(value));
    public static void MlirWriteBoolean(bool value) => System.Console.WriteLine(MlirBooleanText(value));
    public static void MlirWriteString(string value) => System.Console.WriteLine(value);
    public static void MlirWriteOptionalNumber(double? value)
    {
        if (value.HasValue) MlirWriteNumber(value.Value);
        else System.Console.WriteLine("undefined");
    }
    public static void MlirWriteOptionalBoolean(bool? value)
    {
        if (value.HasValue) MlirWriteBoolean(value.Value);
        else System.Console.WriteLine("undefined");
    }
    public static void ConsoleLogValue(object value) => ConsoleLog([value]);
    public static object MlirBoxNumber(double value) => value;
    public static object MlirBoxBoolean(bool value) => value ? BoxedTrue : BoxedFalse;
    public static object MlirBoxString(string value) => value;
    public static object MlirNull() => null;
    public static string MlirTemplateText(object value) => StringValue(value);
}
