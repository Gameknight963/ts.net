namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    sealed partial class ClassStorageEmitter
    {
        readonly Dictionary<(int Layout, int States, int Strings, int Booleans), int> rowGuards = [];
        readonly Dictionary<(int Layout, int Slot, Kind Kind), int> projections = [];
        int stateCheck, boxedBoolean;

        internal bool TryProjection(Function target, MlirOperation call, Dictionary<int, MlirOperation> definitions,
            IReadOnlyDictionary<string, MlirExternalBinding>? bindings, out int operation)
        {
            operation = 0;
            if (!target.Source.Blocks.IsEmpty || bindings == null || !bindings.TryGetValue(target.Name, out var binding) ||
                binding.Assembly != "Tsnet.Runtime" || binding.Namespace != "" || binding.Type != "Js") return false;
            bool guard = binding.Method == "MlirCheckClassRow";
            Kind result = binding.Method switch {
                "MlirCheckClassRow" or "MlirProjectClassBoolean" => Kind.Boolean,
                "MlirProjectClassNumber" => Kind.Double,
                "MlirProjectClassString" => Kind.String,
                _ => Kind.Void
            };
            if (result == Kind.Void) return false;
            int metadataStart = guard ? 4 : 2;
            if (target.Output != new Storage(result) || target.Inputs.Length != metadataStart + 6 ||
                target.Inputs[0] != new Storage(Kind.Value) ||
                target.Inputs.Skip(1).Take(metadataStart + 1).Any(s => s != new Storage(Kind.Int32)) ||
                target.Inputs.Skip(metadataStart + 2).Any(s => s != new Storage(Kind.String)) ||
                FindLayout(call, definitions, metadataStart) is not { } layout)
                throw Unsupported("Invalid class projection layout");

            int Constant(int index)
            {
                if (!definitions.TryGetValue(call.Operands[index], out var definition) || definition.Name != "arith.constant" ||
                    definition.Attributes.SingleOrDefault(a => Text(a.NameHex) == "value")?.Value is not { Kind: "integer", Width: 32 } value ||
                    Bits(value) > int.MaxValue) throw Unsupported("Invalid class projection operand");
                return (int)Bits(value);
            }

            if (guard) {
                int states = Constant(1), strings = Constant(2), booleans = Constant(3);
                if (states <= 0 || states >= 1 << (layout.Fields.Length * 2) ||
                    ((strings | booleans) & ~layout.References) != 0 || (strings & booleans) != 0)
                    throw Unsupported("Invalid class projection masks");
                operation = RowGuard(layout, states, strings, booleans);
            } else {
                int slot = Constant(1);
                if ((uint)slot >= layout.Fields.Length ||
                    ((layout.References & (1 << slot)) != 0) != (result != Kind.Double))
                    throw Unsupported("Invalid class projection slot");
                operation = Project(layout, slot, result);
            }
            return true;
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
                if (((strings | booleans) & bit) == 0) continue;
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
            plan.Instruction(method, 0xfe09, 0);
            plan.Instruction(method, 0x74, layout.Type);
            plan.Instruction(method, 0x7b, layout.Fields[slot]);
            if (kind == Kind.String) plan.Instruction(method, 0x74, text);
            if (kind == Kind.Boolean) plan.Instruction(method, 0xa5, BoxedBoolean());
            plan.Instruction(method, 0x2a);
            return method;
        }

        int BoxedBoolean() => boxedBoolean != 0 ? boxedBoolean :
            boxedBoolean = plan.Ref("System.Runtime", "System", "Boolean", valueType: true);
    }
}
