using System;
using System.Threading;

sealed class NumericRecordSumPlan(object layout, int[] indices, ulong mask)
{
    internal readonly object Layout = layout;
    internal readonly int[] Indices = indices;
    internal readonly ulong Mask = mask;
}

// Generated sites own private field-name constants, never JavaScript arrays.
public sealed class JsNumericRecordSumSite
{
    internal readonly object[] Names;
    internal NumericRecordSumPlan Plan;
    public JsNumericRecordSumSite(object[] names) => Names = (object[])names.Clone();
}

public static partial class Js
{
    static NumericRecordSumPlan NumericSumPlan(JsNumericRecordSumSite site, JsonNumericRecord first)
    {
        var plan = Volatile.Read(ref site.Plan);
        object layout = first.NumericReadLayout;
        if (plan != null && ReferenceEquals(plan.Layout, layout)) return plan;
        int[] indices = null;
        ulong mask = 0;
        if (site.Names.Length is > 0 and <= 32)
        {
            indices = new int[site.Names.Length];
            for (int i = 0; i < indices.Length; i++)
            {
                int index = site.Names[i] is string key ? Array.IndexOf(first.JsonNames, key) : -1;
                if (index < 0 || first.JsonReferenceField(index)) { indices = null; break; }
                indices[i] = index;
                mask |= 3ul << (index * 2);
            }
        }
        plan = new(layout, indices, mask);
        Volatile.Write(ref site.Plan, plan);
        return plan;
    }

    // Only emitted for complete pure reductions. A failed first pass has read
    // numeric own fields without user code, so the ordinary method can restart.
    public static double? TryNumericRecordSum(JsNumericRecordSumSite site, object receiver, int count, int passes)
    {
        if (receiver is not JsArray array || passes < 1) return null;
        object[] buffer = array.ClassElementStorage();
        if (buffer == null) return null;
        if (count < 0) count = (int)array.Length();
        if (count < 32 || count > array.Length() || buffer[0] is not JsonNumericRecord first) return null;
        var plan = NumericSumPlan(site, first);
        int[] fields = plan.Indices;
        if (fields == null) return null;
        double total = 0;
        for (int i = 0; i < count; i++)
        {
            if (buffer[i] is not JsonNumericRecord row || !ReferenceEquals(row.NumericReadLayout, plan.Layout) ||
                !row.HasDefinedClassFields(plan.Mask)) return null;
            double[] values = row.NumericReadValues;
            double sum = values[fields[0]];
            for (int field = 1; field < fields.Length; field++) sum += values[fields[field]];
            total += sum;
        }
        // No callbacks or writes occur between these reads and the guards.
        for (int pass = 1; pass < passes; pass++)
            for (int i = 0; i < count; i++)
            {
                double[] values = ((JsonNumericRecord)buffer[i]).NumericReadValues;
                double sum = values[fields[0]];
                for (int field = 1; field < fields.Length; field++) sum += values[fields[field]];
                total += sum;
            }
        return total;
    }
}
