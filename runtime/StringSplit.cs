using System;
using System.Text.RegularExpressions;

public static partial class Js
{
    static object SplitRegExpProtocol(string text, TsObject regex, object limitValue)
    {
        JsFunction species = RegExpSpeciesConstructor(regex);
        string flags = StringValue(regex.Get("flags"));
        bool unicode = flags.Contains('u') || flags.Contains('v');
        string stickyFlags = flags.Contains('y') ? flags : flags + "y";
        TsObject splitter;
        if ((species == null || ReferenceEquals(species, RuntimeNamespaces.RegExp)) && regex is JsRegExp original && flags == original.Flags)
        {
            bool recognized = IsRegExpValue(regex);
            splitter = flags == original.Flags ? new JsRegExp(original.Pattern, stickyFlags, original.Engine, original.NamedGroups) : CreateRegExp(regex, stickyFlags, recognized);
        }
        else splitter = species == null ? CreateRegExp(regex, stickyFlags)
            : species.Construct(new object[] { regex, stickyFlags }) as TsObject ?? throw new InvalidOperationException("RegExp species returned a primitive");
        uint limit = IsUndefined(limitValue) ? uint.MaxValue : unchecked((uint)ToInt32(Number(limitValue)));
        if (splitter is JsRegExp native && native.Flags.Contains('y') && HasBuiltinRegExpExec(native)) return SplitRegExp(text, native, limit);
        var result = new JsArray(0);
        if (limit == 0) return result;
        if (text.Length == 0)
        {
            if (ExecuteRegExp(splitter, text) == null) result.Append(text);
            return result;
        }
        int copied = 0, search = 0;
        while (search < text.Length)
        {
            splitter.Set("lastIndex", (double)search);
            TsObject match = ExecuteRegExp(splitter, text);
            if (match != null)
            {
                double position = Number(splitter.Get("lastIndex"));
                int end = double.IsNaN(position) || position <= 0 ? 0 : (int)Math.Min(Math.Floor(position), text.Length);
                if (end != copied)
                {
                    result.Append(text.Substring(copied, search - copied));
                    if (result.Length() == limit) return result;
                    copied = end;
                    long length = IndexedLength(match);
                    for (long index = 1; index < length; index++)
                    {
                        result.Append(IndexedValue(match, index));
                        if (result.Length() == limit) return result;
                    }
                    search = copied;
                    continue;
                }
            }
            search += unicode && search < text.Length - 1 && char.IsHighSurrogate(text[search]) && char.IsLowSurrogate(text[search + 1]) ? 2 : 1;
        }
        result.Append(text.Substring(copied));
        return result;
    }
    static object SplitRegExp(string text, JsRegExp regex, uint limit)
    {
        var result = new JsArray(0);
        SplitRegExpInto(text, regex.Engine, regex.FoldInput, regex.Flags.Contains('u') || regex.Flags.Contains('v'),
            limit, new GeneralSplitOutput(result));
        return result;
    }

    internal static TypedStringArray SplitTypedRegExp(string text, Regex engine, bool foldInput, bool unicode, double? limit,
        string wholeMatchPattern = null)
    {
        var result = TypedStringArray.Create(0);
        uint count = limit.HasValue ? unchecked((uint)ToInt32(limit.Value)) : uint.MaxValue;
        if (wholeMatchPattern != null && !foldInput && !unicode && count != 0 && text.Length != 0 &&
            engine.MatchTimeout == Regex.InfiniteMatchTimeout)
        {
            if (!TrySplitLiteralCapture(text, engine, wholeMatchPattern, count, result))
                SplitWholeMatchCapture(text, engine, count, result);
        }
        else
            SplitRegExpInto(text, engine, foldInput, unicode, count, new TypedSplitOutput(result));
        return result;
    }

    static void SplitWholeMatchCapture(string text, Regex engine, uint limit, TypedStringArray result)
    {
        int copied = 0;
        var matches = engine.EnumerateMatches(text.AsSpan());
        while (matches.MoveNext())
        {
            var match = matches.Current;
            if (match.Index == text.Length) break;
            int end = match.Index + match.Length;
            if (end != copied)
            {
                TypedStringArray.Push(result, text.Substring(copied, match.Index - copied));
                if (--limit == 0) return;
                TypedStringArray.Push(result, text.Substring(match.Index, match.Length));
                if (--limit == 0) return;
                copied = end;
            }
            if (end == text.Length) break;
            if (match.Length == 0)
            {
                // The ordinary splitter starts a new search after skipping
                // an empty match at the current boundary.
                if (end == text.Length - 1) break;
                matches = engine.EnumerateMatches(text.AsSpan(), end + 1);
            }
        }
        TypedStringArray.Push(result, text.Substring(copied));
    }

    interface IRegExpSplitOutput { void Append(string value); }

    readonly struct GeneralSplitOutput(JsArray array) : IRegExpSplitOutput
    {
        public void Append(string value) => array.Append(value ?? Undefined);
    }

    readonly struct TypedSplitOutput(TypedStringArray array) : IRegExpSplitOutput
    {
        public void Append(string value) => TypedStringArray.Push(array, value);
    }

    static void SplitRegExpInto<TOutput>(string text, Regex engine, bool foldInput, bool unicode, uint limit, TOutput output)
        where TOutput : struct, IRegExpSplitOutput
    {
        if (limit == 0) return;
        string matchingText = foldInput ? FoldRegExpInput(text) : text;
        if (text.Length == 0)
        {
            if (!engine.IsMatch(matchingText)) output.Append(text);
            return;
        }
        int copied = 0, search = 0;
        while (search < text.Length)
        {
            var match = engine.Match(matchingText, search);
            if (!match.Success || match.Index == text.Length) break;
            int end = match.Index + match.Length;
            if (end == copied)
            {
                search = RegExpAdvanceIndex(text, match.Index, unicode);
                continue;
            }
            output.Append(text.Substring(copied, match.Index - copied));
            if (--limit == 0) return;
            for (int group = 1; group < match.Groups.Count; group++)
            {
                output.Append(match.Groups[group].Success ? RegExpCaptureText(text, match.Groups[group]) : null);
                if (--limit == 0) return;
            }
            copied = end; search = end;
        }
        output.Append(text.Substring(copied));
    }
    sealed class StringSplitFunction() : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("String method requires a receiver")), null, "split", 2)
    {
        public override object InvokeWithReceiver(object receiver, object[] arguments)
        {
            object separator = FunctionArgument(arguments, 0), limitValue = FunctionArgument(arguments, 1);
            if (TryStringProtocol(receiver, separator, SplitSymbol, limitValue, true, out var custom)) return custom;
            string text = AtString(receiver);
            uint limit = IsUndefined(limitValue) ? uint.MaxValue : unchecked((uint)ToInt32(Number(limitValue)));
            string pattern = StringValue(separator);
            if (limit is > 0 and <= 16 && !IsUndefined(separator) && pattern.Length != 0)
            {
                var items = new object[(int)limit];
                int count = 0, copied = 0;
                while (count < items.Length)
                {
                    int match = pattern.Length == 1 ? text.IndexOf(pattern[0], copied)
                        : text.IndexOf(pattern, copied, StringComparison.Ordinal);
                    if (match < 0) { items[count++] = text.Substring(copied); break; }
                    items[count++] = text.Substring(copied, match - copied);
                    copied = match + pattern.Length;
                }
                var limited = new JsArray(items);
                if (count != items.Length) limited.SetLength(count);
                return limited;
            }
            var result = new JsArray(0);
            if (limit == 0) return result;
            if (IsUndefined(separator)) { result.Append(text); return result; }
            if (pattern.Length == 0)
            {
                uint length = Math.Min(limit, (uint)text.Length);
                for (int index = 0; index < length; index++) result.Append(Iteration.CodeUnit(text[index]));
                return result;
            }
            int start = 0;
            while (true)
            {
                int match = text.IndexOf(pattern, start, StringComparison.Ordinal);
                if (match < 0) break;
                result.Append(text.Substring(start, match - start));
                if (result.Length() == limit) return result;
                start = match + pattern.Length;
            }
            result.Append(text.Substring(start)); return result;
        }
    }
}
