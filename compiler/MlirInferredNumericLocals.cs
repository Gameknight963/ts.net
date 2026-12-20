using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> InferredNumericLocals = [];

    void PlanInferredNumericLocals(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        var candidates = Declarations.GroupBy(entry => entry.Value.Storage.symbol)
            .Where(group => group.Count() == 1 && UninitializedLocal(group.Single().Value)).ToArray();
        if (candidates.Length == 0) return;
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        foreach (var group in candidates)
        {
            int declaration = group.Single().Key;
            int function = Owner(declaration);
            int scope = Parent(declaration);
            if (function == 0 || N(scope).kind != NodeKind.Block) continue;
            var reads = new List<int>();
            var anchors = new HashSet<int>();
            var references = names[group.Key];
            if (!references.All(AuditReference)) continue;
            if (anchors.Any(anchor => reads.All(read => AfterSeed(anchor, read))))
                InferredNumericLocals.Add(group.Key);

            bool AuditReference(int id)
            {
                if (Owner(id) != function || !BindingPrecedes(declaration, id, incoming, c)) return false;
                int parent = Parent(id);
                var use = N(parent);
                if (use.left == id && PlainAssignment(use, c))
                {
                    int budget = 16;
                    if (!NumericSeed(use.right, ref budget)) return false;
                    int statement = Parent(parent);
                    if (N(statement) is { kind: NodeKind.Expression } expression && expression.left == parent)
                    {
                        int enclosing = Parent(statement);
                        int anchor = N(enclosing).kind == NodeKind.For && N(enclosing).left == statement
                            ? enclosing : statement;
                        if (Parent(anchor) == scope) anchors.Add(anchor);
                    }
                    return true;
                }
                if (!(use.left == id && use.kind == NodeKind.Update &&
                      (is_text(get_token(use.token, c).text, "++", c) || is_text(get_token(use.token, c).text, "--", c))) &&
                    !MlirPlainClasses.ReadOnlyUse(id, c, Parents)) return false;
                reads.Add(id);
                return true;
            }

            bool NumericSeed(int expression, ref int budget)
            {
                if (scalar_numeric_expression(expression, _ => false, c, ref budget)) return true;
                var binary = N(expression);
                if (binary is not { kind: NodeKind.Binary, left: not 0, right: not 0, type: not 0,
                        third: 0, fourth: 0, children: 0 } ||
                    get_type(binary.type, c).kind != TypeKind.Number ||
                    N(binary.left).type == 0 || N(binary.right).type == 0 ||
                    get_type(N(binary.left).type, c).kind != TypeKind.Number ||
                    get_type(N(binary.right).type, c).kind != TypeKind.Number) return false;
                int op = get_token(binary.token, c).text;
                return is_text(op, ">>", c) || is_text(op, ">>>", c) || is_text(op, "<<", c) ||
                    is_text(op, "&", c) || is_text(op, "|", c) || is_text(op, "^", c);
            }

            bool AfterSeed(int seed, int read)
            {
                if (BindingPrecedes(seed, read, incoming, c)) return true;
                // A for initializer executes even when the condition fails on
                // the first iteration. Reads in the initializer still need a
                // separate, earlier assignment.
                var loop = N(seed);
                if (loop.kind != NodeKind.For) return false;
                for (int child = read; child != scope && child != 0; child = Parent(child))
                    if (Parent(child) == seed) return child == loop.right || child == loop.third || child == loop.fourth;
                return false;
            }
        }

        bool UninitializedLocal(MlirLexicalBinding binding)
        {
            var node = binding.Source;
            return !binding.IsParameter && binding.Scope > 0 && !Captured.Contains(node.symbol) &&
                node is { kind: NodeKind.Variable, constant: false, type: not 0, right: 0, third: 0, children: 0 } &&
                (node.fourth == 0 || binding.IsVar) &&
                get_type(node.type, c).kind == TypeKind.Any &&
                (node.left == 0 || N(node.left) is { kind: NodeKind.Undefined, left: 0 });
        }

        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }
    }
}
