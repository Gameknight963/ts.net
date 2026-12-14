using System;
using System.Text.RegularExpressions;

public readonly struct TypedRegExpMatch
{
    readonly string input;
    readonly Match match;
    readonly Range[] splitCaptures;

    internal TypedRegExpMatch(string input, Match match)
    {
        this.input = input;
        this.match = match;
    }

    internal TypedRegExpMatch(string input, Range[] splitCaptures)
    {
        this.input = input;
        this.splitCaptures = splitCaptures;
    }

    public static TypedRegExpMatch Missing() => default;

    public static bool Present(TypedRegExpMatch value) => value.match != null || value.splitCaptures != null;

    public static void RequireIterable(TypedRegExpMatch value)
    {
        if (!Present(value))
            throw Js.MakeThrown(new JsCaughtError("TypeError",
                "object null is not iterable (cannot read property Symbol(Symbol.iterator))"));
    }

    public static void RequireWholeCaptureWrite(TypedRegExpMatch value)
    {
        if (!Present(value))
            throw Js.MakeThrown(new JsCaughtError("TypeError", "Cannot set properties of null (setting '0')"));
    }

    public static void RequireCaptureWrite(TypedRegExpMatch value, double index)
    {
        if (!Present(value))
            throw Js.MakeThrown(new JsCaughtError("TypeError", $"Cannot set properties of null (setting '{Js.Text(index)}')"));
    }
    public static double Length(TypedRegExpMatch value)
    {
        Require(value, "length");
        return value.splitCaptures?.Length ?? value.match.Groups.Count;
    }

    public static double Index(TypedRegExpMatch value)
    {
        Require(value, "index");
        return value.splitCaptures is { } captures ? captures[0].Start.Value : value.match.Index;
    }
    public static string Input(TypedRegExpMatch value) => Require(value, "input").input;

    public static string Capture(TypedRegExpMatch value, double? index)
    {
        if (value.splitCaptures is { } captures)
            return ReadSplitRange(captures, index) is { } range ? value.input[range] : null;
        var group = ReadGroup(value, index);
        return group == null ? null : Js.RegExpCaptureText(value.input, group);
    }

    public static string SplitCapture(TypedRegExpMatch value, double index)
    {
        if (value.splitCaptures is { } captures)
            return SplitRange(captures, (int)index) is { } range ? value.input[range] : null;
        if (value.match == null) return null;
        var group = value.match.Groups[(int)index];
        return group.Success ? Js.RegExpCaptureText(value.input, group) : null;
    }

    public static double CaptureLength(TypedRegExpMatch value, double? index)
    {
        if (value.splitCaptures is { } captures)
        {
            if (ReadSplitRange(captures, index) is { } range) return range.End.Value - range.Start.Value;
        }
        else if (ReadGroup(value, index) is { } group) return group.Length;
        throw Js.MakeThrown(new JsCaughtError("TypeError", "Cannot read properties of undefined (reading 'length')"));
    }

    static Range? SplitRange(Range[] captures, int index)
    {
        if ((uint)index >= (uint)captures.Length) return null;
        var range = captures[index];
        return range.Start.Value == range.End.Value ? null : range;
    }

    static Range? ReadSplitRange(Range[] captures, double? index)
    {
        double key = index.GetValueOrDefault(-1);
        if (!(key >= 0 && key < captures.Length) || key != Math.Truncate(key)) return null;
        return SplitRange(captures, (int)key);
    }

    static Group ReadGroup(TypedRegExpMatch value, double? index)
    {
        if (value.match == null) throw MissingProperty(index.HasValue ? Js.Text(index.Value) : "undefined");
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
