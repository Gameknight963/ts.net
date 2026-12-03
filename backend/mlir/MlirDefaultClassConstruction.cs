namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    sealed partial class ClassStorageEmitter
    {
        static readonly MlirExternalBinding DefaultConstructionBinding = new("Tsnet.Runtime", "", "Js", "MlirConstructClassWithDefaults");
        readonly Dictionary<int, int> defaultConstructors = [];
        int constructionPrototype, initializeClass;

        internal bool TryDefaultConstruction(Function target, MlirOperation call, Dictionary<int, MlirOperation> definitions,
            IReadOnlyDictionary<string, MlirExternalBinding>? bindings, out int method, out int[] arguments)
        {
            method = 0;
            arguments = [];
            if (!target.Source.Blocks.IsEmpty || bindings == null || !bindings.TryGetValue(target.Name, out var binding) ||
                binding != DefaultConstructionBinding) return false;
            if (target.Output != new Storage(Kind.Value) || target.Inputs.Length != 20 ||
                target.Inputs[0] != new Storage(Kind.Value) ||
                target.Inputs.Skip(1).Take(4).Any(input => input != new Storage(Kind.Double)) ||
                target.Inputs.Skip(5).Take(4).Any(input => input != new Storage(Kind.Value)) ||
                target.Inputs.Skip(9).Take(2).Any(input => input != new Storage(Kind.Int32)) ||
                target.Inputs.Skip(11).Take(4).Any(input => input != new Storage(Kind.String)) ||
                !HasDefaultSignature(target.Inputs, 15) ||
                FindLayout(call, definitions, 9) is not { } layout || !layout.Defaults.Any(value => value != null))
                throw Unsupported("Invalid default class construction layout");

            var physicalSlots = Enumerable.Range(0, layout.Fields.Length).Where(i => layout.Fields[i] != 0).ToArray();
            bool IsReference(int index) => (layout.References & (1 << index)) != 0;
            arguments = [call.Operands[0], .. physicalSlots.Select(i => call.Operands[i + (IsReference(i) ? 5 : 1)])];
            if (defaultConstructors.TryGetValue(layout.Type, out method)) return true;
            if (initializeClass == 0) {
                constructionPrototype = plan.Method(6, runtime, "MlirDirectClassPrototype", -5, [-5]);
                initializeClass = plan.Method(6, baseType, "InitializeDirectClass", -1, [-5, -6], flags: 1);
            }
            if (getUndefined == 0) getUndefined = plan.Method(6, runtime, "GetUndefined", -5, []);
            method = plan.Method(5, layout.Type, "__construct_with_defaults", -5,
                [-5, .. physicalSlots.Select(i => IsReference(i) ? -5 : -3)], 0x93);
            defaultConstructors.Add(layout.Type, method);
            plan.Inline(method);
            int body = method;
            void Emit(int op, int operand = 0) => plan.Instruction(body, op, operand);
            // The source intrinsic proves the exact literal constructor recipe.
            // This guard checks that its owner uses the matching generated layout.
            Emit(0xfe09, 0); Emit(0x28, constructionPrototype); Emit(0x75, layout.Type); Emit(0x39, 1);
            Emit(0x73, layout.Constructor);
            for (int i = 0; i < physicalSlots.Length; i++) {
                Emit(0x25); Emit(0xfe09, i + 1); Emit(0x7d, layout.Fields[physicalSlots[i]]);
            }
            Emit(0x25); Emit(0xfe09, 0); Emit(0x20, (1 << (layout.Fields.Length * 2)) - 1);
            Emit(0x28, initializeClass); Emit(0x2a);
            Emit(-1, 1); Emit(0x28, getUndefined); Emit(0x2a);
            return true;
        }
    }
}
