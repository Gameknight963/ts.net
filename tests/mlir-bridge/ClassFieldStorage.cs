static class ClassFieldStorage
{
    internal static void Check()
    {
        var fields = Js.MlirFunction(static (_, receiver, _) => {
            Js.DefineClassNumberField(receiver, "", 2);
            Js.DefineClassField(receiver, "label", "first");
            return Js.Undefined;
        }, Js.Undefined, "fields", 0, "", false);
        var type = (JsClassFunction)Js.MlirCreateClassFields("Small", fields, Js.Undefined, Js.Undefined, false, "class Small {}",
            2, 2, "", "label", null, null);
        var first = (JsNumericClassInstance)type.Construct([]);
        var second = (JsNumericClassInstance)type.Construct([]);
        if (first.GetNumberProperty("") != 2 || !Js.Equal(first.Get("label"), "first") ||
            !Js.InstanceOf(first, type) || !Js.Equal(Js.CallMethod0(type.Get("toString"), type), "class Small {}"))
            throw new Exception("Scalar class allocation or metadata failed");
        first.Set("label", null);
        if (first.Get("label") != null || !Js.Equal(second.Get("label"), "first"))
            throw new Exception("Reference fields lost null or shared instance storage");
        first.Set("", "changed"); // Numeric mismatch must materialize all fields.
        if (!Js.Equal(first.Get(""), "changed") || first.Get("label") != null || second.GetNumberProperty("") != 2)
            throw new Exception("Scalar class materialization lost fields");
        foreach (var invalid in new[] { (0, 0, "", "label"), (5, 0, "", "label"),
            (2, 4, "", "label"), (2, 0, "same", "same"), (2, 0, "", (string)null!) }) {
            try {
                Js.MlirCreateClassFields("Invalid", fields, Js.Undefined, Js.Undefined, false, "",
                    invalid.Item1, invalid.Item2, invalid.Item3, invalid.Item4, null, null);
                throw new Exception("Malformed class layout accepted");
            }
            catch (ArgumentException) { }
        }
        Console.WriteLine("PASS scalar class fields, empty names, materialization and invalid layouts");
    }
}
