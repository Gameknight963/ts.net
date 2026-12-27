using System.Collections.Immutable;
using System.Reflection;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    internal static void CheckReferenceParameters(MlirModuleSnapshot module,
        IReadOnlyDictionary<string, MlirMethodExport> exports,
        IReadOnlyDictionary<string, MlirExternalBinding>? bindings)
    {
        foreach (MlirFunction function in module.Functions)
        {
            if (function.Blocks.IsEmpty || !exports.TryGetValue(Text(function.NameHex), out MlirMethodExport? method)) continue;
            for (int i = 0; i < method.Parameters.Length; i++)
            {
                MlirExportParameter parameter = method.Parameters[i];
                if (parameter.Direction == ParameterAttributes.None) continue;
                int slot = function.Blocks[0].Arguments[i].Id;
                CheckRegion(function.Blocks, parameter, slot, method.ReadOnlyReturn);
            }
        }

        ParameterAttributes Direction(MlirOperation operation, int index)
        {
            string name = Text(operation.Attributes.Single(a => Text(a.NameHex) == "callee").Value.Hex);
            if (exports.TryGetValue(name, out MlirMethodExport? local)) return local.Parameters[index].Direction;
            if (bindings?.GetValueOrDefault(name)?.ClrCall is not MlirClrCall call) return ParameterAttributes.None;
            if (call.HasReceiver) index -= call.ReceiverParameter >= 0 ? 2 : 1;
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
