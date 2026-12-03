using System.Text;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    // Lower constant class-layout metadata to CLR fields. Initializers,
    // constructors and all observable property behavior stay on the runtime path.
    sealed partial class ClassStorageEmitter(Plan plan, int program, int runtime, int text)
    {
        sealed record DeferredField(int Kind, byte[] Bytes);
        sealed record Layout(int Type, int Constructor, int Allocator, int[] Fields, int References, DeferredField?[] Defaults);
        readonly Dictionary<string, Layout> layouts = new(StringComparer.Ordinal);
        static readonly MlirExternalBinding ClassFieldsBinding = new("Tsnet.Runtime", "", "Js", "MlirCreateClassFields");
        static readonly MlirExternalBinding ClassDefaultsBinding = new("Tsnet.Runtime", "", "Js", "MlirCreateClassWithDefaults");
        static readonly Kind[] Signature = [Kind.String, Kind.Value, Kind.Value, Kind.Value, Kind.Boolean, Kind.String,
            Kind.Int32, Kind.Int32, Kind.String, Kind.String, Kind.String, Kind.String];
        int baseType, baseConstructor, delegateType, delegateConstructor, stringEqual, isUndefined, copyField, invalidIndex, boxBoolean;
        internal int CreateMethod { get; private set; }

        internal bool TryLayout(Function target, MlirOperation call, Dictionary<int, MlirOperation> definitions,
            IReadOnlyDictionary<string, MlirExternalBinding>? bindings, out int allocator)
        {
            allocator = 0;
            if (!target.Source.Blocks.IsEmpty || bindings == null || !bindings.TryGetValue(target.Name, out var binding) ||
                binding != ClassFieldsBinding && binding != ClassDefaultsBinding) return false;
            bool defaults = binding == ClassDefaultsBinding;
            if (target.Output != new Storage(Kind.Value) || target.Inputs.Length != Signature.Length + (defaults ? 5 : 0) ||
                !target.Inputs.Take(Signature.Length).SequenceEqual(Signature.Select(kind => new Storage(kind))) ||
                defaults && !HasDefaultSignature(target.Inputs, Signature.Length) ||
                FindLayout(call, definitions, 6) is not { } layout) {
                if (defaults) throw Unsupported("Invalid class default layout");
                return false;
            }
            allocator = layout.Allocator;
            return true;
        }

        Layout? FindLayout(MlirOperation call, Dictionary<int, MlirOperation> definitions, int start)
        {
            bool Integer(int operand, out int value)
            {
                value = 0;
                if (!definitions.TryGetValue(operand, out var op) || op.Name != "arith.constant") return false;
                var attr = op.Attributes.FirstOrDefault(a => Text(a.NameHex) == "value")?.Value;
                if (attr == null || attr.Kind != "integer" || attr.Width != 32 || Bits(attr) > uint.MaxValue) return false;
                value = unchecked((int)Bits(attr)); return true;
            }
            byte[]? StringBytes(int operand)
            {
                if (!definitions.TryGetValue(operand, out var op) || op.Name != "tsnet.string_constant") return null;
                var attr = op.Attributes.FirstOrDefault(a => Text(a.NameHex) == "value")?.Value;
                return attr is { Kind: "string", Hex: not null } ? Convert.FromHexString(attr.Hex) : null;
            }
            static string Decode(byte[] bytes)
            {
                using var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) { writer.Write(bytes.Length); writer.Write(bytes); }
                stream.Position = 0;
                using var reader = new BinaryReader(stream, Encoding.UTF8, true);
                return AssemblyPlan.Text(reader);
            }
            bool hasDefaults = call.Operands.Length == start + 11;
            if (!hasDefaults && call.Operands.Length != start + 6 ||
                !Integer(call.Operands[start], out int count) || count < 1 || count > 4 ||
                !Integer(call.Operands[start + 1], out int references) || (references & ~((1 << count) - 1)) != 0) return null;
            int kinds = 0;
            if (hasDefaults && (!Integer(call.Operands[start + 6], out kinds) ||
                kinds < 0 || kinds >= (1 << (2 * count)))) return null;
            var names = new string[count];
            var bytes = new byte[count][];
            var defaults = new DeferredField?[count];
            var key = new StringBuilder().Append(count).Append('/').Append(references).Append('/').Append(kinds).Append('/');
            for (int i = 0; i < count; i++) {
                if (StringBytes(call.Operands[start + 2 + i]) is not { } name) return null;
                bytes[i] = name;
                names[i] = Decode(name);
                for (int j = 0; j < i; j++) if (names[j] == names[i]) return null;
                key.Append(names[i].Length).Append(':').Append(names[i]);
                int kind = (kinds >> (i * 2)) & 3;
                if (kind == 0) continue;
                if ((references & (1 << i)) == 0) return null;
                if (StringBytes(call.Operands[start + 7 + i]) is not { } literal ||
                    (kind != 3 && literal.Length != 0)) return null;
                var value = Decode(literal);
                defaults[i] = new(kind, literal);
                key.Append(value.Length).Append(':').Append(value);
            }
            string layoutKey = key.ToString();
            if (!layouts.TryGetValue(layoutKey, out var layout)) {
                Initialize();
                layout = EmitLayout(bytes, references, defaults, layouts.Count);
                layouts.Add(layoutKey, layout);
            }
            return layout;
        }

        static bool HasDefaultSignature(Storage[] inputs, int start)
            => inputs[start] == new Storage(Kind.Int32) &&
                inputs.Skip(start + 1).All(input => input == new Storage(Kind.String));

        void Initialize()
        {
            if (baseType != 0) return;
            baseType = plan.Ref("Tsnet.Runtime", "", "JsNumericClassInstance");
            baseConstructor = plan.Method(6, baseType, ".ctor", -1, [], flags: 1);
            delegateType = plan.Ref("Tsnet.Runtime", "", "FunctionBody");
            delegateConstructor = plan.Method(6, delegateType, ".ctor", -1, [-5, -9], flags: 1);
            stringEqual = plan.Method(6, text, "op_Equality", -2, [-4, -4]);
            isUndefined = plan.Method(6, runtime, "IsUndefined", -2, [-5]);
            copyField = plan.Method(6, baseType, "CopyNumericField", -1, [-6, -4], flags: 1);
            invalidIndex = plan.Method(6, plan.Ref("System.Runtime", "System", "IndexOutOfRangeException"), ".ctor", -1, [], flags: 1);
            CreateMethod = plan.Method(6, runtime, "MlirCreateClassAllocated", -5, [-4, -5, -5, -5, -2, -4, -5]);
        }

        internal void LoadAllocator(int method, int field, int ready)
        {
            plan.Instruction(method, 0x7e, field); plan.Instruction(method, 0x25); plan.Instruction(method, 0x3a, ready);
            plan.Instruction(method, 0x26); plan.Instruction(method, 0x14);
            plan.Instruction(method, 0xfe06, factories[field]); plan.Instruction(method, 0x73, delegateConstructor);
            plan.Instruction(method, 0x25); plan.Instruction(method, 0x80, field); plan.Instruction(method, -1, ready);
        }
        readonly Dictionary<int, int> factories = [];

        Layout EmitLayout(byte[][] names, int references, DeferredField?[] defaults, int index)
        {
            int type = plan.DefineType("__class_storage" + index, baseType, 0x101);
            int[] fields = names.Select((_, i) => defaults[i] != null ? 0 :
                plan.Field(type, (references & (1 << i)) == 0 ? -3 : -5, "field_" + i, 1)).ToArray();
            int constructor = plan.Method(5, type, ".ctor", -1, [], 0x1886);
            void I(int method, int code, int operand = 0) => plan.Instruction(method, code, operand);
            I(constructor, 0xfe09, 0); I(constructor, 0x28, baseConstructor); I(constructor, 0x2a);
            int factory = plan.Method(5, program, "__class_allocate" + index, -5, [-7], 0x91);
            I(factory, 0x73, constructor); I(factory, 0x2a);
            int cache = plan.Field(program, delegateType, "__class_allocator" + index);
            factories.Add(cache, factory);

            int method = plan.Method(5, type, "NumericFieldIndex", -6, [-4], 0xc4);
            for (int i = 0; i < names.Length; i++) {
                I(method, 0xfe09, 1); plan.StringBytes(method, names[i]); I(method, 0x28, stringEqual);
                I(method, 0x39, i); I(method, 0x20, i); I(method, 0x2a); I(method, -1, i);
            }
            I(method, 0x20, -1); I(method, 0x2a);
            method = plan.Method(5, type, "DirectScalarLayout", -6, [], 0xc4);
            I(method, 0x20, defaults.Any(value => value != null) ? 0 : (names.Length << 4) | references); I(method, 0x2a);
            int stringSlots = references;
            for (int i = 0; i < fields.Length; i++) if (fields[i] == 0) stringSlots &= ~(1 << i);
            method = plan.Method(5, type, "DirectStringSlots", -6, [], 0xc4);
            I(method, 0x20, stringSlots); I(method, 0x2a);
            method = plan.Method(5, type, "IsReferenceField", -2, [-6], 0xc4);
            I(method, 0x20, references); I(method, 0xfe09, 1); I(method, 0x64); I(method, 0x20, 1); I(method, 0x5f); I(method, 0x2a);

            void Throw(int target) { I(target, 0x73, invalidIndex); I(target, 0x7a); }
            foreach (bool reference in new[] { false, true }) {
                method = plan.Method(5, type, reference ? "ReadReferenceField" : "ReadNumericField", reference ? -5 : -3, [-6], 0xc4);
                for (int i = 0; i < names.Length; i++) {
                    if (((references & (1 << i)) != 0) != reference) continue;
                    I(method, 0xfe09, 1); I(method, 0x20, i); I(method, 0xfe01); I(method, 0x39, i);
                    if (defaults[i] is { } literal) LoadDeferredField(method, literal, boxed: true);
                    else { I(method, 0xfe09, 0); I(method, 0x7b, fields[i]); }
                    I(method, 0x2a); I(method, -1, i);
                }
                Throw(method);
                method = plan.Method(5, type, reference ? "TryWriteReferenceField" : "WriteNumericField", reference ? -2 : -1, [-6, reference ? -5 : -3], 0xc4);
                int writeLabel = names.Length;
                for (int i = 0; i < names.Length; i++) {
                    if (((references & (1 << i)) != 0) != reference) continue;
                    I(method, 0xfe09, 1); I(method, 0x20, i); I(method, 0xfe01); I(method, 0x39, i);
                    if (defaults[i] is { } literal) {
                        int accept = writeLabel++, reject = writeLabel++;
                        I(method, 0xfe09, 2); I(method, 0x28, isUndefined); I(method, 0x3a, accept);
                        I(method, 0xfe09, 2);
                        if (literal.Kind == 3) {
                            I(method, 0x75, text); LoadDeferredField(method, literal, boxed: false);
                            I(method, 0x28, stringEqual); I(method, 0x2a);
                        } else {
                            I(method, 0x75, BoxedBoolean()); I(method, 0x39, reject);
                            I(method, 0xfe09, 2); I(method, 0xa5, BoxedBoolean());
                            LoadDeferredField(method, literal, boxed: false); I(method, 0xfe01); I(method, 0x2a);
                            I(method, -1, reject); I(method, 0x20, 0); I(method, 0x2a);
                        }
                        I(method, -1, accept); I(method, 0x20, 1);
                    } else {
                        I(method, 0xfe09, 0); I(method, 0xfe09, 2);
                        if (reference) {
                            int store = writeLabel++;
                            I(method, 0x25); I(method, 0x28, isUndefined); I(method, 0x39, store);
                            I(method, 0x26); I(method, 0x14); I(method, -1, store);
                        }
                        I(method, 0x7d, fields[i]);
                        if (reference) I(method, 0x20, 1);
                    }
                    I(method, 0x2a); I(method, -1, i);
                }
                Throw(method);
            }
            method = plan.Method(5, type, "CopyNumericFields", -1, [], 0xc4);
            for (int i = 0; i < names.Length; i++) {
                I(method, 0xfe09, 0); I(method, 0x20, i); plan.StringBytes(method, names[i]); I(method, 0x28, copyField);
            }
            for (int i = 0; i < names.Length; i++) if ((references & (1 << i)) != 0 && fields[i] != 0) {
                I(method, 0xfe09, 0); I(method, 0x14); I(method, 0x7d, fields[i]);
            }
            I(method, 0x2a);
            return new(type, constructor, cache, fields, references, defaults);
        }

        void LoadDeferredField(int method, DeferredField field, bool boxed)
        {
            if (field.Kind == 3) plan.StringBytes(method, field.Bytes);
            else {
                plan.Instruction(method, 0x20, field.Kind == 2 ? 1 : 0);
                if (!boxed) return;
                if (boxBoolean == 0) boxBoolean = plan.Method(6, runtime, "MlirBoxBoolean", -5, [-2]);
                plan.Instruction(method, 0x28, boxBoolean);
            }
        }
    }
}
