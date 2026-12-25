using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> BitwiseIntegerLocals = [];

    void PlanBitwiseIntegerLocals(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = Enumerable.Range(1, c.node_store.count())
            .Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var parameters = new HashSet<int>();
        foreach (int functionId in Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Function))
            for (int parameterId = N(functionId).children; parameterId != 0; parameterId = N(parameterId).next)
                if (N(parameterId).symbol != 0) parameters.Add(N(parameterId).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;

        var candidates = new HashSet<int>();
        foreach (var group in Declarations.GroupBy(entry => entry.Value.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var (declaration, binding) = group.Single();
            var local = binding.Source;
            if (binding is not { IsParameter: false, IsVar: false, Scope: > 0 } ||
                local is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                local.type == 0 || get_type(local.type, c).kind != TypeKind.Number ||
                parameters.Contains(local.symbol) || Captured.Contains(local.symbol) || BindingAlreadyTyped(local.symbol) ||
                incoming[declaration] != 1 || incoming[local.left] != 1 ||
                ContainsAssertion(local.left)) continue;
            candidates.Add(local.symbol);
        }

        foreach (int symbol in candidates.ToArray())
        {
            var binding = Declarations.Values.Single(entry => entry.Storage.symbol == symbol);
            if (!names[symbol].Any() || !names[symbol].All(read => AllowedRead(read, symbol)) ||
                !names[symbol].Where(read => IsWrite(read, symbol)).All(AllowedWrite))
                candidates.Remove(symbol);
        }

        BitwiseIntegerLocals.UnionWith(candidates);

        bool AllowedRead(int read, int symbol)
        {
            int parent = Parents.at(read);
            var use = N(parent);
            if (use.kind == NodeKind.Assign && use.left == read)
                return true;
            return use.kind == NodeKind.Binary &&
                (use.left == read || use.right == read) && IsBitwiseOperator(use);
        }

        bool IsWrite(int read, int symbol)
        {
            int parent = Parents.at(read);
            var use = N(parent);
            return use.kind == NodeKind.Assign && use.left == read ||
                use.kind == NodeKind.Update && use.left == read;
        }

        bool AllowedWrite(int read)
        {
            int assignmentId = Parents.at(read);
            var assignment = N(assignmentId);
            if (assignment.kind == NodeKind.Update) return false;
            if (IsBitwiseAssignment(assignment)) return IsDiscardedAssignment(assignmentId);
            if (!is_text(get_token(assignment.token, c).text, "=", c) || assignment.right == 0 ||
                !NumericExpression(assignment.right)) return false;
            return IsDiscardedAssignment(assignmentId);
        }

        bool IsDiscardedAssignment(int assignmentId)
        {
            int statement = Parents.at(assignmentId);
            return N(statement) is { kind: NodeKind.Expression } expression && expression.left == assignmentId &&
                incoming[assignmentId] == 1 && incoming[statement] == 1;
        }

        bool NumericExpression(int id) => N(id).type != 0 &&
            get_type(N(id).type, c).kind == TypeKind.Number && !ContainsAssertion(id);

        bool ContainsAssertion(int id)
        {
            var pending = new Stack<int>();
            var visited = new HashSet<int>();
            pending.Push(id);
            while (pending.TryPop(out int current))
            {
                if (current == 0 || !visited.Add(current)) continue;
                var node = N(current);
                if (node.kind == NodeKind.Assert) return true;
                if (node.kind == NodeKind.Function) continue;
                foreach (int child in new[] { node.left, node.right, node.third, node.fourth })
                    if (child != 0) pending.Push(child);
                for (int child = node.children; child != 0; child = N(child).next) pending.Push(child);
            }
            return false;
        }

        bool IsBitwiseAssignment(Node node) => node.kind == NodeKind.Assign &&
            new[] { "&=", "|=", "^=", "<<=", ">>=", ">>>=" }
                .Any(op => is_text(get_token(node.token, c).text, op, c));

        bool IsBitwiseOperator(Node node) =>
            new[] { "&", "|", "^", "<<", ">>", ">>>" }
                .Any(op => is_text(get_token(node.token, c).text, op, c));
    }
}
