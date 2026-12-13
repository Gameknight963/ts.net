using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    readonly record struct GetterBranch(int GetterRead, int Getter, bool Taken);
    internal readonly HashSet<int> EvaluatedKnownBranches = [];
    Dictionary<int, bool> earlyBranches;

    internal bool InEarlyDeadBranch(int id, Compiler c, int[] incoming) =>
        InDeadBranch(id, earlyBranches ?? closedShapeBranches, c, incoming);

    void PlanLiteralBranches(Compiler c)
    {
        for (int id = 1; id <= c.node_store.count(); id++)
            if (get_node(id, c) is { kind: NodeKind.If, left: not 0 } statement &&
                LiteralBoolean(get_node(statement.left, c), c) is bool taken)
                KnownBranches.Add(id, taken);
    }

    Dictionary<int, GetterBranch> FindGetterBranches(Compiler c)
    {
        var branches = new Dictionary<int, GetterBranch>();
        if (PlainClasses.InstanceGetterReads.Count == 0) return branches;
        for (int id = 1; id <= c.node_store.count(); id++)
            if (!KnownBranches.ContainsKey(id) && ProveGetterBranch(id, c) is {} branch)
                branches.Add(id, branch);
        return branches;
    }

    GetterBranch? ProveGetterBranch(int statement, Compiler c)
    {
        if (get_node(statement, c) is not { kind: NodeKind.If, left: not 0 } branch) return null;
        var condition = get_node(branch.left, c);
        int read = branch.left;
        bool? takesBranch = null;
        if (condition is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 })
        {
            int operation = get_token(condition.token, c).text;
            if (is_text(operation, "&&", c)) takesBranch = false;
            else if (is_text(operation, "||", c)) takesBranch = true;
            else return null;
            read = condition.right;
        }
        if (!PlainClasses.InstanceGetterReads.TryGetValue(read, out int getter)) return null;
        var function = get_node(get_symbol(getter, c).function, c);
        if (function.left == 0) return null;
        var body = get_node(function.left, c);
        var exit = body is { kind: NodeKind.Block, children: not 0 } ? get_node(body.children, c) : body;
        if (exit is not { kind: NodeKind.Return, left: not 0, next: 0 } ||
            LiteralBoolean(get_node(exit.left, c), c) is not bool value ||
            takesBranch is bool known && known != value) return null;
        return new(read, getter, value);
    }

    static bool? LiteralBoolean(Node node, Compiler c)
    {
        if (node is not { kind: NodeKind.Boolean, left: 0, right: 0, third: 0, fourth: 0, children: 0 }) return null;
        int token = get_token(node.token, c).text;
        return is_text(token, "true", c) ? true : is_text(token, "false", c) ? false : null;
    }
}
