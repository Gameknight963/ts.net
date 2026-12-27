using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> MutableNullableStringLocals = [];

    void PlanNullableStringLocals(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        foreach (var group in Declarations.GroupBy(entry => entry.Value.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var (id, binding) = group.Single();
            var local = binding.Source;
            bool directCapture = CapturedNullableStringForEach.TryGetValue(local.symbol, out var callback);
            if (binding is not { IsParameter: false, IsVar: false, Scope: > 0 } ||
                local is not { kind: NodeKind.Variable, constant: false, left: not 0, fourth: 0 } ||
                c.DotnetNullable.Contains(local.symbol) || local.type == 0 || get_type(local.type, c) is not { kind: TypeKind.Any, flags: TypeFlags.NullableString } ||
                !NullableWrite(local.left) || incoming[local.left] != 1 ||
                Captured.Contains(local.symbol) || BindingAlreadyTyped(local.symbol)) continue;

            var reads = new List<int>();
            var writes = new List<int>();
            var comparisons = new HashSet<int>();
            bool valid = true;
            foreach (int reference in names[local.symbol])
            {
                bool reachable = BindingPrecedes(id, reference, incoming, c) ||
                    directCapture && EnclosingFunction(reference) == callback.Callback &&
                    BindingPrecedes(id, callback.Call, incoming, c);
                if (incoming[reference] != 1 || !reachable)
                {
                    valid = false;
                    break;
                }
                int parentId = Parents.at(reference);
                var parent = N(parentId);
                if (parent is { kind: NodeKind.Assign, left: not 0, right: not 0 } && parent.left == reference)
                {
                    if (!is_text(get_token(parent.token, c).text, "=", c) || !NullableWrite(parent.right))
                    {
                        valid = false;
                        break;
                    }
                    writes.Add(parentId);
                    continue;
                }
                if (parent.kind == NodeKind.Update && parent.left == reference)
                {
                    valid = false;
                    break;
                }
                if (parent is { kind: NodeKind.Binary, left: not 0, right: not 0,
                        third: 0, fourth: 0, children: 0 } && incoming[parentId] == 1 &&
                    (N(parent.left == reference ? parent.right : parent.left).kind is NodeKind.Null or NodeKind.Undefined) &&
                    NullComparison(parent))
                {
                    comparisons.Add(parentId);
                    continue;
                }
                reads.Add(reference);
            }
            if (!valid || !reads.All(read =>
                    MlirPlainClasses.ReadOnlyUse(read, c, Parents) && GuardedStringRead(read, local.symbol, writes))) continue;

            MutableNullableStringLocals.Add(local.symbol);
            PrimitiveMissingComparisons.UnionWith(comparisons);
            foreach (int read in reads) PrimitiveReads.Add(read, (TypeKind.String, false));
        }

        bool NullableWrite(int expression)
        {
            var value = N(expression);
            return value.kind == NodeKind.Null ||
                value.kind != NodeKind.Assert && value.type != 0 &&
                get_type(value.type, c).kind == TypeKind.String;
        }

        bool NullComparison(Node comparison)
        {
            int op = get_token(comparison.token, c).text;
            return is_text(op, "==", c) || is_text(op, "!=", c) ||
                is_text(op, "===", c) || is_text(op, "!==", c);
        }

        bool GuardedStringRead(int read, int symbol, List<int> writes)
        {
            for (int child = read, ancestor = Parents.at(read); ancestor != 0;
                child = ancestor, ancestor = Parents.at(ancestor))
            {
                if (incoming[child] != 1 || incoming[ancestor] != 1) return false;
                var branch = N(ancestor);
                if (branch.kind == NodeKind.Function) return false;
                bool? whenTrue = branch.kind switch
                {
                    NodeKind.If or NodeKind.Conditional when child == branch.right => true,
                    NodeKind.If or NodeKind.Conditional when child == branch.third => false,
                    NodeKind.Binary when child == branch.right &&
                        is_text(get_token(branch.token, c).text, "&&", c) => true,
                    NodeKind.Binary when child == branch.right &&
                        is_text(get_token(branch.token, c).text, "||", c) => false,
                    _ => null
                };
                int arm = outcomeArm(whenTrue, branch);
                if (whenTrue is bool outcome && branch.left != 0 && arm != 0 &&
                    !writes.Any(write => IsInside(write, branch.left) || IsInside(write, arm)) &&
                    MlirPlainClasses.StringOutcome(branch.left, symbol, c, incoming, stringOrNull: true) == outcome)
                    return true;
            }
            return false;
        }

        int outcomeArm(bool? outcome, Node branch) => outcome switch
        {
            true when branch.kind is NodeKind.If or NodeKind.Conditional => branch.right,
            false when branch.kind is NodeKind.If or NodeKind.Conditional => branch.third,
            true when branch.kind == NodeKind.Binary => branch.right,
            false when branch.kind == NodeKind.Binary => branch.right,
            _ => 0
        };

        bool IsInside(int node, int ancestor)
        {
            for (; node != 0; node = Parents.at(node))
                if (node == ancestor) return true;
            return false;
        }

        int EnclosingFunction(int id)
        {
            for (; id != 0 && N(id).kind != NodeKind.Function; id = Parents.at(id)) { }
            return id;
        }
    }
}
