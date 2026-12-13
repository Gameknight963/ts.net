using System;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

public static partial class Js
{
    sealed record LiteralSplitPlan(string Source, string Shorter, string Longer);
    static readonly ConditionalWeakTable<Regex, LiteralSplitPlan> literalSplitPlans = new();

    static LiteralSplitPlan ParseLiteralSplitPlan(string source)
    {
        if (source.Length is >= 5 and <= 128 && source[0] == '(' && source[^1] == ')')
        {
            var body = source.AsSpan(1, source.Length - 2);
            int offset = 0;
            string first = ReadLiteralRegExpArm(body, ref offset);
            if (first is { Length: <= 2 } && offset < body.Length)
            {
                offset++;
                string second = ReadLiteralRegExpArm(body, ref offset);
                if (second != null && offset == body.Length)
                {
                    (string shorter, string longer) = first.Length == 1 ? (first, second) : (second, first);
                    if (shorter.Length == 1 && longer.Length == 2 && longer[1] == shorter[0] && longer[0] != shorter[0])
                        return new(source, shorter, longer);
                }
            }
        }
        return new(source, null, null);
    }

    static LiteralSplitPlan CacheLiteralSplitPlan(Regex engine, string source) =>
        literalSplitPlans.GetValue(engine, _ => ParseLiteralSplitPlan(source));

    static bool TrySplitLiteralCapture(string text, Regex engine, string source, uint limit, TypedStringArray result)
    {
        if ((engine.Options & RegexOptions.IgnoreCase) != 0) return false;
        var plan = literalSplitPlans.TryGetValue(engine, out var cached) ? cached : CacheLiteralSplitPlan(engine, source);
        if (plan.Source != source || plan.Shorter == null) return false;
        SplitLiteralCapture(text, plan.Shorter, plan.Longer, limit, result);
        return true;
    }

    static void SplitLiteralCapture(string text, string shorter, string longer, uint limit, TypedStringArray result)
    {
        int copied = 0;
        while (true)
        {
            // Both alternatives end at the next occurrence of the shorter one.
            // The longer one wins only if its first character is still unconsumed.
            int offset = text.AsSpan(copied).IndexOf(shorter[0]);
            if (offset < 0) break;
            int start = copied + offset;
            string delimiter = shorter;
            if (offset != 0 && text[start - 1] == longer[0])
            {
                start--;
                delimiter = longer;
            }
            TypedStringArray.Push(result, text.Substring(copied, start - copied));
            if (--limit == 0) return;
            TypedStringArray.Push(result, delimiter);
            if (--limit == 0) return;
            copied = start + delimiter.Length;
        }
        TypedStringArray.Push(result, text[copied..]);
    }
}
