using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    // The ordinary implementation remains valid when the assembly writer cannot
    // specialize the constant layout (including unoptimized MLIR).
    public static object MlirObjectFields(int count, string first, string second, string third, string fourth) => new JsDynamicObject();

    public static object MlirCreateObjectLayout(int count, string first, string second, string third, string fourth)
    {
        if (count < 1 || count > 4) throw new ArgumentOutOfRangeException(nameof(count));
        string[] names = [first, second, third, fourth];
        Array.Resize(ref names, count);
        for (int i = 0; i < count; i++) {
            if (names[i] == null) throw new ArgumentException("Missing object field name");
            for (int j = 0; j < i; j++)
                if (names[i] == names[j]) throw new ArgumentException("Duplicate object field name");
        }
        return new LiteralObjectLayout(names);
    }
    public static object MlirObjectAllocated(object layout) => new LiteralObjectRecord((LiteralObjectLayout)layout);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirGetRecordNumber(object receiver, string key) =>
        receiver is LiteralObjectRecord record && record.TryGetOwnNumber(key, out double number) ? number : GetNumber(receiver, key);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirGetRecordField(object receiver, string key, int slot) =>
        receiver is LiteralObjectRecord record && record.TryGetOwnField(key, slot, out object value)
            ? value : IndexGet(receiver, key);

    public static double? MlirProbeOwnRecordNumber(object receiver, string key) =>
        receiver is LiteralObjectRecord record && record.TryGetOwnNumber(key, out double number) ? number : null;

    public static double? MlirProbeObjectKeysLength(int namespaceId, object source) =>
        source is LiteralObjectRecord record &&
        ReferenceEquals(BuiltinNamespaceById(namespaceId), RuntimeNamespaces.Object) &&
        ReferenceEquals(RuntimeNamespaces.Object.OwnDataValue("keys"), ObjectKeysCache.Function)
            ? record.ProbeKeyCount() : null;

    // Fresh-only compiler intrinsic. These literal targets cannot escape during
    // their initializers. Later definitions use the ordinary materializing path.
    public static void MlirInitializeObjectField(object target, int index, string key, object value)
    {
        if (target is LiteralObjectRecord record && (uint)index < (uint)record.Layout.Names.Length && record.Layout.Names[index] == key)
            record.Initialize(index, value);
        else ((TsObject)target).DefineOwn(key, value);
    }

    sealed class LiteralObjectLayout(string[] names)
    {
        internal readonly string[] Names = names;
        internal readonly ObjectPropertyState State = new SharedClassPropertyState(null, (1ul << (names.Length * 2)) - 1);
        readonly string first = names[0], second = names.Length > 1 ? names[1] : null,
            third = names.Length > 2 ? names[2] : null, fourth = names.Length > 3 ? names[3] : null;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool MatchesName(int slot, string key) => key != null && slot switch {
            0 => key == first, 1 => key == second, 2 => key == third, 3 => key == fourth, _ => false
        };
        internal int Index(string key)
        {
            if (key == null) return -1;
            return key == first ? 0 : key == second ? 1 : key == third ? 2 : key == fourth ? 3 : -1;
        }
    }

    sealed class LiteralObjectRecord : JsNumericClassInstance
    {
        internal readonly LiteralObjectLayout Layout;
        object first, second, third, fourth;
        internal LiteralObjectRecord(LiteralObjectLayout layout)
        {
            Layout = layout;
            InitializeFreshClassState(layout.State);
        }
        internal double? ProbeKeyCount()
        {
            if (!MatchesClassLayout(Layout.State)) return null;
            foreach (string key in Layout.Names)
                if (key.Length != 0 && key[0] == '\0') return null;
            return Layout.Names.Length;
        }
        internal void Initialize(int index, object value)
        {
            switch (index) {
                case 0: first = value; break;
                case 1: second = value; break;
                case 2: third = value; break;
                case 3: fourth = value; break;
                default: throw new IndexOutOfRangeException();
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool TryGetOwnNumber(string key, out double number)
        {
            if (MatchesClassLayout(Layout.State)) {
                int index = Layout.Index(key);
                if (index >= 0 && ReadReferenceField(index) is double value) {
                    number = value;
                    return true;
                }
            }
            number = default;
            return false;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool TryGetOwnField(string key, int slot, out object value)
        {
            // The checker supplies a slot hint. The current record still has
            // to prove that this name is an own data field at that slot.
            if (MatchesClassLayout(Layout.State) && Layout.MatchesName(slot, key)) {
                value = ReadReferenceField(slot);
                return true;
            }
            value = null;
            return false;
        }
        internal override TsObject PropertyPrototype => TryExplicitPrototype(out var value) ? value : DefaultClassObjectPrototype;
        internal override bool HasInProperty(string key) => HasOwn(key) || PropertyPrototype != null && PropertyPrototype.HasInProperty(key);
        public override bool HasProperty(string key) => HasOwn(key) || PropertyPrototype != null && PropertyPrototype.HasProperty(key);
        public override object Get(string key) => GetWithReceiver(key, this);
        public override object GetWithReceiver(string key, object receiver)
        {
            // This immutable header proves every slot is still an own data
            // property. Changes requiring a different header use the base path.
            if (MatchesClassLayout(Layout.State)) {
                int index = Layout.Index(key);
                if (index >= 0) return ReadReferenceField(index);
            }
            return base.GetWithReceiver(key, receiver);
        }
        protected override int NumericFieldIndex(string key) => Layout.Index(key);
        protected override bool IsReferenceField(int index) => true;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override object ReadReferenceField(int index) => index switch {
            0 => first, 1 => second, 2 => third, 3 => fourth, _ => throw new IndexOutOfRangeException()
        };
        protected override bool TryWriteReferenceField(int index, object value)
        {
            Initialize(index, value);
            return true;
        }
        protected override double ReadNumericField(int index) => throw new InvalidOperationException("Object field uses reference storage");
        protected override void WriteNumericField(int index, double value) => throw new InvalidOperationException("Object field uses reference storage");
        protected override void CopyNumericFields()
        {
            for (int i = 0; i < Layout.Names.Length; i++) CopyNumericField(i, Layout.Names[i]);
            first = second = third = fourth = null;
        }
    }
}
