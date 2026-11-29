public static partial class Js
{
    public static object MlirGeneratorCreate(object start, bool asynchronous) => new GeneratorValue((JsFunction)start, asynchronous);
    public static object MlirGeneratorDelegate(object source, object continuation, bool asynchronous)
        => asynchronous ? AsyncGeneratorDelegate(source, (JsFunction)continuation)
            : new GeneratorDelegate(GeneratorIterator(source), (JsFunction)continuation);
}
