using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly Dictionary<int, Field[]> ComputedRecordWrites = [];
    internal readonly HashSet<int> ComputedRecordFieldIndices = [];
    internal readonly Dictionary<int, Field[]> RecordFieldSelections = [];

    internal void PublishSelection(int read, Field[] fields)
    {
        Reads.Add(read, fields[0]);
        RecordFieldSelections.Add(read, fields);
    }

    static int[] FiniteRecordKeys(int index, Compiler c, Vector<int> parents, int[] incoming,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, Func<int, int[]> closedArguments = null) =>
        FiniteStringValues(get_node(index, c).right, c, parents, incoming, declarations, closedArguments, 8)?.Order().ToArray();

    static HashSet<int> FiniteStringValues(int key, Compiler c, Vector<int> parents, int[] incoming,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, Func<int, int[]> closedArguments, int depth)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        if (depth == 0 || key == 0 || incoming[key] != 1) return null;
        var read = N(key);
        int literal = StringLiteral(key);
        if (literal != 0) return [literal];
        if (read.kind == NodeKind.Conditional)
        {
            var yes = Analyze(read.right);
            var no = Analyze(read.third);
            if (yes == null || no == null) return null;
            yes.UnionWith(no);
            return yes.Count <= 4 ? yes : null;
        }
        if (read is not { kind: NodeKind.Name, symbol: not 0 } || declarations[read.symbol].Count() != 1)
            return null;
        var (_, declaration) = declarations[read.symbol].Single();
        HashSet<int> possible;
        if (declaration is { IsParameter: false, IsVar: false, Source: { constant: true, left: not 0 } source })
            possible = Analyze(source.left);
        else if (declaration.IsParameter && closedArguments?.Invoke(read.symbol) is { Length: > 0 } arguments)
        {
            possible = [];
            foreach (int argument in arguments)
            {
                if (Analyze(argument) is not {} argumentKeys)
                {
                    possible = null;
                    break;
                }
                possible.UnionWith(argumentKeys);
            }
        }
        else return null;

        var excluded = new HashSet<int>();
        for (int child = key, parent = parents.at(child); parent != 0; child = parent, parent = parents.at(child))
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
        return possible.Count is > 0 and <= 4 ? possible : null;

        HashSet<int> Analyze(int expression) =>
            FiniteStringValues(expression, c, parents, incoming, declarations, closedArguments, depth - 1);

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
