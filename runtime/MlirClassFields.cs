using System;

public static partial class Js
{
    // Without a generated physical layout, the original projected loop runs.
    public static double? MlirSumNumericClassMethod(object[] buffer, int count, double initial, string method, string field,
        int slot, int fieldCount, int references, string key0, string key1, string key2, string key3,
        int defaultKinds, string default0, string default1, string default2, string default3) => null;

    public static double? MlirSumClassStringSlots(object receiver, double? initial, string field, int slot, int fieldCount,
        int references, string key0, string key1, string key2, string key3,
        int defaultKinds, string default0, string default1, string default2, string default3) => null;

    public static bool MlirWriteClassLiteralStringArray(object[] rows, int count, string value, string field, int slot,
        int fieldCount, int references, string key0, string key1, string key2, string key3,
        int defaultKinds, string default0, string default1, string default2, string default3) => false;

    public static object MlirCreateClassAllocated(string name, object fields, object constructor, object parent, bool derived,
        string source, object allocator)
        => new JsClassFunction(name, (FunctionBody)allocator, fields, constructor, parent, derived) { DeclaredSource = source };

    // The layout belongs to a class definition, never to its JS identity or
    // environment. Instances still receive their own Owner through Allocate.
    sealed class MlirClassLayout(string[] names, int references)
    {
        internal readonly string[] Names = names;
        internal readonly int References = references;
        internal object Allocate(object[] _) => new MlirScalarClassInstance(this);
        internal int Index(string key)
        {
            for (int i = 0; i < Names.Length; i++) if (Names[i] == key) return i;
            return -1;
        }
    }

    sealed class MlirScalarClassInstance(MlirClassLayout layout) : JsNumericClassInstance
    {
        double n0, n1, n2, n3;
        object r0, r1, r2, r3;
        protected override int NumericFieldIndex(string key) => layout.Index(key);
        protected override int DirectScalarLayout() => (layout.Names.Length << 4) | layout.References;
        protected override int DirectStringSlots() => layout.References;
        protected override bool IsReferenceField(int index) => (layout.References & (1 << index)) != 0;
        protected override double ReadNumericField(int index) => index switch {
            0 => n0, 1 => n1, 2 => n2, 3 => n3, _ => throw new IndexOutOfRangeException()
        };
        protected override void WriteNumericField(int index, double value)
        {
            switch (index) {
                case 0: n0 = value; break; case 1: n1 = value; break;
                case 2: n2 = value; break; case 3: n3 = value; break;
                default: throw new IndexOutOfRangeException();
            }
        }
        protected override object ReadReferenceField(int index) => index switch {
            0 => r0, 1 => r1, 2 => r2, 3 => r3, _ => throw new IndexOutOfRangeException()
        };
        protected override bool TryWriteReferenceField(int index, object value)
        {
            if (ReferenceEquals(value, Undefined)) value = null;
            switch (index) {
                case 0: r0 = value; break; case 1: r1 = value; break;
                case 2: r2 = value; break; case 3: r3 = value; break;
                default: throw new IndexOutOfRangeException();
            }
            return true;
        }
        protected override void CopyNumericFields()
        {
            for (int i = 0; i < layout.Names.Length; i++) CopyNumericField(i, layout.Names[i]);
            r0 = r1 = r2 = r3 = null;
        }
    }

    public static object MlirCreateClassFields(string name, object fields, object constructor, object parent, bool derived,
        string source, int count, int references, string key0, string key1, string key2, string key3)
    {
        if (count < 1 || count > 4 || (references & ~((1 << count) - 1)) != 0)
            throw new ArgumentException("Invalid class field layout");
        string[] keys = [key0, key1, key2, key3];
        var names = new string[count];
        for (int i = 0; i < count; i++) {
            if (keys[i] == null) throw new ArgumentException("Missing class field name");
            for (int j = 0; j < i; j++) if (keys[j] == keys[i]) throw new ArgumentException("Duplicate class field name");
            names[i] = keys[i];
        }
        var layout = new MlirClassLayout(names, references);
        return new JsClassFunction(name, (FunctionBody)layout.Allocate, fields, constructor, parent, derived) { DeclaredSource = source };
    }
}
