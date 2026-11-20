using System;
using System.Collections.Generic;

public static partial class Js
{
    // These vectors are private, immutable compiler constants, never JS arrays.
    public static bool JsonRecordHasFields(object value, object[] names) =>
        value is JsonNumericRecord record && record.MatchesFields(names);

    sealed class JsonRecordShape(string[] names, TsObject prototype, uint references = 0)
    {
        internal readonly string[] Names = names;
        internal readonly TsObject Prototype = prototype;
        internal readonly uint References = references;
        internal readonly bool JsonTextKeys = Array.TrueForAll(names, static name => !JsArray.Index(name, out _));
        internal readonly ObjectPropertyState FieldState = new SharedClassPropertyState(null,
            names.Length == 32 ? ulong.MaxValue : (1ul << (names.Length * 2)) - 1);
        internal readonly ulong PresenceMask = (names.Length == 32 ? ulong.MaxValue : (1ul << (names.Length * 2)) - 1) / 3;
        sealed class FieldCheck(object[] names, bool matches)
        {
            internal readonly object[] Names = names;
            internal readonly bool Matches = matches;
        }
        FieldCheck checkedFields;
        readonly Dictionary<string, int> indices = CreateIndices(names);
        internal bool MatchesFields(object[] required)
        {
            var cached = checkedFields;
            if (cached != null && ReferenceEquals(cached.Names, required)) return cached.Matches;
            bool matches = true;
            foreach (object name in required)
                if (name is not string key || !indices.ContainsKey(key)) { matches = false; break; }
            // One immutable entry per shared layout. Other field sets are
            // checked without growing a cache or retaining record values.
            if (cached == null) checkedFields = new(required, matches);
            return matches;
        }
        static Dictionary<string, int> CreateIndices(string[] names)
        {
            var result = new Dictionary<string, int>(names.Length, StringComparer.Ordinal);
            for (int i = 0; i < names.Length; i++) result.Add(names[i], i);
            return result;
        }
        // One successful key per immutable shared layout. Other keys still use
        // the dictionary; this never retains record values or grows with reads.
        int firstReadIndex = -1;
        internal int Index(string key)
        {
            int index = firstReadIndex;
            if (index >= 0 && Names[index] == key) return index;
            if (!indices.TryGetValue(key, out index)) return -1;
            if (firstReadIndex < 0) firstReadIndex = index;
            return index;
        }
    }

    class JsonNumericRecord : JsNumericClassInstance
    {
        protected readonly JsonRecordShape Shape;
        readonly double[] values;
        internal JsonNumericRecord(JsonRecordShape shape, double[] values)
        {
            Shape = shape;
            this.values = values;
            InitializeFreshClassState(shape.FieldState);
        }
        internal bool MatchesFields(object[] names)
        {
            // Deletion and descriptor changes materialize the record. Undefined
            // values still have an own property, represented by the low state bit.
            ulong state = ClassFieldStates;
            return state != 2 && (state & Shape.PresenceMask) == Shape.PresenceMask && Shape.MatchesFields(names);
        }
        internal string[] JsonNames => Shape.Names;
        internal object NumericReadLayout => Shape;
        internal double[] NumericReadValues => values;
        public override double? TryReadOwnNumber(string key)
        {
            if (ClassFieldStates == 2) return null;
            int index = Shape.Index(key);
            return index >= 0 && !IsReferenceField(index) && NumericFieldState(index) == 3 ? values[index] : null;
        }
        internal bool JsonReferenceField(int index) => IsReferenceField(index);
        internal object JsonReferenceValue(int index) => ReadReferenceField(index);
        internal double JsonNumberValue(int index) => values[index];
        internal bool CanWriteJsonScalars()
        {
            if (HasPropertyOverrides || ClassFieldStates != Shape.PresenceMask * 3 || !Shape.JsonTextKeys) return false;
            for (int i = 0; i < values.Length; i++)
                if (IsReferenceField(i) && ReadReferenceField(i) is not (null or string or bool or double)) return false;
            return true;
        }
        internal override TsObject PropertyPrototype => TryExplicitPrototype(out var value) ? value : Shape.Prototype;
        internal override bool HasInProperty(string key) => HasOwn(key) || PropertyPrototype != null && PropertyPrototype.HasInProperty(key);
        public override bool HasProperty(string key) => HasOwn(key) || PropertyPrototype != null && PropertyPrototype.HasProperty(key);
        protected override int NumericFieldIndex(string key) => Shape.Index(key);
        protected override double ReadNumericField(int index) => values[index];
        protected override void WriteNumericField(int index, double value) => values[index] = value;
        protected override void CopyNumericFields()
        {
            for (int i = 0; i < values.Length; i++) CopyNumericField(i, Shape.Names[i]);
        }
    }

    // Numeric-only records retain their smaller instance layout. Reference
    // fields use a separate subclass and the same materialization fallback.
    sealed class JsonMixedRecord(JsonRecordShape shape, double[] numbers, object[] references)
        : JsonNumericRecord(shape, numbers)
    {
        protected override bool IsReferenceField(int index) => (Shape.References & (1u << index)) != 0;
        protected override object ReadReferenceField(int index) => references[index];
        protected override bool TryWriteReferenceField(int index, object value)
        {
            references[index] = ReferenceEquals(value, Undefined) ? null : value;
            return true;
        }
        protected override void CopyNumericFields()
        {
            base.CopyNumericFields();
            Array.Clear(references);
        }
    }
}
