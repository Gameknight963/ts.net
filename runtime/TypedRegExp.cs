using System;
using System.Text;
using System.Text.RegularExpressions;

public sealed class TypedRegExp
{
    readonly Regex engine;
    readonly Lazy<Regex> asciiEngine;
    readonly string pattern;
    readonly string[] names;
    readonly int[] namedIndices;
    readonly int[][] duplicateIndices;
    readonly bool global, sticky, unicode, foldInput;
    Regex testEngine;
    double? lastIndex = 0;

    TypedRegExp(string pattern, string flags, Regex engine, string[] names, Lazy<Regex> asciiEngine)
    {
        this.pattern = pattern;
        this.engine = engine;
        this.asciiEngine = asciiEngine;
        this.names = names;
        namedIndices = Js.RegExpCaptureIndices(engine, names);
        duplicateIndices = Js.RegExpDuplicateCaptureIndices(engine, names);
        global = flags.Contains('g');
        sticky = flags.Contains('y');
        unicode = flags.Contains('u') || flags.Contains('v');
        foldInput = Js.RegExpNeedsFoldInput(engine);
    }

    public static TypedRegExp Create(string pattern, string flags)
    {
        var compiled = Js.CompileRegExpPattern(pattern, flags);
        return new TypedRegExp(pattern, compiled.Flags, compiled.Engine, compiled.Names, compiled.AsciiEngine);
    }

    public static string Source(TypedRegExp regex) => Js.RegExpSource(regex.pattern);
    public static bool Present(TypedRegExp regex) => regex != null;
    public static double? ReadLastIndex(TypedRegExp regex) => regex.lastIndex;
    public static void WriteLastIndex(TypedRegExp regex, double? value) => regex.lastIndex = value;

    public static bool Test(TypedRegExp regex, string text)
    {
        string matchingText = regex.foldInput ? Js.FoldRegExpInput(text) : text;
        if (!regex.global && !regex.sticky)
            return (regex.testEngine ??= Js.RegExpTestEngine(regex.engine)).IsMatch(matchingText);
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

    public static string Replace(string text, TypedRegExp regex, string replacement)
    {
        if (regex.global) regex.lastIndex = 0;
        string input = regex.foldInput ? Js.FoldRegExpInput(text) : text;
        var scan = new Js.RegExpReplacementMatches(regex.engine, text, input, regex.lastIndex ?? double.NaN,
            regex.global, regex.sticky, regex.unicode);
        StringBuilder result = null;
        int copied = 0;
        while (scan.Next() is { } match)
        {
            if (regex.sticky || regex.global) regex.lastIndex = match.Index + match.Length;
            result ??= new StringBuilder(text.Length);
            Js.AppendRegExpReplacement(result, replacement, text, match, copied,
                regex.names, regex.namedIndices, regex.duplicateIndices);
            copied = match.Index + match.Length;
        }
        if (regex.global || regex.sticky && result == null) regex.lastIndex = 0;
        return result == null ? text : result.Append(text, copied, text.Length - copied).ToString();
    }
}
