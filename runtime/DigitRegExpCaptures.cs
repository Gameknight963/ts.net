using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

public static partial class Js
{
    internal sealed class DigitRegExpCaptures
    {
        static readonly DigitRegExpCaptures unsupported = new([], "");
        readonly record struct Capture(string Separator, bool Optional);
        readonly Capture[] captures;
        readonly string suffix;

        DigitRegExpCaptures(Capture[] captures, string suffix)
        {
            this.captures = captures;
            this.suffix = suffix;
        }

        internal static DigitRegExpCaptures Parse(string pattern, Regex engine)
        {
            if (engine.Options != PlainRegExpOptions) return unsupported;
            var captures = new List<Capture>();
            int offset = 0;
            string suffix;
            while (true)
            {
                string separator = ReadSeparator();
                if (separator == null) return unsupported;
                if (offset == pattern.Length)
                {
                    suffix = separator;
                    break;
                }

                bool optional = Take("(?:");
                if (optional)
                {
                    if (separator.Length != 0) return unsupported;
                    separator = ReadSeparator();
                    if (string.IsNullOrEmpty(separator)) return unsupported;
                }
                if (!Take(@"(\d+)") && !Take("([0-9]+)")) return unsupported;
                if (optional && !Take(")?")) return unsupported;
                if ((captures.Count != 0 || optional) &&
                    (separator.Length == 0 || char.IsAsciiDigit(separator[0]))) return unsupported;
                captures.Add(new(separator, optional));
            }

            if (captures.Count == 0 || suffix.Length != 0 && char.IsAsciiDigit(suffix[0])) return unsupported;
            bool required = false;
            for (int index = 0; index < captures.Count; index++)
            {
                var capture = captures[index];
                if (!capture.Optional)
                {
                    required = true;
                    continue;
                }
                bool last = index == captures.Count - 1;
                string next = last ? suffix : captures[index + 1].Separator;
                // The next required separator must distinguish absence of this capture.
                if (!last && captures[index + 1].Optional ||
                    next.Length != 0 && next[0] == capture.Separator[0]) return unsupported;
            }
            return required ? new(captures.ToArray(), suffix) : unsupported;

            string ReadSeparator() => offset == pattern.Length || pattern[offset] == '(' ? "" :
                ReadLiteralRegExpArm(pattern.AsSpan(), ref offset, stopAtGroup: true);

            bool Take(string token)
            {
                if (!pattern.AsSpan(offset).StartsWith(token, StringComparison.Ordinal)) return false;
                offset += token.Length;
                return true;
            }
        }

        internal bool TryFirstMatch(string input, Regex engine, out TypedRegExpMatch result)
        {
            result = default;
            if (captures.Length == 0) return false;
            var matches = engine.EnumerateMatches(input.AsSpan());
            if (!matches.MoveNext()) return true;
            var match = matches.Current;
            if (match.Length == 0) return false;

            var remaining = input.AsSpan(match.Index, match.Length);
            var ranges = new Range[captures.Length + 1];
            ranges[0] = new(match.Index, match.Index + match.Length);
            int offset = match.Index;
            for (int index = 0; index < captures.Length; index++)
            {
                var capture = captures[index];
                if (!remaining.StartsWith(capture.Separator, StringComparison.Ordinal))
                {
                    if (capture.Optional) continue;
                    return false;
                }
                offset += capture.Separator.Length;
                remaining = remaining[capture.Separator.Length..];
                int length = 0;
                while (length < remaining.Length && char.IsAsciiDigit(remaining[length])) length++;
                if (length == 0) return false;
                ranges[index + 1] = new(offset, offset + length);
                offset += length;
                remaining = remaining[length..];
            }
            if (!remaining.SequenceEqual(suffix)) return false;
            result = new(input, ranges);
            return true;
        }
    }
}
