using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

public static partial class Js
{
    public static string MlirJsonStringifyString(string value)
    {
        if (value == null) return null;
        var output = new StringBuilder();
        QuoteJson(output, value);
        return output.ToString();
    }

    static class JsonAsciiCharacters
    {
        internal static readonly SearchValues<char> Unescaped = SearchValues.Create(" !#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[]^_`abcdefghijklmnopqrstuvwxyz{|}~");
    }
    static void AppendJsonNumber(StringBuilder output, double value)
    {
        if (value >= int.MinValue && value <= int.MaxValue && value == (int)value)
        {
            output.Append(CultureInfo.InvariantCulture, $"{(int)value}");
            return;
        }
        AppendJsonFloatingNumber(output, value);
    }
    static void AppendJsonFloatingNumber(StringBuilder output, double value)
    {
        if (!double.IsFinite(value)) { output.Append("null"); return; }
        Span<char> buffer = stackalloc char[32];
        value.TryFormat(buffer, out int length, "R", CultureInfo.InvariantCulture);
        ReadOnlySpan<char> raw = buffer[..length];
        int e = raw.IndexOf('E');
        if (e < 0) { output.Append(raw); return; }
        int exponent = int.Parse(raw[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        if (exponent < -6 || exponent >= 21)
        {
            output.Append(raw[..e]).Append('e');
            if (exponent >= 0) output.Append('+');
            exponent.TryFormat(buffer[e..], out int count, provider: CultureInfo.InvariantCulture);
            output.Append(buffer.Slice(e, count));
            return;
        }
        int start = raw[0] == '-' ? 1 : 0;
        if (start != 0) output.Append('-');
        int point = exponent + 1;
        if (point <= 0) output.Append("0.").Append('0', -point);
        int digits = 0;
        for (int i = start; i < e; i++)
        {
            char digit = raw[i];
            if (digit == '.') continue;
            if (point > 0 && digits == point) output.Append('.');
            output.Append(digit); digits++;
        }
        if (point > digits) output.Append('0', point - digits);
    }
    static void QuoteJson(StringBuilder output, string text)
    {
        const string hex = "0123456789abcdef";
        int first = 0;
        if (text.Length >= 32)
        {
            first = text.AsSpan().IndexOfAnyExcept(JsonAsciiCharacters.Unescaped);
            if (first < 0) {output.Append('"').Append(text).Append('"'); return;}
        }
        output.Append('"');
        int start = 0;
        // The scan can return a nonzero start; keep indexing bounds checks out of the loop.
        for (int i = first; (uint)i < (uint)text.Length; i++)
        {
            char ch = text[i];
            if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) { i++; continue; }
            string escape = ch switch { '"' => "\\\"", '\\' => "\\\\", '\b' => "\\b", '\f' => "\\f", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", _ => null };
            if (escape == null && ch >= 32 && !char.IsSurrogate(ch)) continue;
            output.Append(text, start, i - start);
            if (escape != null) output.Append(escape);
            else output.Append("\\u").Append(hex[ch >> 12]).Append(hex[ch >> 8 & 15]).Append(hex[ch >> 4 & 15]).Append(hex[ch & 15]);
            start = i + 1;
        }
        output.Append(text, start, text.Length - start);
        output.Append('"');
    }
    struct JsonWriteFrame
    {
        internal readonly TsObject Value;
        internal readonly bool Array, RepeatedNames, DirectArray;
        internal readonly JsArray Keys;
        internal readonly object[] Names;
        internal readonly long Length;
        internal long Position;
        internal bool Written;
        internal JsonWriteFrame(TsObject value, JsArray propertyList, object[] previousNames)
        {
            Value = value; Array = IsProxyArray(value);
            if (Array)
            {
                DirectArray = value.GetType() == typeof(JsArray) || value is NumberArray or TaggedArray;
                Length = DirectArray ? (long)((JsArray)value).Length() : IndexedLength(value);
            }
            else
            {
                Names = propertyList == null ? value.JsonPropertyNames(previousNames) : null;
                RepeatedNames = Names != null && ReferenceEquals(Names, previousNames);
                if (Names != null) Length = Names.LongLength;
                else { Keys = propertyList ?? StringPropertyKeys(value.OwnKeys()); Length = (long)Keys.Length(); }
            }
        }
    }
    sealed class JsonWriter
    {
        readonly JsFunction replacer;
        readonly JsArray propertyList;
        readonly string gap;
        [ThreadStatic] static StringBuilder cachedOutput;
        StringBuilder output;
        readonly List<JsonWriteFrame> frames = new();
        HashSet<TsObject> active;
        object[] previousNames;
        KeyValuePair<string, string>[] quotedNames;
        object[] scalarNames, scalarValues;
        internal JsonWriter(object replacement, object space)
        {
            replacer = replacement as JsFunction;
            if (replacement is TsObject array && IsProxyArray(array))
            {
                propertyList = new JsArray(0); var seen = new HashSet<string>(StringComparer.Ordinal);
                long length = IndexedLength(array);
                for (long index = 0; index < length; index++)
                {
                    object value = array.Get(index.ToString(CultureInfo.InvariantCulture));
                    if (value is string or double || value is JsBoxedPrimitive boxed && boxed.Value is string or double)
                    { string key = StringValue(value); if (seen.Add(key)) propertyList.Append(key); }
                }
            }
            if (space is JsBoxedPrimitive primitive)
            {
                if (primitive.Value is double) space = Number(space);
                else if (primitive.Value is string) space = StringValue(space);
            }
            gap = space is double number ? new string(' ', double.IsNaN(number) || number <= 0 ? 0 : (int)Math.Min(10, Math.Truncate(number))) : space is string text ? text[..Math.Min(10, text.Length)] : "";
        }
        object Prepare(TsObject holder, string key)
        {
            return Prepare(holder, key, holder.Get(key));
        }
        object Prepare(TsObject holder, string key, object value)
        {
            if (value is TsObject or BigInteger && Get(value, "toJSON") is JsFunction method) value = method.InvokeWithReceiver(value, new object[] { key });
            if (replacer != null) value = replacer.InvokeWithReceiver(holder, new[] { key, value });
            return Unbox(value);
        }
        static object PrepareArrayElement(JsArray holder, long position)
        {
            object value = holder.ElementAt((uint)position);
            if (value is TsObject or BigInteger && Get(value, "toJSON") is JsFunction method)
                value = method.InvokeWithReceiver(value, new object[] { position.ToString(CultureInfo.InvariantCulture) });
            return Unbox(value);
        }
        static object Unbox(object value)
        {
            if (value is JsBoxedPrimitive boxed && boxed.Value is not JsSymbol) value = boxed.Value is double ? Number(value) : boxed.Value is string ? StringValue(value) : boxed.Value;
            return value;
        }
        static bool Omitted(object value) => IsUndefined(value) || value is JsFunction or JsSymbol;
        void WritePropertyName(string key, int position)
        {
            // A slot is filled once, so changing schemas cannot grow this cache.
            bool cacheable = key.Length <= 128 && (uint)position < 16;
            if (cacheable && quotedNames != null && ReferenceEquals(quotedNames[position].Key, key))
            { output.Append(quotedNames[position].Value); return; }
            int start = output.Length;
            QuoteJson(output, key); output.Append(gap.Length != 0 ? ": " : ":");
            if (cacheable)
            {
                quotedNames ??= new KeyValuePair<string, string>[16];
                if (quotedNames[position].Key == null) quotedNames[position] = new(key, output.ToString(start, output.Length - start));
            }
        }
        void Indent(int depth) { for (int i = 0; i < depth; i++) output.Append(gap); }
        // Outside this range the shared writer also normalizes exponent notation.
        static bool JsonPlatformNumbers(ReadOnlySpan<double> numbers)
        {
            foreach (double number in numbers) {
                double magnitude = Math.Abs(number);
                if (number == 0) { if (double.IsNegative(number)) return false; }
                else if (!(magnitude >= 1e-4 && magnitude < 1e15)) return false;
            }
            return true;
        }
        string TryPlatformPackedNumbers(JsArray array)
        {
            if (replacer != null || gap.Length != 0 || array.HasIndexedAccessors) return null;
            double count = array.Length();
            if (count < 256) return null;
            double[] numbers = array is NumberArray numeric ? numeric.TryPacked(count) : ((TaggedArray)array).TryPackedNumbers(count);
            // Keep integer arrays on the existing inexpensive writer.
            if (numbers == null || numbers[1] == Math.Truncate(numbers[1]) || !JsonPlatformNumbers(numbers.AsSpan(0, (int)count))) return null;
            return System.Text.Json.JsonSerializer.Serialize(numbers.AsMemory(0, (int)count));
        }
        bool WritePackedNumbers(JsArray array)
        {
            if (replacer != null || array.HasIndexedAccessors)
                return false;
            double count = array.Length();
            double[] numbers = array is NumberArray numeric ? numeric.TryPacked(count) : ((TaggedArray)array).TryPackedNumbers(count);
            if (numbers == null) return false;
            int length = (int)count;

            output.Append('[');
            for (int i = 0; i < length; i++)
            {
                if (i != 0) output.Append(',');
                if (gap.Length != 0) { output.Append('\n'); Indent(frames.Count + 1); }
                double number = numbers[i];
                AppendJsonNumber(output, number);
            }
            if (length != 0 && gap.Length != 0) { output.Append('\n'); Indent(frames.Count); }
            output.Append(']');
            return true;
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        bool WriteScalarObject(TsObject value)
        {
            if (replacer != null || propertyList != null || gap.Length != 0 || !value.HasOnlyJsonScalars()) return false;
            var names = value.JsonPropertyNames(previousNames);
            if (names == null) return false;
            bool repeated = ReferenceEquals(names, previousNames), written = false;
            previousNames = names;
            output.Append('{');
            for (int position = 0; position < names.Length; position++)
            {
                string key = (string)names[position];
                value.TryReadOwnDataSlot(key, out var item);
                if (IsUndefined(item)) continue;
                if (written) output.Append(','); written = true;
                if (repeated) WritePropertyName(key, position);
                else { QuoteJson(output, key); output.Append(':'); }
                if (item == null) output.Append("null");
                else if (item is string text) QuoteJson(output, text);
                else if (item is double number) AppendJsonNumber(output, number);
                else output.Append((bool)item ? "true" : "false");
            }
            output.Append('}');
            return true;
        }
        bool WriteParsedRecord(JsonNumericRecord record)
        {
            if (replacer != null || propertyList != null || gap.Length != 0 || !record.CanWriteJsonScalars()) return false;
            output.Append('{');
            var names = record.JsonNames;
            for (int i = 0; i < names.Length; i++)
            {
                if (i != 0) output.Append(',');
                WritePropertyName(names[i], i);
                if (!record.JsonReferenceField(i)) AppendJsonNumber(output, record.JsonNumberValue(i));
                else
                {
                    object item = record.JsonReferenceValue(i);
                    if (item == null) output.Append("null");
                    else if (item is string text) QuoteJson(output, text);
                    else if (item is double number) AppendJsonNumber(output, number);
                    else output.Append((bool)item ? "true" : "false");
                }
            }
            output.Append('}');
            return true;
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        bool TryWriteScalarSnapshot(TsObject value)
        {
            var status = value.CopyJsonScalars(scalarNames, ref scalarValues);
            if (status == JsonScalarSnapshotStatus.NonScalar) {scalarNames = null; return false;}
            if (status == JsonScalarSnapshotStatus.Copied) {WriteScalarSnapshot(scalarNames, scalarValues); return true;}
            scalarNames = null;
            return WriteScalarObject(value);
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        void WriteScalarSnapshot(object[] names, object[] values)
        {
            bool written = false;
            previousNames = names;
            output.Append('{');
            for (int position = 0; position < names.Length; position++) {
                object item = values[position];
                if (IsUndefined(item)) continue;
                if (written) output.Append(','); written = true;
                WritePropertyName((string)names[position], position);
                if (item == null) output.Append("null");
                else if (item is string text) QuoteJson(output, text);
                else if (item is double number) AppendJsonNumber(output, number);
                else output.Append((bool)item ? "true" : "false");
            }
            output.Append('}');
        }
        bool Enter(TsObject value)
        {
            if (active != null) return active.Add(value);
            // Shallow trees need only a few identity comparisons. Deep trees
            // switch once to a set so cycle checks do not become quadratic.
            if (frames.Count < 16)
            {
                foreach (ref readonly var frame in CollectionsMarshal.AsSpan(frames))
                    if (ReferenceEquals(frame.Value, value)) return false;
                return true;
            }
            active = new(frames.Count + 1, ReferenceEqualityComparer.Instance);
            foreach (ref readonly var frame in CollectionsMarshal.AsSpan(frames)) active.Add(frame.Value);
            return active.Add(value);
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        bool WriteScalarOrSnapshot(TsObject value)
        {
            if (scalarNames != null) return TryWriteScalarSnapshot(value);
            var namesBefore = previousNames;
            bool scalar = WriteScalarObject(value);
            // Start copying only after a dictionary-backed schema repeats.
            if (scalar && ReferenceEquals(namesBefore, previousNames) && previousNames.Length > 4)
                scalarNames = previousNames;
            return scalar;
        }
        void WriteValue(object value)
        {
            if (value is JsRawJson raw) output.Append(raw.Text);
            else if (value == null) output.Append("null");
            else if (value is string text) QuoteJson(output, text);
            else if (value is bool boolean) output.Append(boolean ? "true" : "false");
            else if (value is double number) AppendJsonNumber(output, number);
            else if (value is TsObject obj)
            {
                if (!Enter(obj)) throw new InvalidOperationException("Cannot serialize a cyclic object");
                if (obj is JsonNumericRecord record && WriteParsedRecord(record)) { active?.Remove(obj); return; }
                if (obj is NumberArray or TaggedArray && WritePackedNumbers((JsArray)obj)) { active?.Remove(obj); return; }
                if (previousNames is { Length: > 4 } ? WriteScalarOrSnapshot(obj) : WriteScalarObject(obj)) { active?.Remove(obj); return; }
                var frame = new JsonWriteFrame(obj, propertyList, previousNames);
                if (frame.Names != null) previousNames = frame.Names;
                frames.Add(frame); output.Append(frame.Array ? '[' : '{');
            }
            else throw new InvalidOperationException("Unsupported JSON value");
        }
        internal object Write(object input)
        {
            output = cachedOutput;
            cachedOutput = null;
            if (output == null) output = new StringBuilder();
            else output.Clear();
            try { return WriteCore(input); }
            finally
            {
                if (output.Capacity <= 262144 && (cachedOutput == null || output.Capacity > cachedOutput.Capacity))
                    cachedOutput = output;
                output = null;
            }
        }
        object WriteCore(object input)
        {
            if (replacer == null)
            {
                if (input == null) return "null";
                if (input is bool boolean) return boolean ? "true" : "false";
                if (input is double number) return double.IsFinite(number) ? NumberKeyString(number) : "null";
                if (input is string text)
                {
                    QuoteJson(output, text);
                    return output.ToString();
                }
            }
            return WriteStructured(input);
        }
        object WriteStructured(object input)
        {
            var holder = new JsDynamicObject(); holder.DefineOwn("", input);
            object root = Prepare(holder, ""); if (Omitted(root)) return Undefined;
            if (root is JsArray array && array.GetType() == typeof(JsArray) && WriteDenseStrings(array)) return output.ToString();
            if (root is NumberArray or TaggedArray && TryPlatformPackedNumbers((JsArray)root) is string packed) return packed;
            WriteValue(root);
            while (frames.Count != 0)
            {
                // WriteValue can grow the list, so do not use this reference
                // after that call. Completed frames are copied before removal.
                ref var frame = ref CollectionsMarshal.AsSpan(frames)[^1];
                if (frame.Position == frame.Length)
                {
                    var completed = frame;
                    frames.RemoveAt(frames.Count - 1); active?.Remove(completed.Value);
                    if (completed.Written && gap.Length != 0) { output.Append('\n'); Indent(frames.Count); }
                    output.Append(completed.Array ? ']' : '}'); continue;
                }
                long position = frame.Position++;
                string key = null;
                object value;
                if (frame.DirectArray && replacer == null) value = PrepareArrayElement((JsArray)frame.Value, position);
                else
                {
                    key = frame.Array ? position.ToString(CultureInfo.InvariantCulture) : frame.Names != null ? (string)frame.Names[(int)position] : (string)frame.Keys.ElementAt((uint)position);
                    value = frame.DirectArray
                        ? Prepare(frame.Value, key, ((JsArray)frame.Value).ElementAt((uint)position))
                        : Prepare(frame.Value, key);
                }
                if (Omitted(value)) { if (!frame.Array) continue; value = null; }
                if (frame.Written) output.Append(','); frame.Written = true;
                if (gap.Length != 0) { output.Append('\n'); Indent(frames.Count); }
                if (!frame.Array)
                {
                    if (frame.RepeatedNames) WritePropertyName(key, (int)position);
                    else { QuoteJson(output, key); output.Append(gap.Length != 0 ? ": " : ":"); }
                }
                WriteValue(value);
            }
            return output.ToString();
        }

        bool WriteDenseStrings(JsArray array)
        {
            if (replacer != null || propertyList != null || gap.Length != 0 || array.HasIndexedAccessors)
                return false;
            uint length = array.ElementCount;
            if (array.DenseRange(length) is not { } values) return false;
            ReadOnlySpan<object> elements = new(values, 0, (int)length);
            // Present primitive strings skip element hooks and inherited indices.
            foreach (object element in elements)
                if (element is not string) return false;

            output.Append('[');
            for (int i = 0; i < elements.Length; i++)
            {
                if (i != 0) output.Append(',');
                QuoteJson(output, (string)elements[i]);
            }
            output.Append(']');
            return true;
        }
    }
}

public abstract partial class TsObject
{
    // No user code can run between this guard and writing scalar data properties.
    internal bool HasOnlyJsonScalars() => (extra == null || extra.HasOnlyJsonScalars()) &&
        UsesDynamicObjectStorage && !((JsDynamicObject)this).HasPropertyDescriptors && !HasOwnAccessors;
}
