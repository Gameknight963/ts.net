using System.Reflection;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    sealed partial class ClassStorageEmitter
    {
        static readonly MlirExternalBinding NumericMethodSumBinding = new("Tsnet.Runtime", "", "Js", "MlirSumNumericClassMethod");
        readonly Dictionary<(int Layout, int Slot), int> numericMethodSums = [];
        int numericSumResult, doubleReference;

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
                FindLayout(call, definitions, layoutStart) is not { } layout ||
                !definitions.TryGetValue(call.Operands[5], out var index) || index.Name != "arith.constant" ||
                index.Attributes.SingleOrDefault(attribute => Text(attribute.NameHex) == "value")?.Value
                    is not { Kind: "integer", Width: 32 } slotValue || Bits(slotValue) >= (ulong)layout.Fields.Length)
                throw Unsupported("Invalid class method sum layout");
            int slot = (int)Bits(slotValue);
            string? Name(int operand) => definitions.TryGetValue(call.Operands[operand], out var value) &&
                value.Name == "tsnet.string_constant"
                    ? value.Attributes.SingleOrDefault(attribute => Text(attribute.NameHex) == "value")?.Value.Hex : null;
            if (layout.Fields[slot] == 0 || (layout.References & (1 << slot)) != 0 ||
                Name(4) is not { } field || field != Name(layoutStart + 2 + slot))
                throw Unsupported("Invalid class method sum field");
            operation = NumericMethodSum(layout, slot);
            return true;
        }

        int NumericMethodSum(Layout layout, int slot)
        {
            var key = (layout.Type, slot);
            if (numericMethodSums.TryGetValue(key, out int method)) return method;
            int guard = NumericMethodGuard(layout, 3 << (2 * slot));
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
            Work(0xfe0c, 0); Work(0xfe0c, 2); Work(0x7b, layout.Fields[slot]); Work(0x58); Work(0xfe0e, 0);
            Work(0xfe0c, 1); Work(0x20, 1); Work(0x58); Work(0xfe0e, 1);
            Work(-1, test); Work(0xfe0c, 1); Work(0xfe09, 1); Work(0xfe04); Work(0x3a, visit);
            Work(-1, finished);
            Work(0xfe09, 4); Work(0xfe0c, 0); Work(0x57); Work(0xfe0c, 1); Work(0x2a);

            method = plan.Method(5, layout.Type, "__try_sum_class_method" + slot, -10, [-7, -6, -3, -4, -4], 0x93);
            numericMethodSums.Add(key, method);
            plan.Local(method, -5); // validated layout header
            plan.Local(method, -3); // sum
            plan.Local(method, -6); // next row
            plan.Local(method, -5); // row requiring validation
            void Emit(int op, int operand = 0) => plan.Instruction(method, op, operand);
            const int empty = 4, missing = 5, continueCheck = 6, complete = 7;
            Emit(0xfe09, 0); Emit(0x39, missing);
            Emit(0xfe09, 1); Emit(0x39, empty);
            Emit(0xfe09, 1); Emit(0xfe09, 0); Emit(0x8e); Emit(0x69); Emit(0xfe03); Emit(0x3a, missing);
            Emit(0xfe09, 0); Emit(0x20, 0); Emit(0x9a); Emit(0x14); Emit(0xfe09, 3); Emit(0xfe09, 4);
            Emit(0x28, guard); Emit(0xfe0e, 0);
            Emit(0xfe0c, 0); Emit(0x28, getUndefined); Emit(0xfe01); Emit(0x3a, missing);
            Emit(0xfe09, 0); Emit(0xfe09, 1); Emit(0xfe09, 2); Emit(0xfe0c, 0); Emit(0xfe0d, 1);
            Emit(0x28, worker); Emit(0xfe0e, 2);

            // A different shared header may still describe a valid row. Keep
            // the sum already computed and validate the remaining rows.
            Emit(-1, continueCheck);
            Emit(0xfe0c, 2); Emit(0xfe09, 1); Emit(0xfe04); Emit(0x39, complete);
            Emit(0xfe09, 0); Emit(0xfe0c, 2); Emit(0x9a); Emit(0xfe0e, 3);
            Emit(0xfe0c, 3); Emit(0xfe0c, 0); Emit(0xfe09, 3); Emit(0xfe09, 4);
            Emit(0x28, guard); Emit(0xfe0e, 0);
            Emit(0xfe0c, 0); Emit(0x28, getUndefined); Emit(0xfe01); Emit(0x3a, missing);
            Emit(0xfe0c, 1); Emit(0xfe0c, 3); Emit(0x74, layout.Type); Emit(0x7b, layout.Fields[slot]);
            Emit(0x58); Emit(0xfe0e, 1);
            Emit(0xfe0c, 2); Emit(0x20, 1); Emit(0x58); Emit(0xfe0e, 2); Emit(0x38, continueCheck);
            Emit(-1, complete);
            Emit(0xfe0c, 1); Emit(0x20, 1); Emit(0x28, numericSumResult); Emit(0x2a);
            Emit(-1, empty); Emit(0xfe09, 2); Emit(0x20, 1); Emit(0x28, numericSumResult); Emit(0x2a);
            Emit(-1, missing); plan.Number(method, 0); Emit(0x20, 0); Emit(0x28, numericSumResult); Emit(0x2a);
            return method;
        }
    }
}
