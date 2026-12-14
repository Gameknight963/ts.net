using System;
using System.Runtime.CompilerServices;
using System.Text;

public sealed class TypedStringArray
{
    ReferenceArrayStorage<string> storage;

    TypedStringArray(uint length)
    {
        storage = new(length);
    }

    TypedStringArray(ArrayStorage<string, MissingReference<string>> elements)
    {
        storage.Elements = elements;
    }

    public static TypedStringArray Create(double? length) =>
        new(length is double size ? JsArray.CheckedLength(size) : 1);

    internal static TypedStringArray FromDense(string[] elements) =>
        new(new ArrayStorage<string, MissingReference<string>>(elements));

    public static TypedStringArray Missing() => null;

    public static bool IsMissing(TypedStringArray array) => array == null;

    public static TypedStringArray SpreadText(string text)
    {
        Js.RequireIterableValue(text != null);
        int count = 0;
        for (int offset = 0; offset < text.Length; offset += Iteration.Step(text, offset)) count++;
        var elements = new string[count];
        int cursor = 0;
        for (int i = 0; i < elements.Length; i++)
        {
            int step = Iteration.Step(text, cursor);
            elements[i] = step == 1 ? Iteration.CodeUnit(text[cursor]) : text.Substring(cursor, step);
            cursor += step;
        }
        return FromDense(elements);
    }

    public static TypedStringArray Split(string text, string separator, double? limit)
    {
        uint count = limit.HasValue ? unchecked((uint)Js.ToInt32(limit.Value)) : uint.MaxValue;
        if (count == 0) return new(0);
        if (separator == null) return new(new ArrayStorage<string, MissingReference<string>>([text]));
        if (separator.Length == 0)
        {
            var units = new string[(int)Math.Min(count, (uint)text.Length)];
            for (int index = 0; index < units.Length; index++) units[index] = Iteration.CodeUnit(text[index]);
            return new(new ArrayStorage<string, MissingReference<string>>(units));
        }
        if (count == uint.MaxValue)
            return new(new ArrayStorage<string, MissingReference<string>>(text.Split(separator, StringSplitOptions.None)));

        var result = new TypedStringArray(0);
        int start = 0;
        while (result.storage.Elements.Length < count)
        {
            int match = separator.Length == 1 ? text.IndexOf(separator[0], start) :
                text.IndexOf(separator, start, StringComparison.Ordinal);
            if (match < 0)
            {
                Push(result, text[start..]);
                break;
            }
            Push(result, text.Substring(start, match - start));
            start = match + separator.Length;
        }
        return result;
    }

    public static TypedStringArray Slice(TypedStringArray array, double? start, double? end)
    {
        ref var elements = ref array.storage.Elements;
        uint first = JsArray.SliceBound(start.GetValueOrDefault(), elements.Length);
        uint last = end.HasValue ? JsArray.SliceBound(end.Value, elements.Length) : elements.Length;
        return new(elements.Slice(first, last > first ? last - first : 0));
    }

    public static string At(TypedStringArray array, double? index)
    {
        ref var elements = ref array.storage.Elements;
        double position = Js.AtIndex(index.GetValueOrDefault(), elements.Length);
        return position >= 0 && position < elements.Length ? elements.Get((uint)position) : null;
    }

    readonly struct StringMatch(string value) : IArrayMatch<string>
    {
        public bool Matches(string candidate) => candidate == value;
    }

    public static bool Includes(TypedStringArray array, string value, double? fromIndex)
    {
        ref var elements = ref array.storage.Elements;
        var start = JsArray.SliceBound(fromIndex.GetValueOrDefault(), elements.Length);
        var match = new StringMatch(value);
        return elements.Find(start, elements.Length, ref match) >= 0;
    }

    public static string Shift(TypedStringArray array) => array.storage.Elements.ShiftFirst();

    public static TypedStringArray SpliceTail(TypedStringArray array, double? start, bool hasStart)
    {
        ref var elements = ref array.storage.Elements;
        uint first = hasStart ? JsArray.SliceBound(start.GetValueOrDefault(), elements.Length) : elements.Length;
        var removed = new TypedStringArray(elements.Slice(first, elements.Length - first));
        elements.Resize(first);
        return removed;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TypedStringArray RequireReceiver(TypedStringArray array, string name)
    {
        Js.RequirePropertyReceiver(array != null, name);
        return array;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TypedStringArray RequireIndexReceiver(TypedStringArray array, double? key)
    {
        if (array == null)
            Js.RequirePropertyReceiver(false, key is double number ? Js.MlirNumberText(number) : "undefined");
        return array;
    }

    public static TypedStringArray RequireIterable(TypedStringArray array) =>
        array ?? throw Js.MakeThrown(new JsCaughtError("TypeError", "Value is not iterable"));

    public static double Length(TypedStringArray array) => array.storage.Elements.Length;

    public static void SetLength(TypedStringArray array, double length)
    {
        Js.RequireFieldReceiver(array != null, "length");
        array.storage.Elements.Resize(JsArray.CheckedLength(length));
    }

    // The IL int32 transports the full unsigned array index or length.
    public static int IterationLength(TypedStringArray array) => unchecked((int)array.storage.Elements.Length);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string ReadIterationElement(TypedStringArray array, int index) =>
        array.storage.Elements.Get(unchecked((uint)index));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WriteIterationElement(TypedStringArray array, int index, string value) =>
        array.storage.Elements.Set(unchecked((uint)index), value);

    public static string Join(TypedStringArray array, string separator)
    {
        ref var elements = ref array.storage.Elements;
        uint length = elements.Length;
        if (length <= elements.Dense.Length)
            return string.Join(separator, elements.Dense, 0, (int)length);
        if ((long)(length - 1) * separator.Length > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(separator), "String is too long");

        var result = new StringBuilder();
        for (uint index = 0; index < length; index++)
        {
            if (index != 0) result.Append(separator);
            result.Append(elements.Get(index));
        }
        return result.ToString();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string Read(TypedStringArray array, double? key) => array.storage.Read(key);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string ReadAt(TypedStringArray array, int key) => array.storage.ReadAt(key);

    public static void Write(TypedStringArray array, double? key, string value) => array.storage.Write(key, value);

    public static double Push(TypedStringArray array, string value)
    {
        ref var elements = ref array.storage.Elements;
        uint index = elements.Length;
        if (index != uint.MaxValue)
        {
            if (index == 0 && elements.Dense.Length == 0) elements.Reserve(4);
            elements.Set(index, value);
            return elements.Length;
        }
        Write(array, index, value);
        throw new InvalidOperationException("Invalid array length");
    }

    public static string Pop(TypedStringArray array)
    {
        ref var elements = ref array.storage.Elements;
        if (elements.Length == 0) return null;
        uint index = elements.Length - 1;
        string value = elements.Get(index);
        elements.Remove(index);
        elements.Length = index;
        return value;
    }

    public static bool TryAppendRange(TypedStringArray destination, TypedStringArray source, double start, double end) =>
        TryAppendRange(destination, source, start, end, omitEmpty: false);

    public static bool TryAppendNonEmptyRange(TypedStringArray destination, TypedStringArray source, double start, double end) =>
        TryAppendRange(destination, source, start, end, omitEmpty: true);

    static bool TryAppendRange(TypedStringArray destination, TypedStringArray source, double start, double end, bool omitEmpty)
    {
        if (destination == null || source == null || ReferenceEquals(destination, source) ||
            !(start >= 0 && end > start && end <= source.storage.Elements.Length) ||
            start != Math.Truncate(start) || end != Math.Truncate(end)) return false;

        ref var input = ref source.storage.Elements;
        ref var output = ref destination.storage.Elements;
        if (end > input.Dense.Length || output.Length > output.Dense.Length ||
            ReferenceEquals(input.Dense, output.Dense)) return false;
        var items = input.Dense.AsSpan((int)start, (int)(end - start));
        int count = items.Length;
        if (omitEmpty && count > output.Dense.Length - (int)output.Length)
        {
            // Reserve once without allocating space for a mostly empty source.
            count = 0;
            foreach (string item in items)
                if (!string.IsNullOrEmpty(item)) count++;
        }
        long length = (long)output.Length + count;
        if (length > Array.MaxLength) return false;
        if (length > output.Dense.Length)
            output.Reserve((int)Math.Min(Array.MaxLength, Math.Max(length, Math.Max(4, 2L * output.Dense.Length))));
        int position = (int)output.Length;
        if (omitEmpty)
        {
            var dense = output.Dense;
            foreach (string item in items)
                if (!string.IsNullOrEmpty(item)) dense[position++] = item;
            output.Length = (uint)position;
        }
        else
        {
            items.CopyTo(output.Dense.AsSpan(position));
            output.Length = (uint)length;
        }
        return true;
    }
}
