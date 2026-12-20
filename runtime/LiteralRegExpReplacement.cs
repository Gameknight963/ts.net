using System;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

public static partial class Js
{
    sealed record LiteralReplacePlan(string Required, string TakesPriority, bool Exact = false);
    sealed record LiteralReplaceCache(string Source, LiteralReplacePlan Plan);
    static readonly ConditionalWeakTable<Regex, LiteralReplaceCache> literalReplacePlans = new();
    static readonly LiteralReplacePlan unsupportedLiteralReplace = new(null, null);

    static LiteralReplacePlan ParseLiteralReplacePlan(string source)
    {
        if (source.Length == 0 || source.Length > 128) return unsupportedLiteralReplace;
        int offset = 0;
        string first = ReadLiteralRegExpArm(source, ref offset);
        if (first == null) return unsupportedLiteralReplace;
        if (offset == source.Length) return new(first, null, Exact: true);

        offset++;
        string last = ReadLiteralRegExpArm(source, ref offset);
        if (last == null || offset != source.Length) return unsupportedLiteralReplace;
        // An earlier short alternative shadows a later longer one at every match.
        if (last.StartsWith(first, StringComparison.Ordinal)) return new(first, null);
        return first.StartsWith(last, StringComparison.Ordinal) ? new(last, first) : unsupportedLiteralReplace;
    }

    static string ReadLiteralRegExpArm(ReadOnlySpan<char> source, ref int offset, bool stopAtGroup = false)
    {
        var literal = new StringBuilder();
        while (offset < source.Length && source[offset] != '|' && !(stopAtGroup && source[offset] == '('))
        {
            char ch = source[offset++];
            if (ch == '\\')
            {
                if (offset == source.Length) return null;
                const string escapedPunctuation = @"\^$.*+?()[]{}|/";
                ch = source[offset++] switch
                {
                    'r' => '\r', 'n' => '\n', 't' => '\t', 'f' => '\f', 'v' => '\v',
                    char escaped when escapedPunctuation.Contains(escaped) => escaped,
                    _ => '\0'
                };
                if (ch == '\0') return null;
            }
            else if (ch < ' ' || ch > '~' || "^$.*+?()[]{}".Contains(ch)) return null;
            literal.Append(ch);
        }
        return literal.Length == 0 ? null : literal.ToString();
    }

    static LiteralReplaceCache CacheLiteralReplacePlan(Regex engine, string source) =>
        literalReplacePlans.GetValue(engine, _ => new(source, ParseLiteralReplacePlan(source)));

    internal static string ExactRegExpLiteral(Regex engine, string source)
    {
        if ((engine.Options & RegexOptions.IgnoreCase) != 0 || engine.MatchTimeout != Regex.InfiniteMatchTimeout)
            return null;
        var cached = literalReplacePlans.TryGetValue(engine, out var entry) ? entry : CacheLiteralReplacePlan(engine, source);
        return cached.Source == source && cached.Plan.Exact ? cached.Plan.Required : null;
    }

    static string TryLiteralReplace(string input, JsRegExp regex, string template) =>
        regex.Flags == "g" ? TryLiteralReplace(input, regex.Pattern, regex.Engine, template) : null;

    internal static string TryLiteralReplace(string input, string source, Regex engine, string template)
    {
        if (template is null || template.Contains('$') || engine.MatchTimeout != Regex.InfiniteMatchTimeout ||
            (engine.Options & RegexOptions.IgnoreCase) != 0)
            return null;
        var cached = literalReplacePlans.TryGetValue(engine, out var entry) ? entry : CacheLiteralReplacePlan(engine, source);
        if (cached.Source != source) return null;
        var plan = cached.Plan;
        if (plan.Required is null) return null;
        if (plan.TakesPriority is null)
            return input.Replace(plan.Required, template, StringComparison.Ordinal);

        int match = input.IndexOf(plan.Required, StringComparison.Ordinal);
        if (match < 0) return input;
        var output = new StringBuilder(input.Length);
        int cursor = 0;
        do
        {
            output.Append(input, cursor, match - cursor).Append(template);
            cursor = match + (input.AsSpan(match).StartsWith(plan.TakesPriority, StringComparison.Ordinal)
                ? plan.TakesPriority.Length : plan.Required.Length);
            match = input.IndexOf(plan.Required, cursor, StringComparison.Ordinal);
        } while (match >= 0);
        return output.Append(input, cursor, input.Length - cursor).ToString();
    }
}

