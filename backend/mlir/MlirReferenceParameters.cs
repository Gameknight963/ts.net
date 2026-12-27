using System.Collections.Immutable;
using System.Reflection;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    internal static void CheckReferenceParameters(MlirModuleSnapshot module,
        IReadOnlyDictionary<string, MlirMethodExport>? exports,
        IReadOnlyDictionary<string, MlirExternalBinding>? bindings, bool afterOptimization = false)
    {
        foreach (MlirFunction function in module.Functions)
        {
            if (function.Blocks.IsEmpty) continue;
            MlirMethodExport? method = exports?.GetValueOrDefault(Text(function.NameHex));
            bool returnsReference = function.Outputs is [{ Kind: "clr_array_ref" }];
            if (returnsReference && method == null) throw Unsupported("Only CLR exports can return managed references");
            Dictionary<int, MlirOperation> origins = [];
            HashSet<int> readOnly = [];
            foreach (MlirOperation op in Operations(function.Blocks))
            {
                if (op.Results is not [{ Type.Kind: "clr_array_ref" } result]) continue;
                origins.Add(result.Id, op);
                if (op.Name != "func.call") continue;
                string name = Callee(op);
                MlirMethodExport target = exports?.GetValueOrDefault(name) ?? bindings?.GetValueOrDefault(name)?.ClrCall?.Definition
                    ?? throw Unsupported("Unknown CLR reference result");
                if (target.ReadOnlyReturn) readOnly.Add(result.Id);
            }
            if (returnsReference || readOnly.Count != 0)
            {
                foreach (MlirOperation op in Operations(function.Blocks))
                {
                    if (returnsReference && op.Name == "func.return")
                        CheckEscape(op.Operands.Single(), []);
                    for (int i = 0; i < op.Operands.Length; i++)
                    {
                        if (!readOnly.Contains(op.Operands[i])) continue;
                        if (op.Name == "memref.load" && i == 0 || op.Name == "func.return" && method?.ReadOnlyReturn == true ||
                            op.Name == "func.call" && Direction(op, i) == ParameterAttributes.In) continue;
                        throw Unsupported("Cannot use a readonly result as a writable reference");
                    }
                }
            }

            // A returned reference may alias any byref input, including a
            // constrained receiver. Check all sources through nested calls.
            void CheckEscape(int id, HashSet<int> visited)
            {
                if (!visited.Add(id)) return;
                if (origins.TryGetValue(id, out MlirOperation? origin))
                {
                    if (origin.Name != "func.call") throw Unsupported("Cannot return a CLR reference to a local or out parameter");
                    // Span indexing aliases the underlying buffer. The compiler
                    // checked its lifetime when the span was constructed.
                    MlirClrCall? call = bindings?.GetValueOrDefault(Callee(origin))?.ClrCall;
                    int first = call is { StructReceiver: true, Definition.SpanElement: true } ? 1 : 0;
                    for (int i = first; i < origin.Operands.Length; i++)
                    {
                        int input = origin.Operands[i];
                        if (origins.ContainsKey(input) || function.Blocks[0].Arguments.Any(a => a.Id == input && a.Type.Kind == "clr_array_ref"))
                            CheckEscape(input, visited);
                    }
                    return;
                }
                for (int i = 0; i < function.Blocks[0].Arguments.Length; i++)
                {
                    if (function.Blocks[0].Arguments[i].Id != id) continue;
                    if (i < method!.ReceiverCount) throw Unsupported("Cannot return a CLR reference into a struct receiver");
                    ParameterAttributes direction = method.Parameters[i - method.ReceiverCount].Direction;
                    if (direction == ParameterAttributes.Out) break;
                    if (direction == ParameterAttributes.In && !method.ReadOnlyReturn)
                        throw Unsupported("Cannot return a writable reference to an in parameter");
                    return;
                }
                throw Unsupported("Cannot return a CLR reference to a local or out parameter");
            }

            if (method == null || afterOptimization) continue;
            if (method.ReadOnlyReceiver)
                CheckRegion(function.Blocks, new("this", "", Direction: ParameterAttributes.In),
                    function.Blocks[0].Arguments[0].Id, method.ReadOnlyReturn);
            for (int i = 0; i < method.Parameters.Length; i++)
            {
                MlirExportParameter parameter = method.Parameters[i];
                if (parameter.Direction == ParameterAttributes.None) continue;
                int slot = function.Blocks[0].Arguments[i + method.ReceiverCount].Id;
                CheckRegion(function.Blocks, parameter, slot, method.ReadOnlyReturn);
            }
        }

        static string Callee(MlirOperation operation) =>
            Text(operation.Attributes.Single(a => Text(a.NameHex) == "callee").Value.Hex);

        ParameterAttributes Direction(MlirOperation operation, int index)
        {
            string name = Callee(operation);
            if (exports?.GetValueOrDefault(name) is MlirMethodExport local)
                return index < local.ReceiverCount
                    ? local.ReadOnlyReceiver ? ParameterAttributes.In : ParameterAttributes.None
                    : local.Parameters[index - local.ReceiverCount].Direction;
            if (bindings?.GetValueOrDefault(name)?.ClrCall is not MlirClrCall call) return ParameterAttributes.None;
            if (index == 0 && call.StructReceiver && (call.Definition.ReadOnlyReceiver || call.Member == ClrMember.FieldGet))
                return ParameterAttributes.In;
            if (call.HasReceiver) index -= call.NeedsReceiverSnapshot ? 2 : 1;
            return index < 0 ? ParameterAttributes.None : call.Definition.Parameters[index].Direction;
        }

        // A slot cannot be rebound. Once an out parameter has been written,
        // the rest of that path is safe. Visit only paths still missing a write.
        void CheckRegion(ImmutableArray<MlirBlock> blocks, MlirExportParameter parameter, int slot, bool readOnlyReturn)
        {
            if (blocks.IsEmpty) return;
            bool output = parameter.Direction == ParameterAttributes.Out;
            Dictionary<int, MlirBlock> remaining = blocks.ToDictionary(block => block.Id);
            Stack<int> pending = new();
            pending.Push(blocks[0].Id);
            while (pending.TryPop(out int id))
            {
                if (!remaining.Remove(id, out MlirBlock? block)) continue;
                foreach (MlirOperation op in block.Operations)
                {
                    foreach (MlirRegion region in op.Regions) CheckRegion(region.Blocks, parameter, slot, readOnlyReturn);
                    if (output && op.Name == "func.return")
                        throw Unsupported($"Assign out parameter '{parameter.Name}' before returning");
                    bool assigned = false;
                    for (int index = 0; index < op.Operands.Length; index++)
                    {
                        if (op.Operands[index] != slot) continue;
                        ParameterAttributes access = op.Name switch
                        {
                            "func.return" when readOnlyReturn => ParameterAttributes.In,
                            "memref.load" when index == 0 => ParameterAttributes.In,
                            "memref.store" when index == 1 => ParameterAttributes.Out,
                            "func.call" => Direction(op, index),
                            _ => ParameterAttributes.None
                        };
                        if (parameter.Direction != access)
                            throw Unsupported(output ? $"Assign out parameter '{parameter.Name}' before reading it" :
                                $"Cannot write to in parameter '{parameter.Name}' or pass it by writable reference");
                        assigned = output;
                    }
                    // Check all aliases in one call before counting its output.
                    if (assigned) break;
                    foreach (MlirSuccessor successor in op.Successors) pending.Push(successor.Block);
                }
            }
        }
    }
}
