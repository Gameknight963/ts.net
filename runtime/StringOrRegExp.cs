public readonly struct StringOrRegExp
{
    readonly string text;
    readonly TypedRegExp regex;

    StringOrRegExp(string text, TypedRegExp regex)
    {
        this.text = text;
        this.regex = regex;
    }

    public static StringOrRegExp FromString(string value) => new(value, null);
    public static StringOrRegExp FromRegExp(TypedRegExp value) => new(null, value);
    public static string TypeOf(StringOrRegExp value) => value.text != null ? "string" : "object";
    public static string AsString(StringOrRegExp value) => value.text;
    public static TypedRegExp AsRegExp(StringOrRegExp value) => value.regex;

    public static TypedStringArray Split(string text, StringOrRegExp separator, double? limit) => separator.regex == null
        ? TypedStringArray.Split(text, separator.text, limit)
        : TypedRegExp.Split(text, separator.regex, limit);

    public static string Replace(string text, StringOrRegExp search, string replacement) => search.regex == null
        ? Js.MlirReplaceText(text, search.text, replacement)
        : TypedRegExp.Replace(text, search.regex, replacement);
}
