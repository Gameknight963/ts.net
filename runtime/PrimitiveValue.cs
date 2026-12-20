public readonly struct PrimitiveValue
{
    internal enum Tag : byte { Undefined, Null, Number, String, Boolean }

    readonly Tag tag;
    readonly double number;
    readonly string text;
    internal Tag Kind => tag;

    PrimitiveValue(Tag tag, double number = 0, string text = null)
    {
        this.tag = tag;
        this.number = number;
        this.text = text;
    }

    public static PrimitiveValue Undefined() => default;
    public static PrimitiveValue Null() => new(Tag.Null);
    public static PrimitiveValue Number(double? value) => value is double number ? new(Tag.Number, number) : default;
    public static PrimitiveValue String(string value) => value != null ? new(Tag.String, text: value) : default;
    public static PrimitiveValue Boolean(bool? value) => value is bool boolean ? new(Tag.Boolean, boolean ? 1 : 0) : default;

    public static string TypeOf(PrimitiveValue value) => value.tag switch
    {
        Tag.Null => "object",
        Tag.Number => "number",
        Tag.String => "string",
        Tag.Boolean => "boolean",
        _ => "undefined"
    };

    public static string ConsoleText(PrimitiveValue value) => value.tag switch
    {
        Tag.Null => "null",
        Tag.Number => Js.MlirConsoleNumberText(value.number),
        Tag.String => value.text,
        Tag.Boolean => value.number != 0 ? "true" : "false",
        _ => "undefined"
    };

    public static double AsNumber(PrimitiveValue value) => value.number;
    public static double ToNumber(PrimitiveValue value) => value.tag == Tag.String
        ? Js.MlirParseNumber(value.text) : NonStringNumber(value);
    public static string AsString(PrimitiveValue value) => value.text;
    public static bool IsString(PrimitiveValue value) => value.tag == Tag.String;
    public static bool IsNumber(PrimitiveValue value) => value.tag == Tag.Number;
    public static bool IsBoolean(PrimitiveValue value) => value.tag == Tag.Boolean;
    public static bool AsBoolean(PrimitiveValue value) => value.number != 0;
    public static bool IsNull(PrimitiveValue value) => value.tag == Tag.Null;
    public static bool IsUndefined(PrimitiveValue value) => value.tag == Tag.Undefined;
    public static double NonStringNumber(PrimitiveValue value) => value.tag switch
    {
        Tag.Null => 0,
        Tag.Number or Tag.Boolean => value.number,
        Tag.Undefined => double.NaN,
        _ => throw new System.InvalidOperationException("Expected a non-string primitive")
    };

    public static double NumericKey(PrimitiveValue value) => value.tag == Tag.Number ? value.number : double.NaN;

    public static string NonStringKeyText(PrimitiveValue value) => value.tag switch
    {
        Tag.Null => "null",
        Tag.Undefined => "undefined",
        Tag.Boolean => value.number != 0 ? "true" : "false",
        Tag.Number => Js.MlirNumberText(value.number),
        _ => throw new System.InvalidOperationException("Expected a non-string primitive")
    };
    public static bool StrictEquals(PrimitiveValue left, PrimitiveValue right) =>
        left.tag == right.tag && left.tag switch
        {
            Tag.Number or Tag.Boolean => left.number == right.number,
            Tag.String => left.text == right.text,
            _ => true
        };

    public static bool LooseEquals(PrimitiveValue left, PrimitiveValue right)
    {
        if (left.tag == right.tag) return StrictEquals(left, right);
        bool leftNullish = left.tag is Tag.Null or Tag.Undefined;
        bool rightNullish = right.tag is Tag.Null or Tag.Undefined;
        if (leftNullish || rightNullish) return leftNullish && rightNullish;
        return ToNumber(left) == ToNumber(right);
    }

    public static bool IsTruthy(PrimitiveValue value) => value.tag switch
    {
        Tag.Number => value.number != 0 && !double.IsNaN(value.number),
        Tag.String => value.text.Length != 0,
        Tag.Boolean => value.number != 0,
        _ => false
    };
}
