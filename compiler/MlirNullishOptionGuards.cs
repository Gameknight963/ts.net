using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    sealed record NullishOptionGuard(int Declaration, int Base, int Statement, int[] Skipped);
    internal readonly Dictionary<int, int> NullishOptionInitializers = [];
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

    static bool InNullishOptionBranch(int id, HashSet<int> skipped, Compiler c,
        MlirCapturePlan captures, int[] incoming)
    {
        if (skipped.Count == 0) return false;
        for (; id != 0 && incoming[id] == 1; id = captures.Parents.at(id))
        {
            if (skipped.Contains(id)) return true;
            if (get_node(id, c).kind is NodeKind.Function or NodeKind.FunctionValue) break;
        }
        return false;
    }
}
