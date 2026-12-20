using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

public sealed class TypedRegExp
{
    static readonly ConcurrentDictionary<string, Regex> globalLiteralEngines = new(StringComparer.Ordinal);

    // The compiler uses this only when the regex is a direct, unobservable literal
    // operand and the replacement is a string literal. Other patterns retain a
    // fresh regex object so lastIndex and replacement semantics stay local.
    public static string ReplaceGlobalLiteral(string text, string pattern, string replacement)
    {
        var engine = globalLiteralEngines.GetOrAdd(pattern, static source =>
            Js.CompileRegExpPattern(source, "g").Engine);
        if (Js.TryLiteralReplace(text, pattern, engine, replacement) is string result)
            return result;
        return Replace(text, Create(pattern, "g"), replacement);
    }

    readonly Regex engine;
    readonly Lazy<Regex> asciiEngine;
    readonly string pattern;
    readonly string flags;
    readonly string[] names;
    readonly int[] namedIndices;
    readonly int[][] duplicateIndices;
    readonly bool global, sticky, unicode, foldInput;
    Regex testEngine;
    Js.DigitRegExpCaptures digitCaptures;
    double? lastIndex = 0;

    TypedRegExp(string pattern, string flags, Regex engine, string[] names, Lazy<Regex> asciiEngine)
    {
        this.pattern = pattern;
        this.flags = flags;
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

    // Only for compiler-emitted operations that never expose the regex object.
    public static TypedRegExp SharedPlainLiteral(string pattern) => Js.SharedPlainRegExp(pattern);

    internal static TypedRegExp FromPlainEngine(string pattern, Regex engine, string[] names) =>
        new(pattern, "", engine, names, null);

    public static string Source(TypedRegExp regex) => Js.RegExpSource(regex.pattern);
    public static bool Present(TypedRegExp regex) => regex != null;
    public static double? ReadLastIndex(TypedRegExp regex) => regex.lastIndex;
    public static void WriteLastIndex(TypedRegExp regex, double? value) => regex.lastIndex = value;

    public static TypedStringArray Split(string text, TypedRegExp separator, double? limit)
    {
        if (!separator.foldInput && !separator.unicode && Js.ExactRegExpLiteral(separator.engine, separator.pattern) is string literal)
            return TypedStringArray.Split(text, literal, limit);
        return Js.SplitTypedRegExp(text, separator.engine, separator.foldInput, separator.unicode, limit);
    }

    public static TypedStringArray SplitWithWholeCapture(string text, TypedRegExp separator, double? limit) =>
        Js.SplitTypedRegExp(text, separator.engine, separator.foldInput, separator.unicode, limit, separator.pattern);

    public static TypedRegExpMatch SplitFirstMatch(string text, TypedRegExp separator)
    {
        var engine = separator.engine;
        bool canStopEarly = engine.MatchTimeout == Regex.InfiniteMatchTimeout;
        if (text.Length == 0)
        {
            if (!canStopEarly) engine.IsMatch(text);
            return default;
        }
        if (canStopEarly && !separator.foldInput && !separator.unicode &&
            (separator.digitCaptures ??= Js.DigitRegExpCaptures.Parse(separator.pattern, engine))
                .TryFirstMatch(text, engine, out var projected))
            return projected;

        Match first = null;
        int copied = 0, search = 0;
        while (search < text.Length)
        {
            var match = engine.Match(text, search);
            if (!match.Success || match.Index == text.Length) break;
            int end = match.Index + match.Length;
            if (end == copied)
            {
                search = match.Index + 1;
                continue;
            }
            first ??= match;
            if (canStopEarly) break;
            // With a deadline, a later match can throw even if its captures go unread.
            copied = end;
            search = end;
        }
        return new TypedRegExpMatch(text, first);
    }

    public static bool TestUnavailable() => throw Js.MakeThrown(new JsCaughtError("TypeError", "Value is not callable"));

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

    public static TypedStringArray GlobalMatch(TypedRegExp regex, string text)
    {
        if (!regex.global) throw new InvalidOperationException("Expected a global regular expression");
        regex.lastIndex = 0;
        string input = regex.foldInput ? Js.FoldRegExpInput(text) : text;
        List<string> matches = null;
        int position = 0;
        while (position <= text.Length)
        {
            Match match = regex.engine.Match(input, position);
            if (!match.Success || regex.sticky && match.Index != position) break;
            (matches ??= []).Add(Js.RegExpCaptureText(text, match));
            position = match.Length != 0 ? match.Index + match.Length :
                Js.RegExpAdvanceIndex(text, match.Index, regex.unicode);
        }
        return matches == null ? null : TypedStringArray.FromDense(matches.ToArray());
    }

    public static double Search(TypedRegExp regex, string text) =>
        Js.RegExpSearchIndex(regex.engine, regex.foldInput ? Js.FoldRegExpInput(text) : text, regex.sticky);

    public static string Replace(string text, TypedRegExp regex, string replacement)
    {
        if (regex.global) regex.lastIndex = 0;
        if (regex.flags == "g" && !regex.foldInput &&
            Js.TryLiteralReplace(text, regex.pattern, regex.engine, replacement) is string replaced)
            return replaced;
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

    public static string ReplaceWithCallback(string text, TypedRegExp regex, Func<string, string> callback) =>
        ReplaceMatches(text, regex, new MatchReplacement(callback));

    public static string ReplaceWithOffset(string text, TypedRegExp regex, Func<string, double?, string> callback) =>
        ReplaceMatches(text, regex, new OffsetReplacement(callback));

    public static string ReplaceWithOffsetAndInput(string text, TypedRegExp regex, Func<string, double?, string, string> callback) =>
        ReplaceMatches(text, regex, new InputReplacement(callback));

    interface IReplacement { string Invoke(string match, int offset, string input); }

    readonly struct MatchReplacement(Func<string, string> callback) : IReplacement
    {
        public string Invoke(string match, int offset, string input) => callback(match);
    }

    readonly struct OffsetReplacement(Func<string, double?, string> callback) : IReplacement
    {
        public string Invoke(string match, int offset, string input) => callback(match, offset);
    }

    readonly struct InputReplacement(Func<string, double?, string, string> callback) : IReplacement
    {
        public string Invoke(string match, int offset, string input) => callback(match, offset, input);
    }

    static string ReplaceMatches<T>(string text, TypedRegExp regex, T replacementCallback) where T : struct, IReplacement
    {
        if (regex.global) regex.lastIndex = 0;
        string input = regex.foldInput ? Js.FoldRegExpInput(text) : text;
        var scan = new Js.RegExpReplacementMatches(regex.engine, text, input, regex.lastIndex ?? double.NaN,
            regex.global, regex.sticky, regex.unicode);
        var first = scan.Next();
        if (!regex.global)
        {
            if (regex.sticky) regex.lastIndex = first == null ? 0 : first.Index + first.Length;
            if (first == null) return text;
            string replacement = replacementCallback.Invoke(Js.RegExpCaptureText(text, first), first.Index, text) ?? "undefined";
            return string.Concat(text.AsSpan(0, first.Index), replacement.AsSpan(), text.AsSpan(first.Index + first.Length));
        }
        if (first == null) return text;

        // Complete matching before invoking code that can change lastIndex.
        var matches = new List<Match> { first };
        while (scan.Next() is { } match) matches.Add(match);
        var result = new StringBuilder(text.Length);
        int copied = 0;
        foreach (var match in matches)
        {
            result.Append(text, copied, match.Index - copied);
            result.Append(replacementCallback.Invoke(Js.RegExpCaptureText(text, match), match.Index, text) ?? "undefined");
            copied = match.Index + match.Length;
        }
        return result.Append(text, copied, text.Length - copied).ToString();
    }
}
