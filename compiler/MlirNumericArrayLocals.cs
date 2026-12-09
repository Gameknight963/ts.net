using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> NumericArrayLocals = [];

    void PlanNumericArrayLocals(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        bool NumberIndex(int id)
        {
            if (id == 0 || N(id) is not { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } index)
                return false;
            var key = N(index.right);
            if (key.type == 0 || get_type(key.type, c).kind != TypeKind.Number) return false;
            if (OwnedArrayValueStorage(index.left, c) != null) return true;
            var receiver = N(index.left);
            return receiver.kind == NodeKind.Name && (Uint8ArrayParameters.Contains(receiver.symbol) ||
                TypedArrayBindings.GetValueOrDefault(receiver.symbol) is NumericArrayStorage or Uint32ArrayStorage);
        }

        var candidates = Declarations.Values.GroupBy(binding => binding.Storage.symbol)
            .Where(group => group.Count() == 1 && Candidate(group.Single())).Select(group => group.Key).ToHashSet();
        if (candidates.Count == 0) return;
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name).ToArray();
        if (names.Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        foreach (int id in names)
        {
            var name = N(id);
            if (!candidates.Contains(name.symbol)) continue;
            if (incoming[id] == 1 && (MlirPlainClasses.ReadOnlyUse(id, c, Parents) || NumericAssignment(id))) continue;
            candidates.Remove(name.symbol);
        }
        NumericArrayLocals.UnionWith(candidates);

        bool Candidate(MlirLexicalBinding binding)
        {
            var node = binding.Source;
            return !binding.IsVar && !binding.IsParameter && binding.Scope != 0 && !Captured.Contains(node.symbol) &&
                !LocalArrowCells.ContainsKey(node.symbol) &&
                node is { kind: NodeKind.Variable, type: not 0, left: not 0, right: 0, third: 0, fourth: 0 } &&
                get_type(node.type, c).kind is TypeKind.Any or TypeKind.Unknown && NumberIndex(node.left);
        }

        bool NumericAssignment(int target)
        {
            int parent = Parents.at(target);
            if (parent == 0 || incoming[parent] != 1 ||
                N(parent) is not { kind: NodeKind.Assign, right: not 0, third: 0, fourth: 0, children: 0 } assignment ||
                assignment.left != target || !is_text(get_token(assignment.token, c).text, "=", c)) return false;
            return N(assignment.right).kind == NodeKind.Number || NumberIndex(assignment.right);
        }
    }
}
