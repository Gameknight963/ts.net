using System;
using System.Text.RegularExpressions;

public sealed class TypedRegExp
{
    readonly Regex engine;
    readonly Lazy<Regex> asciiEngine;
    readonly string pattern;
    readonly bool global, sticky, unicode, foldInput;
    double? lastIndex = 0;

    TypedRegExp(string pattern, string flags, Regex engine, Lazy<Regex> asciiEngine)
    {
        this.pattern = pattern;
        this.engine = engine;
        this.asciiEngine = asciiEngine;
        global = flags.Contains('g');
        sticky = flags.Contains('y');
        unicode = flags.Contains('u') || flags.Contains('v');
        foldInput = Js.RegExpNeedsFoldInput(engine);
    }

    public static TypedRegExp Create(string pattern, string flags)
    {
        var compiled = Js.CompileRegExpPattern(pattern, flags);
        return new TypedRegExp(pattern, compiled.Flags, compiled.Engine, compiled.AsciiEngine);
    }

    public static string Source(TypedRegExp regex) => Js.RegExpSource(regex.pattern);
    public static double? ReadLastIndex(TypedRegExp regex) => regex.lastIndex;
    public static void WriteLastIndex(TypedRegExp regex, double? value) => regex.lastIndex = value;

    public static bool Test(TypedRegExp regex, string text)
    {
        string matchingText = regex.foldInput ? Js.FoldRegExpInput(text) : text;
        bool success = Js.TestRegExp(regex.engine, text, matchingText, regex.lastIndex ?? double.NaN, regex.global, regex.sticky,
            regex.unicode, out double? next);
        if (next.HasValue) regex.lastIndex = next.Value;
        return success;
    }

    public static TypedRegExpMatch Exec(TypedRegExp regex, string text)
    {
        string matchingText = regex.foldInput ? Js.FoldRegExpInput(text) : text;
        var match = Js.ExecRegExp(regex.engine, regex.asciiEngine, text, matchingText, regex.lastIndex ?? double.NaN,
            regex.global, regex.sticky, regex.unicode, out double? next);
        if (next.HasValue) regex.lastIndex = next.Value;
        return match == null ? default : new TypedRegExpMatch(text, match);
    }
}
