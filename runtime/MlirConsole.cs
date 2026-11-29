public static partial class Js
{
    // Typed entry for the numeric MLIR backend; retain the existing console
    // implementation and formatting rather than using Console.WriteLine(double).
    public static void ConsoleLogNumber(double value) => ConsoleLog([BoxNumber(value)]);
    public static void ConsoleLogBoolean(bool value) => ConsoleLog([BoxBoolean(value)]);
    public static void ConsoleLogString(string value) => ConsoleLog([value]);
    public static string MlirNumberText(double value) => Text(BoxNumber(value));
    public static string MlirBooleanText(bool value) => Text(BoxBoolean(value));
    public static void ConsoleLogValue(object value) => ConsoleLog([value]);
    public static object MlirBoxNumber(double value) => value;
    public static object MlirBoxBoolean(bool value) => value ? BoxedTrue : BoxedFalse;
    public static object MlirBoxString(string value) => value;
    public static object MlirNull() => null;
    public static string MlirTemplateText(object value) => StringValue(value);
}
