using System.Text;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    sealed class FrameSlots(Plan plan, int runtime, IEnumerable<Function> functions,
        IReadOnlyDictionary<string, MlirExternalBinding>? bindings)
    {
        enum Intrinsic { None, Create, DeclareValue, DeclareNumber, ReadValue, ReadNumber, WriteValue, WriteNumber }
        sealed record Slot(int Index, int Declaration, bool Numeric);
        sealed record Frame(int Parent, int Count, int Block)
        {
            internal readonly Dictionary<int, Slot> Symbols = [];
            internal readonly HashSet<int> Indices = [];
            internal bool Valid = true;
        }

        readonly Dictionary<string, Intrinsic> imports = Imports(functions, bindings);
        readonly Dictionary<Intrinsic, int> helpers = [];
        static readonly string CalleeHex = Convert.ToHexString(Encoding.UTF8.GetBytes("callee"));
        static readonly string ValueHex = Convert.ToHexString(Encoding.UTF8.GetBytes("value"));

        static Dictionary<string, Intrinsic> Imports(IEnumerable<Function> functions,
            IReadOnlyDictionary<string, MlirExternalBinding>? bindings)
        {
            var result = new Dictionary<string, Intrinsic>(StringComparer.OrdinalIgnoreCase);
            if (bindings == null) return result;
            Storage value = new(Kind.Value), number = new(Kind.Number), index = new(Kind.Int32),
                flag = new(Kind.Boolean), noResult = new(Kind.Void);
            foreach (var function in functions)
            {
                if (!function.Source.Blocks.IsEmpty || !bindings.TryGetValue(function.Name, out var binding) ||
                    binding is not { Assembly: "Tsnet.Runtime", Namespace: "", Type: "Js" }) continue;
                var (intrinsic, output, inputs) = binding.Method switch
                {
                    "MlirFrameCreateSlots" => (Intrinsic.Create, value, new[] { value, index }),
                    "MlirFrameDeclareSlot" => (Intrinsic.DeclareValue, noResult, new[] { value, index, index, value, flag, flag }),
                    "MlirFrameDeclareNumberSlot" => (Intrinsic.DeclareNumber, noResult, new[] { value, index, index, number, flag, flag }),
                    "MlirFrameReadValueSlot" => (Intrinsic.ReadValue, value, new[] { value, index, index }),
                    "MlirFrameReadTypedNumberSlot" => (Intrinsic.ReadNumber, number, new[] { value, index, index }),
                    "MlirFrameWriteValueSlot" => (Intrinsic.WriteValue, noResult, new[] { value, index, index, value, flag }),
                    "MlirFrameWriteTypedNumberSlot" => (Intrinsic.WriteNumber, noResult, new[] { value, index, index, number, flag }),
                    _ => (Intrinsic.None, default, Array.Empty<Storage>())
                };
                if (intrinsic != Intrinsic.None && function.Output == output && function.Inputs.SequenceEqual(inputs))
                    result.Add(function.Source.NameHex, intrinsic);
            }
            return result;
        }

        Intrinsic What(MlirOperation operation)
        {
            if (operation.Name == "func.call" &&
                operation.Attributes.FirstOrDefault(attribute => attribute.NameHex.Equals(CalleeHex, StringComparison.OrdinalIgnoreCase))?.Value.Hex is { } name &&
                imports.TryGetValue(name, out var intrinsic)) return intrinsic;
            return Intrinsic.None;
        }

        internal Dictionary<MlirOperation, (int Frame, int Helper)> Find(MlirFunction function)
        {
            Dictionary<MlirOperation, (int Frame, int Helper)> result = new(ReferenceEqualityComparer.Instance);
            if (imports.Count == 0) return result;
            Dictionary<int, int> constants = [];
            List<(MlirOperation Operation, Intrinsic Kind, int Block, int Index)> sites = [];
            foreach (var block in function.Blocks)
                for (int index = 0; index < block.Operations.Length; index++)
                {
                    var operation = block.Operations[index];
                    var kind = What(operation);
                    if (kind != Intrinsic.None) sites.Add((operation, kind, block.Id, index));
                }
            if (!sites.Any(site => site.Kind == Intrinsic.Create)) return result;
            foreach (var block in function.Blocks)
                foreach (var operation in block.Operations)
                    if (operation.Name == "arith.constant" && operation.Results.Length == 1 &&
                        operation.Attributes.FirstOrDefault(attribute => attribute.NameHex.Equals(ValueHex, StringComparison.OrdinalIgnoreCase))?.Value is
                            { Kind: "integer", Width: 32 } literal && Bits(literal) <= int.MaxValue)
                        constants.Add(operation.Results[0].Id, (int)Bits(literal));

            Dictionary<int, Frame> frames = [];
            foreach (var (operation, kind, block, _) in sites)
                if (kind == Intrinsic.Create && constants.TryGetValue(operation.Operands[1], out int count) && count > 0)
                    frames.Add(operation.Results[0].Id, new(operation.Operands[0], count, block));
            if (frames.Count == 0) return result;
            foreach (var (operation, kind, block, index) in sites)
            {
                if (kind is not (Intrinsic.DeclareValue or Intrinsic.DeclareNumber) ||
                    !frames.TryGetValue(operation.Operands[0], out var frame)) continue;
                if (frame.Block != block || !constants.TryGetValue(operation.Operands[1], out int symbol) ||
                    !constants.TryGetValue(operation.Operands[2], out int slot) || slot >= frame.Count ||
                    !frame.Symbols.TryAdd(symbol, new(slot, index, kind == Intrinsic.DeclareNumber)) ||
                    !frame.Indices.Add(slot)) frame.Valid = false;
            }

            foreach (var (operation, kind, block, index) in sites)
            {
                if (kind is not (Intrinsic.ReadValue or Intrinsic.ReadNumber or Intrinsic.WriteValue or Intrinsic.WriteNumber) ||
                    !constants.TryGetValue(operation.Operands[1], out int symbol) ||
                    !constants.TryGetValue(operation.Operands[2], out int slot)) continue;
                int owner = operation.Operands[0];
                bool numeric = kind is Intrinsic.ReadNumber or Intrinsic.WriteNumber;
                while (frames.TryGetValue(owner, out var frame) && frame.Valid)
                {
                    if (frame.Symbols.TryGetValue(symbol, out var declared))
                    {
                        // The frame definition dominates its SSA uses. A
                        // declaration in the creation block runs before exits.
                        if (declared.Index == slot && declared.Numeric == numeric &&
                            (frame.Block != block || declared.Declaration < index))
                            result.Add(operation, (owner, Helper(kind)));
                        break;
                    }
                    // A partially declared frame may still gain a shadowing
                    // symbol. Only skip frames whose own slots are all occupied.
                    if (frame.Symbols.Count != frame.Count ||
                        frame.Block == block && frame.Symbols.Values.Any(entry => entry.Declaration >= index)) break;
                    owner = frame.Parent;
                }
            }
            return result;
        }

        int Helper(Intrinsic kind)
        {
            if (helpers.TryGetValue(kind, out int helper)) return helper;
            helper = kind switch
            {
                Intrinsic.ReadValue => plan.Method(6, runtime, "MlirReadOwnFrameValue", -5, [-5, -6]),
                Intrinsic.ReadNumber => plan.Method(6, runtime, "MlirReadOwnFrameNumber", -10, [-5, -6]),
                Intrinsic.WriteValue => plan.Method(6, runtime, "MlirWriteOwnFrameValue", -1, [-5, -6, -5, -2]),
                Intrinsic.WriteNumber => plan.Method(6, runtime, "MlirWriteOwnFrameNumber", -1, [-5, -6, -10, -2]),
                _ => throw Unsupported("Invalid direct frame slot access")
            };
            helpers.Add(kind, helper);
            return helper;
        }
    }
}
