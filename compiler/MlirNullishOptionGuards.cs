using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    sealed record NullishOptionGuard(int Declaration, int Base, int Statement, int[] Skipped, int Coalesce = 0);
    internal readonly Dictionary<int, int> NullishOptionInitializers = [];
    internal readonly Dictionary<int, int> NullishOptionConditions = [];
    internal readonly Dictionary<int, int> NullishOptionCoalesces = [];
    internal readonly HashSet<int> NullishOptionBranches = [];

    static NullishOptionGuard FindNullishOptionGuard(int basis, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, int[] incoming)
    {
        Node N(int id) => get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        int chainId = Parent(basis);
        var chain = N(chainId);
        if (incoming[chainId] != 1 ||
            chain is not { kind: NodeKind.OptionalChain, constant: false, children: not 0 } ||
            chain.left != basis || !N(chain.children).constant) return null;

        int declarationId = Parent(chainId);
        var declaration = N(declarationId);
        if (incoming[declarationId] == 1 && declaration.left == chainId &&
            declaration is { kind: NodeKind.Nullish, right: not 0, third: 0, fourth: 0, children: 0 })
            return new(0, basis, 0, CallbackNodes(c, chain.children).ToArray(), declarationId);

        if (incoming[declarationId] == 1 && declaration.kind == NodeKind.If && declaration.left == chainId)
            return new(0, basis, declarationId, SkippedNullishOptionRoots(declaration, c).ToArray());

        if (incoming[declarationId] != 1 ||
            declaration is not { kind: NodeKind.Variable, constant: true, next: not 0, right: 0, third: 0, fourth: 0 } ||
            declaration.left != chainId) return null;
        int statementId = declaration.next;
        var statement = N(statementId);
        if (incoming[statementId] != 1 || statement.kind != NodeKind.If ||
            Parent(statementId) != Parent(declarationId)) return null;

        var skipped = new HashSet<int> { statement.right };
        int first = statement.left;
        while (N(first) is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } test &&
            is_text(get_token(test.token, c).text, "&&", c))
        {
            if (incoming[first] != 1) return null;
            skipped.Add(test.right);
            first = test.left;
        }
        if (incoming[first] != 1 || N(first) is not { kind: NodeKind.Name } read ||
            read.symbol != declaration.symbol || !names[read.symbol].All(use => use == first ||
                InNullishOptionBranch(use, skipped, c, captures, incoming))) return null;

        skipped.Remove(0);
        return new(declarationId, basis, statementId, skipped.ToArray());
    }

    internal static IEnumerable<int> SkippedNullishOptionRoots(Node statement, Compiler c) =>
        CallbackNodes(c, get_node(statement.left, c).children).Append(statement.right).Where(id => id != 0);

    internal static bool InNullishOptionBranch(int id, HashSet<int> skipped, Compiler c,
        MlirCapturePlan captures, int[] incoming, HashSet<int> inlineFunctions = null)
    {
        if (skipped.Count == 0) return false;
        for (; id != 0 && incoming[id] == 1; id = captures.Parents.at(id))
        {
            if (skipped.Contains(id)) return true;
            var node = get_node(id, c);
            if (node.kind == NodeKind.Function && inlineFunctions?.Contains(id) != true ||
                node.kind == NodeKind.FunctionValue && inlineFunctions?.Contains(node.left) != true) break;
        }
        return false;
    }
}

internal sealed partial class MlirCapturePlan
{
    sealed record ClassOmissionReplay(IReadOnlyDictionary<int, int> NullishConditions,
        IReadOnlyDictionary<int, int> NullishCoalesces, HashSet<int> UnusedBodies);
    HashSet<int> replayUnusedFunctionBodies;
    Func<int, bool> replayUnusedFunctionSyntax;

    internal static HashSet<int> ClosedInlineFunctions(Compiler c, ILookup<int, int> names,
        ILookup<int, int> values, int[] incoming)
    {
        Node N(int id) => get_node(id, c);
        return values.Where(group => group.Count() == 1 && !names.Contains(group.Key))
            .Select(group => group.Single())
            .Where(id => incoming[id] == 1 && N(id) is
                { symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } value &&
                incoming[value.left] == 1 && get_symbol(value.symbol, c).function == value.left &&
                N(value.left) is { kind: NodeKind.Function } function && function.symbol == value.symbol)
            .Select(value => N(value).left).ToHashSet();
    }

    Func<int, bool> PlanDeadClassUses(Compiler c, ClassOmissionReplay omissions)
    {
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var owner = MlirPlainClasses.UniqueSyntaxOwners(c, Parents, incoming);
        var skippedOptions = omissions.NullishConditions.Count != 0 || omissions.NullishCoalesces.Count != 0
            ? PlanDeadNullishOptionUses(c, omissions, incoming) : null;
        bool DeadClassUse(int id) => omissions.UnusedBodies.Contains(owner(id)) || skippedOptions?.Invoke(id) == true;
        replayUnusedFunctionBodies = new(omissions.UnusedBodies);
        replayUnusedFunctionBodies.UnionWith(DeadBundleFunctionBodies(c, incoming, owner, DeadClassUse));
        foreach (int body in replayUnusedFunctionBodies)
        {
            int symbol = get_node(body, c).symbol;
            PlainClasses.ErasedFunctions.Add(symbol);
            if (c.BundleLocalFunctionBindings.Contains(symbol)) RootFunctions.Remove(symbol);
        }
        replayUnusedFunctionSyntax = id => replayUnusedFunctionBodies.Contains(owner(id));
        return id => replayUnusedFunctionSyntax(id) || skippedOptions?.Invoke(id) == true;
    }

    Func<int, bool> PlanDeadNullishOptionUses(Compiler c, ClassOmissionReplay omissions, int[] incoming)
    {
        var skipped = omissions.NullishConditions.Keys
            .SelectMany(id => MlirPlainClasses.SkippedNullishOptionRoots(get_node(id, c), c)).ToHashSet();
        foreach (int id in omissions.NullishCoalesces.Keys)
        {
            var chain = get_node(get_node(id, c).left, c);
            skipped.UnionWith(MlirPlainClasses.CallbackNodes(c, chain.children));
        }
        var nodes = Enumerable.Range(1, c.node_store.count());
        var names = nodes.Where(id => get_node(id, c).kind == NodeKind.Name).ToLookup(id => get_node(id, c).symbol);
        var values = nodes.Where(id => get_node(id, c).kind == NodeKind.FunctionValue).ToLookup(id => get_node(id, c).symbol);
        var inlineFunctions = ClosedInlineFunctions(c, names, values, incoming);
        bool Skipped(int id) => MlirPlainClasses.InNullishOptionBranch(id, skipped, c, this, incoming, inlineFunctions);
        foreach (int function in inlineFunctions.Where(Skipped))
        {
            deadInlineFunctions.Add(function);
            PlainClasses.ErasedFunctions.Add(get_node(function, c).symbol);
        }
        return Skipped;
    }
}
