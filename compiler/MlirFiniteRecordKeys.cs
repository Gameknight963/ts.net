using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly Dictionary<int, Field[]> ComputedRecordWrites = [];
    internal readonly HashSet<int> ComputedRecordFieldIndices = [];

    static int[] FiniteRecordKeys(int index, Compiler c, Vector<int> parents, int[] incoming,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int key = N(index).right;
        if (N(key) is not { kind: NodeKind.Name, symbol: not 0 } read || incoming[key] != 1 ||
            declarations[read.symbol].Count() != 1) return null;
        var (_, declaration) = declarations[read.symbol].Single();
        if (declaration is not { IsParameter: false, IsVar: false, Source: { constant: true, left: not 0 } source })
            return null;

        var possible = LiteralChoices(source.left, 8);
        var excluded = new HashSet<int>();
        for (int child = index, parent = parents.at(child); parent != 0; child = parent, parent = parents.at(child))
        {
            if (incoming[child] != 1) break;
            var node = N(parent);
            if (node.kind is NodeKind.Function or NodeKind.FunctionValue or NodeKind.ClassField or NodeKind.ClassStatic or
                NodeKind.ClassValue) break;
            if (node.kind == NodeKind.If && (node.right == child || node.third == child))
                Apply(node.left, node.right == child, 12);
            if (node.kind != NodeKind.Block || !ContainsStatement(node.children, child)) continue;
            for (int statement = node.children; statement != 0 && statement != child; statement = N(statement).next)
            {
                var guard = N(statement);
                if (guard.kind != NodeKind.If || guard.third != 0 || incoming[statement] != 1) continue;
                var exit = N(guard.right);
                if (exit.kind == NodeKind.Block && N(exit.children).next == 0) exit = N(exit.children);
                if (exit.kind is NodeKind.Continue or NodeKind.Break or NodeKind.Return or NodeKind.Throw)
                    Apply(guard.left, false, 12);
            }
        }
        if (possible == null) return null;
        possible.ExceptWith(excluded);
        return possible.Count is > 0 and <= 4 ? possible.Order().ToArray() : null;

        bool ContainsStatement(int first, int child)
        {
            for (int statement = first; statement != 0; statement = N(statement).next)
                if (statement == child) return true;
            return false;
        }

        int StringLiteral(int id) => N(id) is
            { kind: NodeKind.String, left: 0, right: 0, third: 0, fourth: 0, children: 0 } literal
            ? get_token(literal.token, c).text : 0;

        bool SameBinding(int id) => N(id) is { kind: NodeKind.Name } name && name.symbol == read.symbol;

        HashSet<int> LiteralChoices(int id, int budget)
        {
            if (budget == 0 || id == 0) return null;
            if (StringLiteral(id) is int value && value != 0) return [value];
            var node = N(id);
            if (node.kind != NodeKind.Conditional || LiteralChoices(node.right, budget - 1) is not {} yes ||
                LiteralChoices(node.third, budget - 1) is not {} no) return null;
            yes.UnionWith(no);
            return yes;
        }

        (int Name, bool Equal) Comparison(Node condition, bool taken)
        {
            if (condition.kind != NodeKind.Binary) return default;
            int op = get_token(condition.token, c).text;
            bool equal = is_text(op, "===", c);
            if (!equal && !is_text(op, "!==", c)) return default;
            if (SameBinding(condition.left)) return (StringLiteral(condition.right), equal == taken);
            if (SameBinding(condition.right)) return (StringLiteral(condition.left), equal == taken);
            return default;
        }

        // A condition is disjunctive in the effective branch when either
        // operand alone could have selected it.
        int JoinKind(Node condition, bool taken)
        {
            if (condition.kind != NodeKind.Binary) return 0;
            int op = get_token(condition.token, c).text;
            if (is_text(op, "&&", c)) return taken ? 1 : 2;
            if (is_text(op, "||", c)) return taken ? 2 : 1;
            return 0;
        }

        void Apply(int id, bool taken, int budget)
        {
            if (budget == 0 || id == 0) return;
            var condition = N(id);
            var (name, equal) = Comparison(condition, taken);
            if (name != 0 && !equal) excluded.Add(name);
            if (JoinKind(condition, taken) == 1)
            {
                Apply(condition.left, taken, budget - 1);
                Apply(condition.right, taken, budget - 1);
                return;
            }
            if (Bound(id, taken, budget) is not {} bound) return;
            if (possible == null) possible = bound;
            else possible.IntersectWith(bound);
        }

        HashSet<int> Bound(int id, bool taken, int budget)
        {
            if (id == 0 || budget == 0) return null;
            var condition = N(id);
            var (name, equal) = Comparison(condition, taken);
            if (name != 0) return equal ? [name] : null;
            int join = JoinKind(condition, taken);
            if (join == 0) return null;
            var left = Bound(condition.left, taken, budget - 1);
            var right = Bound(condition.right, taken, budget - 1);
            if (join == 1)
            {
                if (left == null || right == null) return left ?? right;
                left.IntersectWith(right);
            }
            else
            {
                if (left == null || right == null) return null;
                left.UnionWith(right);
            }
            return left;
        }
    }
}
