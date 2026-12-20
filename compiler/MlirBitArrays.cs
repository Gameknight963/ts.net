using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    // An integer representation is valid only while every observation of an
    // element converts it to 32-bit bits. Keep all other arrays numeric.
    void PlanLocalBitArrays(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        if (MayExposeObjectPrototype(c) ||
            names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;

        foreach (var group in Declarations.Values.GroupBy(binding => binding.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var binding = group.Single();
            var declaration = binding.Source;
            int symbol = declaration.symbol;
            if (binding.Scope == 0 || binding.IsVar || binding.IsParameter || !declaration.constant ||
                Captured.Contains(symbol) || LocalArrowCells.ContainsKey(symbol) ||
                TypedArrayBindings.GetValueOrDefault(symbol) != NumericArrayStorage ||
                declaration is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } ||
                N(declaration.left) is not { kind: NodeKind.Array, children: 0, left: 0, right: 0, third: 0, fourth: 0 } ||
                !NumericArrayLiterals.Contains(declaration.left) || incoming[declaration.left] != 1)
                continue;
            if (!names[symbol].Any() || !names[symbol].All(SafeUse)) continue;
            TypedArrayBindings[symbol] = BitArrayStorage;
            NumericArrayLiterals.Remove(declaration.left);
            BitArrayLiterals.Add(declaration.left);
        }

        bool SafeUse(int read)
        {
            int parent = Parents.at(read);
            if (incoming[read] != 1 || parent == 0 || incoming[parent] != 1) return false;
            var access = N(parent);
            if (access.left != read) return false;
            if (access is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } &&
                is_text(access.name, "length", c))
                return MlirPlainClasses.ReadOnlyUse(parent, c, Parents);
            if (access is not { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } ||
                N(access.right).type == 0 || get_type(N(access.right).type, c).kind != TypeKind.Number)
                return false;
            int outer = Parents.at(parent);
            if (outer == 0 || incoming[outer] != 1) return false;
            var use = N(outer);
            if (use.kind == NodeKind.Binary && (use.left == parent || use.right == parent) &&
                Bitwise(get_token(use.token, c).text)) return true;
            if (use.kind == NodeKind.Unary && use.left == parent &&
                is_text(get_token(use.token, c).text, "~", c)) return true;
            int statementId = Parents.at(outer);
            if (use.kind != NodeKind.Assign || use.left != parent || use.right == 0 || statementId == 0 ||
                N(use.right).type == 0 || get_type(N(use.right).type, c).kind != TypeKind.Number ||
                N(statementId) is not { kind: NodeKind.Expression } statement || statement.left != outer)
                return false;
            int op = get_token(use.token, c).text;
            return is_text(op, "=", c) ||
                is_text(op, "&=", c) || is_text(op, "|=", c) || is_text(op, "^=", c) ||
                is_text(op, "<<=", c) || is_text(op, ">>=", c) || is_text(op, ">>>=", c);
        }

        bool Bitwise(int op) => is_text(op, "&", c) || is_text(op, "|", c) ||
            is_text(op, "^", c) || is_text(op, "<<", c) || is_text(op, ">>", c) ||
            is_text(op, ">>>", c);
    }
}
