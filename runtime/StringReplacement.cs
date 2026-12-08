using System;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

public static partial class Js
{
    static void AppendReplacement(StringBuilder result, string template, string text, int position, int matchLength,
        Match captures = null, string[] names = null, int[] indices = null, int[][] duplicateIndices = null)
    {
        int literal = 0;
        for (int index = 0; index + 1 < template.Length; index++)
        {
            if (template[index] != '$') continue;
            char token = template[index + 1];
            if (names is { Length: > 0 } && token == '<')
            {
                int end = template.IndexOf('>', index + 2);
                if (end >= 0)
                {
                    result.Append(template, literal, index - literal);
                    string name = template[(index + 2)..end];
                    int captureIndex = Array.IndexOf(names, name);
                    if (captureIndex >= 0)
                        result.Append(RegExpCaptureText(text, captures.Groups[RegExpNamedCaptureNumber(captures, captureIndex, indices, duplicateIndices)]));
                    index = end; literal = end + 1; continue;
                }
            }
            if (captures != null && token >= '0' && token <= '9')
            {
                int capture = token - '0', digits = 1;
                if (index + 2 < template.Length && template[index + 2] >= '0' && template[index + 2] <= '9')
                {
                    int pair = capture * 10 + template[index + 2] - '0';
                    if (pair > 0 && pair < captures.Groups.Count) { capture = pair; digits = 2; }
                }
                if (capture > 0 && capture < captures.Groups.Count)
                {
                    result.Append(template, literal, index - literal);
                    result.Append(RegExpCaptureText(text, captures.Groups[capture]));
                    index += digits; literal = index + 1; continue;
                }
            }
            if (token != '$' && token != '&' && token != '`' && token != '\'') continue;
            result.Append(template, literal, index - literal);
            switch (token)
            {
                case '$': result.Append('$'); break;
                case '&': result.Append(text, position, matchLength); break;
                case '`': result.Append(text, 0, position); break;
                case '\'': result.Append(text, position + matchLength, text.Length - position - matchLength); break;
            }
            index++; literal = index + 1;
        }
        result.Append(template, literal, template.Length - literal);
    }

    internal struct RegExpReplacementMatches(Regex engine, string text, string input, double lastIndex, bool global, bool sticky, bool unicode)
    {
        int position = RegExpMatchStart(text, lastIndex, sticky, unicode);

        internal Match Next()
        {
            if (position < 0 || position > text.Length) return null;
            var match = engine.Match(input, position);
            if (!match.Success || sticky && match.Index != position) return null;
            position = !global ? -1 : match.Length == 0 ? RegExpAdvanceIndex(text, match.Index, unicode) : match.Index + match.Length;
            return match;
        }
    }

    internal static void AppendRegExpReplacement(StringBuilder result, string template, string text, Match match,
        int copied, string[] names, int[] indices, int[][] duplicateIndices)
    {
        result.Append(text, copied, match.Index - copied);
        AppendReplacement(result, template, text, match.Index, match.Length, match, names, indices, duplicateIndices);
    }
    static object ReplaceRegExp(string text, JsRegExp regex, object replacement, bool all)
    {
        var function = replacement as JsFunction;
        string template = function == null ? StringValue(replacement) : null;
        string flags = StringValue(regex.Get("flags"));
        bool global = flags.Contains('g'), sticky = regex.Flags.Contains('y');
        if (all && !global) throw new InvalidOperationException("replaceAll requires a global regular expression");
        if (!HasBuiltinRegExpExec(regex) || flags != regex.Flags) return ReplaceCustomRegExp(text, regex, function, template, flags);
        if (global) regex.LastIndex = 0d;
        if (TryLiteralReplace(text, regex, template) is string replaced)
        {
            regex.LastIndex = 0d;
            return replaced;
        }
        double start = Number(regex.LastIndex);
        string matchingText = RegExpInput(regex, text);
        var matches = new List<Match>();
        var scan = new RegExpReplacementMatches(regex.Engine, text, matchingText, start, global, sticky,
            regex.Flags.Contains('u') || regex.Flags.Contains('v'));
        while (scan.Next() is { } match)
        {
            matches.Add(match);
            if (sticky || global) regex.LastIndex = (double)(match.Index + match.Length);
        }
        if (global || sticky && matches.Count == 0) regex.LastIndex = 0d;
        if (matches.Count == 0) return text;
        var result = new StringBuilder(text.Length); int copied = 0;
        foreach (Match match in matches)
        {
            if (function != null)
            {
                result.Append(text, copied, match.Index - copied);
                var args = new object[match.Groups.Count + 2 + (regex.NamedGroups.Length == 0 ? 0 : 1)];
                for (int i = 0; i < match.Groups.Count; i++) args[i] = match.Groups[i].Success ? RegExpCaptureText(text, match.Groups[i]) : Undefined;
                args[match.Groups.Count] = (double)match.Index; args[match.Groups.Count + 1] = text;
                if (regex.NamedGroups.Length != 0) args[^1] = RegExpNamedGroups(regex, match, text: text);
                result.Append(StringValue(function.InvokeWithReceiver(Undefined, args)));
            }
            else AppendRegExpReplacement(result, template, text, match, copied,
                regex.NamedGroups, regex.NamedCaptureIndices, regex.DuplicateCaptureIndices);
            copied = match.Index + match.Length;
        }
        result.Append(text, copied, text.Length - copied); return result.ToString();
    }
    public static string MlirReplaceText(string text, string search, string replacement) =>
        ReplaceString(text, search, replacement, null, all: false);

    static string ReplaceString(string text, string search, string template, JsFunction function, bool all)
    {
        int position = text.IndexOf(search, StringComparison.Ordinal);
        if (position < 0) return text;
        var result = new StringBuilder(text.Length);
        int copied = 0;
        while (true)
        {
            result.Append(text, copied, position - copied);
            if (function != null)
                result.Append(StringValue(function.InvokeWithReceiver(Undefined, new object[] { search, (double)position, text })));
            else AppendReplacement(result, template, text, position, search.Length);
            copied = position + search.Length;
            if (!all || search.Length == 0 && position == text.Length) break;
            position = text.IndexOf(search, position + Math.Max(search.Length, 1), StringComparison.Ordinal);
            if (position < 0) break;
        }
        result.Append(text, copied, text.Length - copied);
        return result.ToString();
    }

    sealed class StringReplacementFunction(bool all) : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("String method requires a receiver")), null, all ? "replaceAll" : "replace", 2)
    {
        public override object InvokeWithReceiver(object receiver, object[] arguments)
        {
            object searchValue = FunctionArgument(arguments, 0);
            if (IsNullish(receiver)) throw new InvalidOperationException("String method requires a receiver");
            if (all) RequireGlobalRegExp(searchValue, "replaceAll");
            if (TryStringProtocol(receiver, searchValue, ReplaceSymbol, FunctionArgument(arguments, 1), true, out var custom)) return custom;
            string text = AtString(receiver);
            string search = StringValue(searchValue);
            object replacement = FunctionArgument(arguments, 1);
            var function = replacement as JsFunction;
            // Replacement conversion is observable even when no match exists.
            string template = function == null ? StringValue(replacement) : null;
            return ReplaceString(text, search, template, function, all);
        }
    }
}
