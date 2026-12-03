using System.Reflection;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    sealed partial class ClassStorageEmitter
    {
        readonly Dictionary<(int Layout, int States, int Strings, int Booleans), int> rowGuards = [];
        readonly Dictionary<(int Layout, int Slot, Kind Kind), int> projections = [];
        readonly Dictionary<(int Layout, int States), int> numericMethodGuards = [];
        readonly Dictionary<(int Layout, int Slot), int> stringSlotWriters = [];
        readonly Dictionary<(int Layout, int Slot, string Value), int> literalStringWriters = [];
        int stateCheck, boxedBoolean, layoutMatch, layoutToken, methodMatch, getUndefined;

        internal bool TryProjection(Function target, MlirOperation call, Dictionary<int, MlirOperation> definitions,
            IReadOnlyDictionary<string, MlirExternalBinding>? bindings, out int operation, out int argumentCount)
        {
            operation = 0;
            argumentCount = 1;
            if (!target.Source.Blocks.IsEmpty || bindings == null || !bindings.TryGetValue(target.Name, out var binding) ||
                binding.Assembly != "Tsnet.Runtime" || binding.Namespace != "" || binding.Type != "Js") return false;
            bool guard = binding.Method == "MlirCheckClassRow";
            bool numericMethod = binding.Method == "MlirCheckNumericClassMethodRow";
            bool stringWrite = binding.Method == "MlirWriteClassStringSlot";
            bool literalStringWrite = binding.Method == "MlirWriteClassLiteralStringArray";
            Kind result = binding.Method switch {
                "MlirCheckClassRow" or "MlirProjectClassBoolean" or "MlirWriteClassLiteralStringArray" => Kind.Boolean,
                "MlirProjectClassNumber" => Kind.Double,
                "MlirProjectClassString" => Kind.String,
                "MlirCheckNumericClassMethodRow" or "MlirWriteClassStringSlot" => Kind.Value,
                _ => Kind.Void
            };
            if (result == Kind.Void) return false;
            int metadataStart = numericMethod || stringWrite || literalStringWrite ? 5 : guard ? 4 : 2;
            Storage[] prefix = literalStringWrite
                ? [new(Kind.Array, Element: Kind.Value), new(Kind.Int32), new(Kind.String), new(Kind.String)]
                : numericMethod || stringWrite
                    ? [new(Kind.Value), new(Kind.Value), new(Kind.String), new(Kind.String)]
                    : [new(Kind.Value)];
            if (target.Output != new Storage(result) || target.Inputs.Length != metadataStart + 11 ||
                !target.Inputs.Take(prefix.Length).SequenceEqual(prefix) ||
                target.Inputs.Skip(prefix.Length).Take(metadataStart + 2 - prefix.Length).Any(s => s != new Storage(Kind.Int32)) ||
                target.Inputs.Skip(metadataStart + 2).Take(4).Any(s => s != new Storage(Kind.String)) ||
                !HasDefaultSignature(target.Inputs, metadataStart + 6) ||
                FindLayout(call, definitions, metadataStart) is not { } layout)
                throw Unsupported("Invalid class projection layout");

            int Constant(int index)
            {
                if (!definitions.TryGetValue(call.Operands[index], out var definition) || definition.Name != "arith.constant" ||
                    definition.Attributes.SingleOrDefault(a => Text(a.NameHex) == "value")?.Value is not { Kind: "integer", Width: 32 } value ||
                    Bits(value) > int.MaxValue) throw Unsupported("Invalid class projection operand");
                return (int)Bits(value);
            }

            if (stringWrite || literalStringWrite) {
                int slot = Constant(4);
                string? StringConstant(int index) =>
                    definitions.TryGetValue(call.Operands[index], out var definition) && definition.Name == "tsnet.string_constant"
                        ? definition.Attributes.SingleOrDefault(a => Text(a.NameHex) == "value")?.Value.Hex : null;
                if ((uint)slot >= layout.Fields.Length || (layout.References & (1 << slot)) == 0 ||
                    layout.Fields[slot] == 0 || StringConstant(3) is not { } key ||
                    key != StringConstant(metadataStart + 2 + slot))
                    throw Unsupported("Invalid class string write slot");
                if (literalStringWrite) {
                    if (StringConstant(2) is not { } value) return false;
                    argumentCount = 2;
                    operation = WriteLiteralStringArray(layout, slot, Convert.FromHexString(value));
                } else {
                    argumentCount = 3;
                    operation = WriteStringSlot(layout, slot);
                }
            } else if (numericMethod) {
                int states = Constant(4);
                int numericStates = 0;
                for (int slot = 0; slot < layout.Fields.Length; slot++)
                    if ((layout.References & (1 << slot)) == 0) numericStates |= 3 << (slot * 2);
                if (states <= 0 || (states & ~numericStates) != 0)
                    throw Unsupported("Invalid numeric class method projection mask");
                argumentCount = prefix.Length;
                operation = NumericMethodGuard(layout, states);
            } else if (guard) {
                int states = Constant(1), strings = Constant(2), booleans = Constant(3);
                if (states <= 0 || states >= 1 << (layout.Fields.Length * 2) ||
                    ((strings | booleans) & ~layout.References) != 0 || (strings & booleans) != 0)
                    throw Unsupported("Invalid class projection masks");
                for (int i = 0; i < layout.Fields.Length; i++)
                    if (layout.Defaults[i] is { } literal &&
                        ((strings & (1 << i)) != 0 && literal.Kind != 3 ||
                         (booleans & (1 << i)) != 0 && literal.Kind == 3))
                        throw Unsupported("Class projection differs from its default type");
                operation = RowGuard(layout, states, strings, booleans);
            } else {
                int slot = Constant(1);
                if ((uint)slot >= layout.Fields.Length ||
                    ((layout.References & (1 << slot)) != 0) != (result != Kind.Double) ||
                    layout.Defaults[slot] is { } literal && (literal.Kind == 3) != (result == Kind.String))
                    throw Unsupported("Invalid class projection slot");
                operation = Project(layout, slot, result);
            }
            return true;
        }

        void ReferenceLayoutGuards()
        {
            if (stateCheck == 0)
                stateCheck = plan.Method(6, baseType, "HasDefinedClassFields", -2, [-6, -6], flags: 1);
            if (layoutMatch == 0) {
                int objectType = plan.Ref("Tsnet.Runtime", "", "TsObject");
                layoutMatch = plan.Method(6, objectType, "MatchesClassLayout", -2, [-5], flags: 1);
                layoutToken = plan.Method(6, objectType, "ClassLayoutToken", -5, [], flags: 1);
            }
            if (getUndefined == 0) getUndefined = plan.Method(6, runtime, "GetUndefined", -5, []);
        }

        int WriteStringSlot(Layout layout, int slot)
        {
            var key = (layout.Type, slot);
            if (stringSlotWriters.TryGetValue(key, out int method)) return method;
            ReferenceLayoutGuards();
            method = plan.Method(5, layout.Type, "__write_array_string_slot" + stringSlotWriters.Count,
                -5, [-5, -5, -4], 0x93);
            stringSlotWriters.Add(key, method);
            plan.Inline(method);
            plan.Local(method, layout.Type);
            plan.Local(method, -5);
            const int store = 1, miss = 2, validate = 3;
            void Emit(int op, int operand = 0) => plan.Instruction(method, op, operand);
            Emit(0xfe09, 0); Emit(0x75, layout.Type); Emit(0xfe0e, 0);
            Emit(0xfe0c, 0); Emit(0x39, miss);
            Emit(0xfe09, 1); Emit(0xfe0e, 1);
            Emit(0xfe0c, 1); Emit(0x39, validate);
            Emit(0xfe0c, 0); Emit(0xfe0c, 1); Emit(0x28, layoutMatch); Emit(0x3a, store);
            Emit(-1, validate);
            Emit(0xfe0c, 0); Emit(0x28, layoutToken); Emit(0xfe0e, 1);
            Emit(0xfe0c, 1); Emit(0x39, miss);
            Emit(0xfe0c, 0); Emit(0x20, 3 << (slot * 2)); Emit(0x20, 0); Emit(0x28, stateCheck); Emit(0x39, miss);
            Emit(-1, store);
            Emit(0xfe0c, 0); Emit(0xfe09, 2); Emit(0x7d, layout.Fields[slot]);
            Emit(0xfe0c, 1); Emit(0x2a);
            Emit(-1, miss);
            Emit(0x28, getUndefined); Emit(0x2a);
            return method;
        }

        int WriteLiteralStringArray(Layout layout, int slot, byte[] literal)
        {
            var key = (layout.Type, slot, DecodeLiteral(literal));
            if (literalStringWriters.TryGetValue(key, out int method)) return method;
            int guard = StringSlotLayoutGuard(layout, slot);
            int write = WriteStringSlot(layout, slot);
            method = plan.Method(5, layout.Type, "__write_literal_string_array" + literalStringWriters.Count,
                -2, [-7, -6], 0x93);
            literalStringWriters.Add(key, method);
            plan.MethodImplementation(method, MethodImplAttributes.NoInlining | MethodImplAttributes.AggressiveOptimization);
            plan.Local(method, -5); // validated layout header
            plan.Local(method, -6); // index
            plan.Local(method, layout.Type); // current row
            void Emit(int op, int operand = 0) => plan.Instruction(method, op, operand);
            const int visit = 1, test = 2, mixed = 3, done = 4, miss = 5;
            Emit(0xfe09, 0); Emit(0x39, miss);
            Emit(0xfe09, 1); Emit(0xfe09, 0); Emit(0x8e); Emit(0x69); Emit(0xfe03); Emit(0x3a, miss);
            Emit(0xfe09, 1); Emit(0x39, done);
            Emit(0xfe09, 0); Emit(0x20, 0); Emit(0x9a); Emit(0x28, guard); Emit(0xfe0e, 0);
            Emit(0xfe0c, 0); Emit(0x28, isUndefined); Emit(0x3a, miss);
            Emit(0x20, 0); Emit(0xfe0e, 1); Emit(0x38, test);

            Emit(-1, visit);
            Emit(0xfe09, 0); Emit(0xfe0c, 1); Emit(0x9a); Emit(0x75, layout.Type); Emit(0xfe0e, 2);
            Emit(0xfe0c, 2); Emit(0x39, mixed);
            Emit(0xfe0c, 2); Emit(0xfe0c, 0); Emit(0x28, layoutMatch); Emit(0x39, mixed);
            // Keep ldstr next to the store so the JIT sees the frozen value.
            Emit(0xfe0c, 2); plan.StringBytes(method, literal); Emit(0x7d, layout.Fields[slot]);
            Emit(0xfe0c, 1); Emit(0x20, 1); Emit(0x58); Emit(0xfe0e, 1);
            Emit(-1, test);
            Emit(0xfe0c, 1); Emit(0xfe09, 1); Emit(0xfe04); Emit(0x3a, visit); Emit(0x38, done);

            // Other shared headers can still allow the same idempotent store.
            // A real miss returns to the source loop's existing replay path.
            Emit(-1, mixed);
            Emit(0xfe09, 0); Emit(0xfe0c, 1); Emit(0x9a); Emit(0xfe0c, 0);
            plan.StringBytes(method, literal); Emit(0x28, write); Emit(0xfe0e, 0);
            Emit(0xfe0c, 0); Emit(0x28, isUndefined); Emit(0x3a, miss);
            Emit(0xfe0c, 1); Emit(0x20, 1); Emit(0x58); Emit(0xfe0e, 1);
            Emit(0xfe0c, 1); Emit(0xfe09, 1); Emit(0xfe04); Emit(0x3a, mixed);
            Emit(-1, done); Emit(0x20, 1); Emit(0x2a);
            Emit(-1, miss); Emit(0x20, 0); Emit(0x2a);
            return method;
        }

        int NumericMethodGuard(Layout layout, int states)
        {
            var key = (layout.Type, states);
            if (numericMethodGuards.TryGetValue(key, out int method)) return method;
            ReferenceLayoutGuards();
            if (methodMatch == 0)
                methodMatch = plan.Method(6, runtime, "MlirClassProjectionMethod", -5, [-5, -5, -4, -4]);
            method = plan.Method(5, layout.Type, "__guard_numeric_array_method" + numericMethodGuards.Count,
                -5, [-5, -5, -4, -4], 0x93);
            numericMethodGuards.Add(key, method);
            plan.Inline(method);
            plan.Local(method, layout.Type);
            void Emit(int op, int operand = 0) => plan.Instruction(method, op, operand);
            Emit(0xfe09, 0); Emit(0x75, layout.Type); Emit(0xfe0e, 0);
            Emit(0xfe0c, 0); Emit(0x39, 2);
            Emit(0xfe09, 1); Emit(0x39, 1);
            // A token for the same type carries both the previously proved
            // field states and owner. The loop does not call source code.
            Emit(0xfe0c, 0); Emit(0xfe09, 1); Emit(0x28, layoutMatch); Emit(0x39, 1);
            Emit(0xfe09, 1); Emit(0x2a);
            Emit(-1, 1);
            Emit(0xfe0c, 0); Emit(0x20, states); Emit(0x20, 0); Emit(0x28, stateCheck); Emit(0x39, 2);
            Emit(0xfe0c, 0); Emit(0xfe09, 1); Emit(0xfe09, 2); Emit(0xfe09, 3); Emit(0x28, methodMatch); Emit(0x2a);
            Emit(-1, 2); Emit(0x28, getUndefined); Emit(0x2a);
            return method;
        }

        int RowGuard(Layout layout, int states, int strings, int booleans)
        {
            var key = (layout.Type, states, strings, booleans);
            if (rowGuards.TryGetValue(key, out int method)) return method;
            if (stateCheck == 0)
                stateCheck = plan.Method(6, baseType, "HasDefinedClassFields", -2, [-6, -6], flags: 1);
            method = plan.Method(5, layout.Type, "__guard_array_row" + rowGuards.Count, -2, [-5], 0x93);
            plan.Inline(method);
            rowGuards.Add(key, method);
            plan.Local(method, layout.Type);
            void Emit(int op, int operand = 0) => plan.Instruction(method, op, operand);
            Emit(0xfe09, 0); Emit(0x75, layout.Type); Emit(0xfe0e, 0);
            Emit(0xfe0c, 0); Emit(0x39, 1);
            Emit(0xfe0c, 0); Emit(0x20, states); Emit(0x20, 0); Emit(0x28, stateCheck); Emit(0x39, 1);
            for (int i = 0; i < layout.Fields.Length; i++) {
                int bit = 1 << i;
                if (((strings | booleans) & bit) == 0 || layout.Defaults[i] != null) continue;
                Emit(0xfe0c, 0); Emit(0x7b, layout.Fields[i]);
                Emit(0x75, (strings & bit) != 0 ? text : BoxedBoolean()); Emit(0x39, 1);
            }
            Emit(0x20, 1); Emit(0x2a);
            Emit(-1, 1); Emit(0x20, 0); Emit(0x2a);
            return method;
        }

        int Project(Layout layout, int slot, Kind kind)
        {
            var key = (layout.Type, slot, kind);
            if (projections.TryGetValue(key, out int method)) return method;
            method = plan.Method(5, layout.Type, "__project_array_field" + projections.Count, new Storage(kind).IlType, [-5], 0x93);
            plan.Inline(method);
            projections.Add(key, method);
            if (layout.Defaults[slot] is { } literal) LoadDeferredField(method, literal, boxed: false);
            else {
                plan.Instruction(method, 0xfe09, 0);
                plan.Instruction(method, 0x74, layout.Type);
                plan.Instruction(method, 0x7b, layout.Fields[slot]);
                if (kind == Kind.String) plan.Instruction(method, 0x74, text);
                if (kind == Kind.Boolean) plan.Instruction(method, 0xa5, BoxedBoolean());
            }
            plan.Instruction(method, 0x2a);
            return method;
        }

        int BoxedBoolean() => boxedBoolean != 0 ? boxedBoolean :
            boxedBoolean = plan.Ref("System.Runtime", "System", "Boolean", valueType: true);
    }
}
