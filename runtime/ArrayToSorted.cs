using System;
using System.Collections.Generic;
using System.Globalization;

public static partial class Js
{
    static double CompareSortedElements(object left, object right, JsFunction comparator, bool numericComparator)
    {
        if (IsUndefined(left)) return IsUndefined(right) ? 0 : 1;
        if (IsUndefined(right)) return -1;
        if (comparator != null)
        {
            double result = numericComparator && left is double numericLeft && right is double numericRight
                ? NumberValue(comparator.InvokeNumber2(numericLeft, numericRight))
                : Number(comparator.InvokeWithReceiver(Undefined, new[] { left, right }));
            return double.IsNaN(result) ? 0 : result;
        }
        string first = StringValue(left), second = StringValue(right);
        return string.CompareOrdinal(first, second);
    }
    // Merging keeps equal elements in their original order and lets callback
    // exceptions propagate without the exception wrapping of Array.Sort.
    static void StableSort(object[] values, object[] scratch, int first, int end, JsFunction comparator)
    {
        // Reuse the compiler's proof that the receiver and arguments cannot be observed.
        bool numericComparator = comparator != null && comparator.SupportsArrayNumber() && comparator.SupportsNumberResult();
        StableSort(values, scratch, first, end, new JsSortComparison(comparator, numericComparator));
    }

    public static void MlirStableSortRecords<T>(List<T> records, Func<T, T, double?> comparator)
    {
        if (records.Count < 2) return;
        var values = records.ToArray();
        StableSort(values, new T[values.Length], 0, values.Length, new RecordSortComparison<T>(comparator));
        for (int i = 0; i < values.Length; i++) records[i] = values[i];
    }

    interface ISortComparison<T>
    {
        double Compare(T left, T right);
    }

    readonly struct JsSortComparison(JsFunction comparator, bool numericComparator) : ISortComparison<object>
    {
        public double Compare(object left, object right) => CompareSortedElements(left, right, comparator, numericComparator);
    }

    readonly struct RecordSortComparison<T>(Func<T, T, double?> comparator) : ISortComparison<T>
    {
        public double Compare(T left, T right)
        {
            double result = comparator(left, right).GetValueOrDefault();
            return double.IsNaN(result) ? 0 : result;
        }
    }

    static void StableSort<T, TComparison>(T[] values, T[] scratch, int first, int end, TComparison comparison)
        where TComparison : struct, ISortComparison<T>
    {
        if (end - first < 2) return;
        int middle = first + (end - first) / 2;
        StableSort(values, scratch, first, middle, comparison);
        StableSort(values, scratch, middle, end, comparison);
        int left = first, right = middle, output = first;
        while (left < middle && right < end)
            scratch[output++] = comparison.Compare(values[left], values[right]) <= 0 ? values[left++] : values[right++];
        while (left < middle) scratch[output++] = values[left++];
        while (right < end) scratch[output++] = values[right++];
        Array.Copy(scratch, first, values, first, end - first);
    }
    sealed class ArrayToSortedFunction(bool mutate = false) : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("Array method requires a receiver")), null, mutate ? "sort" : "toSorted", 1)
    {
        public override object InvokeWithReceiver(object receiver, object[] arguments)
        {
            object argument = FunctionArgument(arguments, 0);
            if (!IsUndefined(argument) && argument is not JsFunction) throw new InvalidOperationException("Array comparator is not callable");
            var source = ToObject(receiver);
            long length = IndexedLength(source);
            if (length > Array.MaxLength) throw new ArgumentOutOfRangeException(nameof(receiver), "Array is too large to sort");
            var values = new object[(int)length];
            int count = 0;
            for (int i = 0; i < values.Length; i++)
            {
                if (!mutate) values[count++] = IndexedValue(source, i);
                else if (TryIndexedValue(source, i, out object value)) values[count++] = value;
            }
            if (count > 1) StableSort(values, new object[count], 0, count, argument as JsFunction);
            if (!mutate) return new JsArray(values);
            for (int i = 0; i < count; i++) source.SetWithReceiver(i.ToString(CultureInfo.InvariantCulture), values[i], source);
            for (long i = count; i < length; i++)
                if (!source.DeleteOwn(i.ToString(CultureInfo.InvariantCulture))) throw new InvalidOperationException("Cannot delete array-like property");
            return source;
        }
    }
}
