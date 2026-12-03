using System;

public abstract partial class JsNumericClassInstance
{
    // Opt in only for layouts whose reference slots accept all strings.
    protected virtual bool SupportsDirectStringFieldWrite() => false;

    internal static double? SumStringLengths(object source, string key, double initial)
    {
        if (source is not JsArray array || array.ClassElementStorage() is not { } buffer) return null;
        int count = (int)array.Length();
        if (count == 0) return initial;
        if (buffer[0] is not JsNumericClassInstance first || first.ClassLayoutToken() is not { } layout) return null;
        Type type = first.GetType();
        int field = first.NumericFieldIndex(key);
        if ((uint)field >= 32 || !first.IsReferenceField(field) || first.NumericFieldState(field) != 3) return null;
        for (int i = 0; i < count; i++) {
            if (buffer[i] is not JsNumericClassInstance row || row.GetType() != type ||
                !row.MatchesClassLayout(layout) ||
                row.ReadReferenceField(field) is not string value) return null;
            initial += value.Length;
        }
        return initial;
    }

    internal static bool WriteStringFields(object source, string key, string value)
    {
        if (source is not JsArray array || array.ClassElementStorage() is not { } buffer) return false;
        int count = (int)array.Length();
        if (count == 0) return true;
        if (buffer[0] is not JsNumericClassInstance first || first.ClassLayoutToken() is not { } layout ||
            !first.SupportsDirectStringFieldWrite()) return false;
        Type type = first.GetType();
        int field = first.NumericFieldIndex(key);
        if ((uint)field >= 32 || !first.IsReferenceField(field) || first.NumericFieldState(field) != 3) return false;
        // Validate every slot before writing. The source loop can then safely
        // resume from zero if any lookup needs observable property behavior.
        for (int i = 0; i < count; i++) {
            if (buffer[i] is not JsNumericClassInstance row || row.GetType() != type ||
                !row.MatchesClassLayout(layout)) return false;
        }
        for (int i = 0; i < count; i++) ((JsNumericClassInstance)buffer[i]).TryWriteReferenceField(field, value);
        return true;
    }
}

public static partial class Js
{
    public static double? TrySumClassStringLengths(object source, string key, double? initial)
        => initial is double sum ? JsNumericClassInstance.SumStringLengths(source, key, sum) : null;

    public static bool TryWriteClassStrings(object source, string key, string value)
        => JsNumericClassInstance.WriteStringFields(source, key, value);
}
