using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    HashSet<int> DeadBundleFunctionBodies(Compiler c, int[] incoming, Func<int, int> owner, Func<int, bool> deadClassUse)
    {
        var candidates = c.BundleLocalFunctionBindings.Where(symbol =>
            RootFunctions.TryGetValue(symbol, out var function) && function is
                { right: 0, fourth: 0, internal_continuation: false })
            .ToDictionary(symbol => symbol, symbol => get_symbol(symbol, c).function);
        if (candidates.Count == 0) return [];

        Node N(int id) => get_node(id, c);
        var nodes = Enumerable.Range(1, c.node_store.count());
        var names = nodes.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var values = nodes.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var inlineFunctions = ClosedInlineFunctions(c, names, values, incoming);
        var candidateBodies = candidates.Values.ToHashSet();
        var uses = new List<(int Caller, int Body)>();
        var deadReferences = new HashSet<int>();
        foreach (int id in nodes)
        {
            if (!candidates.TryGetValue(N(id).symbol, out int body) || id == body) continue;
            if (deadClassUse(id)) deadReferences.Add(body);
            else uses.Add((EnclosingBundleFunction(owner(id)), body));
        }

        var callees = uses.ToLookup(use => use.Caller, use => use.Body);
        var dead = Reachable(deadReferences);
        dead.ExceptWith(Reachable([0]));
        return dead.Concat(inlineFunctions.Where(function => dead.Contains(EnclosingBundleFunction(function)))).ToHashSet();

        int EnclosingBundleFunction(int function)
        {
            for (int depth = 0; depth < 64 && inlineFunctions.Contains(function); depth++)
                function = owner(Parents.at(function));
            return candidateBodies.Contains(function) ? function : 0;
        }

        HashSet<int> Reachable(IEnumerable<int> roots)
        {
            var visited = new HashSet<int>();
            var pending = new Queue<int>(roots);
            while (pending.TryDequeue(out int body))
                if (visited.Add(body))
                    foreach (int callee in callees[body]) pending.Enqueue(callee);
            return visited;
        }
    }
}
