using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        readonly HashSet<int> definedLoopLocals = [];

        int GuardedLoopLocal(Node loop)
        {
            if (loop.kind != NodeKind.For || loop.right == 0 || protectedScope != null ||
                function is { right: not 0 } or { internal_continuation: true } ||
                owner.captures.OwnedIntegerConstructions.Count == 0 && !owner.captures.HasOwnedByteArrays) return 0;
            var test = N(loop.right);
            if (!EagerBinary(test, loop.right) || owner.Op(test) is not ("<" or "<=" or ">" or ">=")) return 0;
            int left = Candidate(test.left);
            return left != 0 ? left : Candidate(test.right);

            int Candidate(int operand)
            {
                if (N(operand) is not { kind: NodeKind.Name, symbol: not 0 } local ||
                    Captured(local.symbol) || owner.captures.LocalArrowCells.ContainsKey(local.symbol) ||
                    definedLoopLocals.Contains(local.symbol) ||
                    !initialized.Contains(local.symbol) || !slots.TryGetValue(local.symbol, out var slot) ||
                    owner.StorageType(slot) != "f64") return 0;
                return WritesLocal(local.symbol) ? 0 : local.symbol;
            }

            bool WritesLocal(int symbol)
            {
                var pending = new Stack<int>();
                var visited = new HashSet<int>();
                pending.Push(loop.right);
                pending.Push(loop.fourth);
                while (pending.TryPop(out int id))
                {
                    if (id == 0 || !visited.Add(id)) continue;
                    var node = N(id);
                    if (node.kind is NodeKind.Function or NodeKind.FunctionValue or NodeKind.Break or NodeKind.Continue) continue;
                    if (node.kind is NodeKind.Variable or NodeKind.Binding && node.symbol == symbol) return true;
                    if (node.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForIn or NodeKind.ForOf &&
                        N(node.left) is { kind: NodeKind.Name } target && target.symbol == symbol) return true;
                    pending.Push(node.left);
                    pending.Push(node.right);
                    pending.Push(node.third);
                    pending.Push(node.fourth);
                    for (int child = node.children; child != 0; child = N(child).next) pending.Push(child);
                }
                return false;
            }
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
