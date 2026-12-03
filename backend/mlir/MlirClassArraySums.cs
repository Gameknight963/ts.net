using System.Reflection;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    sealed partial class ClassStorageEmitter
    {
        static readonly MlirExternalBinding NumericMethodSumBinding = new("Tsnet.Runtime", "", "Js", "MlirSumNumericClassMethod");
        static readonly MlirExternalBinding StringLengthSumBinding = new("Tsnet.Runtime", "", "Js", "MlirSumClassStringSlots");
        readonly Dictionary<(int Layout, int Slot), int> classFieldSums = [];
        readonly Dictionary<(int Layout, int Slot), int> stringArraySums = [];
        readonly Dictionary<(int Layout, int Slot), int> stringSlotGuards = [];
        int numericSumResult, doubleReference, stringLengthMethod, sumArrayStorage, sumArrayLength, sumDefined, sumPayload;

        internal bool TryNumericMethodSum(Function target, MlirOperation call, Dictionary<int, MlirOperation> definitions,
            IReadOnlyDictionary<string, MlirExternalBinding>? bindings, out int operation)
        {
            operation = 0;
            if (!target.Source.Blocks.IsEmpty || bindings == null || !bindings.TryGetValue(target.Name, out var binding) ||
                binding != NumericMethodSumBinding) return false;
            const int layoutStart = 6;
            Storage[] prefix = [new(Kind.Array, Element: Kind.Value), new(Kind.Int32), new(Kind.Double),
                new(Kind.String), new(Kind.String), new(Kind.Int32), new(Kind.Int32), new(Kind.Int32)];
            if (target.Output != new Storage(Kind.Number) || target.Inputs.Length != layoutStart + 11 ||
                !target.Inputs.Take(prefix.Length).SequenceEqual(prefix) ||
                target.Inputs.Skip(prefix.Length).Take(4).Any(type => type.Kind != Kind.String) ||
                !HasDefaultSignature(target.Inputs, layoutStart + 6) ||
                FindLayout(call, definitions, layoutStart) is not { } layout)
                throw Unsupported("Invalid class method sum layout");
            int slot = SumSlot(layout, call, definitions, layoutStart, stringLength: false);
            operation = ClassFieldSum(layout, slot, stringLength: false);
            return true;
        }

        internal bool TryStringLengthSum(Function target, MlirOperation call, Dictionary<int, MlirOperation> definitions,
            IReadOnlyDictionary<string, MlirExternalBinding>? bindings, out int operation)
        {
            operation = 0;
            if (!target.Source.Blocks.IsEmpty || bindings == null || !bindings.TryGetValue(target.Name, out var binding) ||
                binding != StringLengthSumBinding) return false;
            const int layoutStart = 4;
            Storage[] prefix = [new(Kind.Value), new(Kind.Number), new(Kind.String), new(Kind.Int32),
                new(Kind.Int32), new(Kind.Int32)];
            if (target.Output != new Storage(Kind.Number) || target.Inputs.Length != layoutStart + 11 ||
                !target.Inputs.Take(prefix.Length).SequenceEqual(prefix) ||
                target.Inputs.Skip(prefix.Length).Take(4).Any(type => type.Kind != Kind.String) ||
                !HasDefaultSignature(target.Inputs, layoutStart + 6) ||
                FindLayout(call, definitions, layoutStart) is not { } layout)
                throw Unsupported("Invalid string length sum layout");
            int slot = SumSlot(layout, call, definitions, layoutStart, stringLength: true);
            operation = StringArraySum(layout, slot);
            return true;
        }

        static int SumSlot(Layout layout, MlirOperation call, Dictionary<int, MlirOperation> definitions,
            int layoutStart, bool stringLength)
        {
            if (!definitions.TryGetValue(call.Operands[layoutStart - 1], out var index) || index.Name != "arith.constant" ||
                index.Attributes.SingleOrDefault(attribute => Text(attribute.NameHex) == "value")?.Value
                    is not { Kind: "integer", Width: 32 } slotValue || Bits(slotValue) >= (ulong)layout.Fields.Length)
                throw Unsupported("Invalid class sum slot");
            int slot = (int)Bits(slotValue);
            string? Name(int operand) => definitions.TryGetValue(call.Operands[operand], out var value) &&
                value.Name == "tsnet.string_constant"
                    ? value.Attributes.SingleOrDefault(attribute => Text(attribute.NameHex) == "value")?.Value.Hex : null;
            if (layout.Fields[slot] == 0 || ((layout.References & (1 << slot)) != 0) != stringLength ||
                Name(layoutStart - 2) is not { } field || field != Name(layoutStart + 2 + slot))
                throw Unsupported("Invalid class sum field");
            return slot;
        }

        int ClassFieldSum(Layout layout, int slot, bool stringLength)
        {
            var key = (layout.Type, slot);
            if (classFieldSums.TryGetValue(key, out int method)) return method;
            int guard = stringLength ? StringSlotLayoutGuard(layout, slot) : NumericMethodGuard(layout, 3 << (2 * slot));
            if (numericSumResult == 0)
                numericSumResult = plan.Method(6, runtime, "MlirNumberPack", -10, [-3, -2]);
            if (doubleReference == 0) doubleReference = plan.ByReference(-3);
            // Method lookup stays in the caller so the JIT can keep the sum
            // in a register throughout this field-only loop.
            int worker = plan.Method(5, layout.Type, "__sum_class_field" + slot, -6, [-7, -6, -3, -5, doubleReference], 0x91);
            plan.MethodImplementation(worker, MethodImplAttributes.NoInlining | MethodImplAttributes.AggressiveOptimization);
            plan.Local(worker, -3); // sum
            plan.Local(worker, -6); // index
            plan.Local(worker, layout.Type); // current row
            if (stringLength) plan.Local(worker, -4);
            void Work(int op, int operand = 0) => plan.Instruction(worker, op, operand);
            const int test = 1, visit = 2, finished = 3;
            Work(0xfe09, 2); Work(0xfe0e, 0);
            Work(0x20, 0); Work(0xfe0e, 1);
            Work(0xfe09, 1); Work(0xfe09, 0); Work(0x8e); Work(0x69); Work(0xfe03); Work(0x3a, finished);
            Work(0x38, test);
            Work(-1, visit);
            Work(0xfe09, 0); Work(0xfe0c, 1); Work(0x9a); Work(0x75, layout.Type); Work(0xfe0e, 2);
            Work(0xfe0c, 2); Work(0x39, finished);
            Work(0xfe0c, 2); Work(0xfe09, 3); Work(0x28, layoutMatch); Work(0x39, finished);
            AddField(worker, layout, slot, sum: 0, row: 2, stringSlot: 3, typedRow: true, stringLength, finished);
            Work(0xfe0c, 1); Work(0x20, 1); Work(0x58); Work(0xfe0e, 1);
            Work(-1, test); Work(0xfe0c, 1); Work(0xfe09, 1); Work(0xfe04); Work(0x3a, visit);
            Work(-1, finished);
            Work(0xfe09, 4); Work(0xfe0c, 0); Work(0x57); Work(0xfe0c, 1); Work(0x2a);

            int[] args = stringLength ? [-7, -6, -3] : [-7, -6, -3, -4, -4];
            method = plan.Method(5, layout.Type, (stringLength ? "__try_sum_string_lengths" : "__try_sum_class_method") + slot, -10, args, 0x93);
            classFieldSums.Add(key, method);
            plan.Local(method, -5); // validated layout header
            plan.Local(method, -3); // sum
            plan.Local(method, -6); // next row
            plan.Local(method, stringLength ? layout.Type : -5); // row requiring validation
            if (stringLength) plan.Local(method, -4);
            void Emit(int op, int operand = 0) => plan.Instruction(method, op, operand);
            void MethodNames() { if (!stringLength) { Emit(0xfe09, 3); Emit(0xfe09, 4); } }
            const int empty = 4, missing = 5, continueCheck = 6, complete = 7;
            Emit(0xfe09, 0); Emit(0x39, missing);
            Emit(0xfe09, 1); Emit(0x39, empty);
            Emit(0xfe09, 1); Emit(0xfe09, 0); Emit(0x8e); Emit(0x69); Emit(0xfe03); Emit(0x3a, missing);
            Emit(0xfe09, 0); Emit(0x20, 0); Emit(0x9a);
            if (!stringLength) Emit(0x14);
            MethodNames();
            Emit(0x28, guard); Emit(0xfe0e, 0);
            Emit(0xfe0c, 0); Emit(0x28, getUndefined); Emit(0xfe01); Emit(0x3a, missing);
            Emit(0xfe09, 0); Emit(0xfe09, 1); Emit(0xfe09, 2); Emit(0xfe0c, 0); Emit(0xfe0d, 1);
            Emit(0x28, worker); Emit(0xfe0e, 2);

            if (stringLength)
            {
                // If the shared layout ends at the first row, use the
                // existing mixed-layout path instead of this worker.
                Emit(0xfe0c, 2); Emit(0x20, 1); Emit(0xfe01); Emit(0x39, continueCheck);
                Emit(0xfe0c, 2); Emit(0xfe09, 1); Emit(0xfe04); Emit(0x3a, missing);
            }
            // A different shared header may still describe a valid row. Keep
            // the sum already computed and validate the remaining rows.
            Emit(-1, continueCheck);
            Emit(0xfe0c, 2); Emit(0xfe09, 1); Emit(0xfe04); Emit(0x39, complete);
            Emit(0xfe09, 0); Emit(0xfe0c, 2); Emit(0x9a);
            if (stringLength) Emit(0x75, layout.Type);
            Emit(0xfe0e, 3);
            Emit(0xfe0c, 3);
            if (stringLength)
            {
                // String length only needs an own field with a string value.
                // Different owners need no method or shared-header check.
                Emit(0x39, missing); Emit(0xfe0c, 3);
                Emit(0x20, 3 << (2 * slot)); Emit(0x20, 0); Emit(0x28, stateCheck); Emit(0x39, missing);
            }
            else
            {
                Emit(0xfe0c, 0); MethodNames();
                Emit(0x28, guard); Emit(0xfe0e, 0);
                Emit(0xfe0c, 0); Emit(0x28, getUndefined); Emit(0xfe01); Emit(0x3a, missing);
            }
            AddField(method, layout, slot, sum: 1, row: 3, stringSlot: 4, typedRow: stringLength, stringLength, missing);
            Emit(0xfe0c, 2); Emit(0x20, 1); Emit(0x58); Emit(0xfe0e, 2); Emit(0x38, continueCheck);
            Emit(-1, complete);
            Emit(0xfe0c, 1); Emit(0x20, 1); Emit(0x28, numericSumResult); Emit(0x2a);
            Emit(-1, empty); Emit(0xfe09, 2); Emit(0x20, 1); Emit(0x28, numericSumResult); Emit(0x2a);
            Emit(-1, missing); plan.Number(method, 0); Emit(0x20, 0); Emit(0x28, numericSumResult); Emit(0x2a);
            return method;
        }

        void AddField(int method, Layout layout, int slot, int sum, int row, int stringSlot,
            bool typedRow, bool stringLength, int missing)
        {
            void Emit(int op, int operand = 0) => plan.Instruction(method, op, operand);
            if (!stringLength) Emit(0xfe0c, sum);
            Emit(0xfe0c, row);
            if (!typedRow) Emit(0x74, layout.Type);
            Emit(0x7b, layout.Fields[slot]);
            if (stringLength)
            {
                if (stringLengthMethod == 0) stringLengthMethod = plan.Method(6, text, "get_Length", -6, [], flags: 1);
                // Matching headers prove presence, but a reference slot may
                // have been assigned a non-string value without changing it.
                Emit(0x75, text); Emit(0xfe0e, stringSlot);
                Emit(0xfe0c, stringSlot); Emit(0x39, missing);
                Emit(0xfe0c, sum); Emit(0xfe0c, stringSlot);
                Emit(0x6f, stringLengthMethod); Emit(0x6c);
            }
            Emit(0x58); Emit(0xfe0e, sum);
        }

        int StringSlotLayoutGuard(Layout layout, int slot)
        {
            var key = (layout.Type, slot);
            if (stringSlotGuards.TryGetValue(key, out int method)) return method;
            ReferenceLayoutGuards();
            method = plan.Method(5, layout.Type, "__guard_string_slot_layout" + slot, -5, [-5], 0x91);
            stringSlotGuards.Add(key, method);
            plan.Inline(method);
            plan.Local(method, layout.Type);
            plan.Local(method, -5);
            void Emit(int op, int operand = 0) => plan.Instruction(method, op, operand);
            const int missing = 2;
            Emit(0xfe09, 0); Emit(0x75, layout.Type); Emit(0xfe0e, 0); Emit(0xfe0c, 0); Emit(0x39, missing);
            Emit(0xfe0c, 0); Emit(0x28, layoutToken); Emit(0xfe0e, 1); Emit(0xfe0c, 1); Emit(0x39, missing);
            Emit(0xfe0c, 0); Emit(0x20, 3 << (2 * slot)); Emit(0x20, 0); Emit(0x28, stateCheck); Emit(0x39, missing);
            Emit(0xfe0c, 1); Emit(0x2a);
            Emit(-1, missing); Emit(0x28, getUndefined); Emit(0x2a);
            return method;
        }

        int StringArraySum(Layout layout, int slot)
        {
            var key = (layout.Type, slot);
            if (stringArraySums.TryGetValue(key, out int method)) return method;
            int sum = ClassFieldSum(layout, slot, stringLength: true);
            if (sumArrayStorage == 0)
            {
                sumArrayStorage = plan.Method(6, runtime, "TryClassArrayStorage", -7, [-5]);
                sumArrayLength = plan.Method(6, runtime, "ClassArrayLength", -6, [-5]);
                sumDefined = plan.Method(6, runtime, "MlirNumberDefined", -2, [-10]);
                sumPayload = plan.Method(6, runtime, "MlirNumberPayload", -3, [-10]);
            }
            method = plan.Method(5, layout.Type, "__sum_string_array" + slot, -10, [-5, -10], 0x93);
            stringArraySums.Add(key, method);
            plan.Local(method, -7);
            void Emit(int op, int operand = 0) => plan.Instruction(method, op, operand);
            const int missing = 1;
            Emit(0xfe09, 1); Emit(0x28, sumDefined); Emit(0x39, missing);
            Emit(0xfe09, 0); Emit(0x28, sumArrayStorage); Emit(0xfe0e, 0); Emit(0xfe0c, 0); Emit(0x39, missing);
            Emit(0xfe0c, 0); Emit(0xfe09, 0); Emit(0x28, sumArrayLength); Emit(0xfe09, 1); Emit(0x28, sumPayload);
            Emit(0x28, sum); Emit(0x2a);
            Emit(-1, missing); plan.Number(method, 0); Emit(0x20, 0); Emit(0x28, numericSumResult); Emit(0x2a);
            return method;
        }
    }
}
