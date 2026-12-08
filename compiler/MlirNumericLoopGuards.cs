using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    ILookup<int, int> loopLocalUses;

    ILookup<int, int> LoopLocalUses => loopLocalUses ??= Enumerable.Range(1, compiler.node_store.count())
        .Where(id => get_node(id, compiler) is { symbol: not 0, kind: NodeKind.Name or NodeKind.Binding or NodeKind.Variable })
        .ToLookup(id => get_node(id, compiler).symbol);

    sealed partial class Body
    {
        readonly HashSet<int> definedLoopLocals = [];

        int GuardedLoopLocal(int id, Node loop)
        {
            if (loop.kind != NodeKind.For || loop.right == 0 || protectedScope != null ||
                function is { right: not 0 } or { internal_continuation: true } ||
                owner.captures.OwnedIntegerConstructions.Count == 0) return 0;
            int declaration = il_loop_binding(id, C);
            if (declaration == 0 || N(declaration) is not { kind: NodeKind.Variable, symbol: not 0, left: not 0,
                    constant: false } local || !owner.captures.Declarations.TryGetValue(declaration, out var binding) ||
                binding.Scope != id || binding.IsVar || binding.IsParameter || Captured(local.symbol) ||
                !initialized.Contains(local.symbol) || !slots.TryGetValue(local.symbol, out var slot) ||
                owner.StorageType(slot) != "f64") return 0;

            var test = N(loop.right);
            if (!EagerBinary(test, loop.right) || owner.Op(test) is not ("<" or "<=" or ">" or ">=") ||
                !IsLocal(test.left) && !IsLocal(test.right)) return 0;

            int symbol = local.symbol;
            var parents = owner.captures.Parents;
            foreach (int nodeId in owner.LoopLocalUses[symbol])
            {
                var node = N(nodeId);
                if (node.kind is NodeKind.Binding or NodeKind.Variable && nodeId != declaration) return 0;
                if (node.kind != NodeKind.Name) continue;
                bool target = true;
                for (int child = nodeId, parent = parents.at(child); parent != 0;
                    child = parent, parent = parents.at(parent))
                {
                    if (parent == loop.third || parent == declaration || parent == id) break;
                    var context = N(parent);
                    // A write to array[local] reads local without assigning it.
                    if (context.kind is NodeKind.Property or NodeKind.Index) target = false;
                    if (context.kind == NodeKind.Destructure ||
                        target && child == context.left && context.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForIn or NodeKind.ForOf)
                        return 0;
                }
            }
            return symbol;

            bool IsLocal(int expression) => N(expression) is { kind: NodeKind.Name } name && name.symbol == local.symbol;
        }

        bool EmitGuardedLoopCondition(Node test, string body, string done)
        {
            using var source = AtSource(test);
            var left = Expression(test.left);
            var right = Expression(test.right);
            var condition = BinaryValues(test, left, right);
            Line($"cf.cond_br {condition.Name}, ^{body}, ^{done}");
            terminated = true;
            // Ordered floating-point comparisons cannot succeed with undefined,
            // which BinaryValues presents to the comparison as NaN.
            return left.Type == "f64" && right.Type == "f64";
        }
    }
}
