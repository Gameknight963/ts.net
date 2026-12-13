using System;
using System.Text.RegularExpressions;

public readonly struct TypedRegExpMatch
{
    readonly string input;
    readonly Match match;

    internal TypedRegExpMatch(string input, Match match)
    {
        this.input = input;
        this.match = match;
    }

    public static bool Present(TypedRegExpMatch value) => value.match != null;
    public static double Length(TypedRegExpMatch value) => Require(value, "length").match.Groups.Count;
    public static double Index(TypedRegExpMatch value) => Require(value, "index").match.Index;
    public static string Input(TypedRegExpMatch value) => Require(value, "input").input;

    public static string Capture(TypedRegExpMatch value, double? index)
    {
        var group = ReadGroup(value, index);
        return group == null ? null : Js.RegExpCaptureText(value.input, group);
    }

    public static string SplitCapture(TypedRegExpMatch value, double index)
    {
        if (value.match == null) return null;
        var group = value.match.Groups[(int)index];
        return group.Success ? Js.RegExpCaptureText(value.input, group) : null;
    }

    public static double CaptureLength(TypedRegExpMatch value, double? index)
    {
        var group = ReadGroup(value, index);
        if (group != null) return group.Length;
        throw Js.MakeThrown(new JsCaughtError("TypeError", "Cannot read properties of undefined (reading 'length')"));
    }

    static Group ReadGroup(TypedRegExpMatch value, double? index)
    {
        if (!Present(value)) throw MissingProperty(index.HasValue ? Js.Text(index.Value) : "undefined");
        double key = index.GetValueOrDefault(-1);
        if (!(key >= 0 && key < value.match.Groups.Count) || key != Math.Truncate(key)) return null;
        var group = key == 0 ? value.match : value.match.Groups[(int)key];
        return group.Success ? group : null;
    }

    static TypedRegExpMatch Require(TypedRegExpMatch value, string property) =>
        Present(value) ? value : throw MissingProperty(property);
    static Exception MissingProperty(string property) =>
        Js.MakeThrown(new JsCaughtError("TypeError", $"Cannot read properties of null (reading '{property}')"));
}
