using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, int> RecursiveImmediateEntries = [];

    sealed record RecursiveImmediateCall(int Binding, int Factory, MlirPlainClasses.RootCallSites Sites);

    Dictionary<int, RecursiveImmediateCall> FindRecursiveImmediateCalls(Compiler c, int[] incoming, int[] references,
        IReadOnlyDictionary<int, int> schedulers)
    {
        var selected = new Dictionary<int, RecursiveImmediateCall>();
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool Token(Node node, string text) => is_text(get_token(node.token, c).text, text, c);
        var candidates = Enumerable.Range(1, c.node_store.count()).Where(id =>
            N(id) is { kind: NodeKind.Call } call && PlainCall(id) &&
            N(call.left) is { kind: NodeKind.Call } factoryCall && Token(factoryCall, "call") &&
            PlainCall(call.left) && Discarded(id)).ToArray();
        if (candidates.Length == 0) return selected;
        var names = references.ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var values = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
            .ToLookup(id => N(id).symbol);
        foreach (int entry in candidates)
        {
            int creation = N(entry).left;
            int factoryValue = N(creation).left;
            if (!UniqueFunctionValue(factoryValue, out int factoryId)) continue;
            var factory = N(factoryId);
            if (factory is not { third: 0, constant: false } ||
                N(factory.left) is not { kind: NodeKind.Block, children: not 0 } block ||
                N(block.children) is not { kind: NodeKind.Variable, symbol: not 0, left: not 0, right: 0,
                    third: 0, fourth: 0, children: 0, next: not 0 } binding ||
                N(binding.next) is not { kind: NodeKind.Return, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, next: 0 } exit ||
                N(exit.left) is not { kind: NodeKind.Name } returned || returned.symbol != binding.symbol ||
                declarations[binding.symbol].Count() != 1 || declarations[binding.symbol].Single().Key != block.children ||
                !Captured.Contains(binding.symbol) || !UniqueFunctionValue(binding.left, out int implementationId)) continue;
            if (new[] { factory.left, block.children, binding.next, exit.left }.Any(id => incoming[id] != 1)) continue;

            var implementation = N(implementationId);
            if (implementation is not { third: not 0, constant: false } ||
                N(implementation.third) is not { kind: NodeKind.Undefined } prototype || !Token(prototype, "function prototype") ||
                !HasOnlyBareReturns(implementation.left, c) ||
                PlainClasses.Methods.Contains(implementation.symbol) || LocalArrowFunctions.ContainsKey(implementation.symbol) ||
                TypedCallbackTargets.Contains(implementation.symbol) || TypedScheduledCallbacks.Contains(implementation.symbol)) continue;

            var calls = new List<int> { entry };
            bool scheduled = false;
            if (LocalArrowCalls.ContainsKey(entry) || !names[binding.symbol].All(CollectSelfCall) || !scheduled) continue;
            var sites = new MlirPlainClasses.RootCallSites(implementation, calls.ToArray(), calls.Select(_ => Array.Empty<int>()).ToArray());
            selected.Add(implementation.symbol, new(binding.symbol, factory.symbol, sites));

            bool CollectSelfCall(int read)
            {
                if (read == exit.left) return true;
                int call = Parents.at(read);
                if (incoming[read] != 1 || call == 0 || N(call).left != read ||
                    !PlainCall(call) || !Discarded(call) || LocalArrowCalls.ContainsKey(call)) return false;
                int owner = scalar_owner(call, Parents, c);
                bool nested = owner != implementationId;
                while (owner != implementationId)
                {
                    if (!schedulers.TryGetValue(owner, out int scheduler) ||
                        Parents.at(owner) != N(scheduler).children) return false;
                    int enclosing = scalar_owner(scheduler, Parents, c);
                    if (enclosing == 0 || !InsideFunctionBody(scheduler, enclosing, incoming, c)) return false;
                    owner = enclosing;
                }
                if (!InsideFunctionBody(call, scalar_owner(call, Parents, c), incoming, c)) return false;
                scheduled |= nested;
                calls.Add(call);
                return true;
            }
        }
        return selected;

        bool PlainCall(int id) => incoming[id] == 1 &&
            N(id) is { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0, children: 0 };

        bool Discarded(int id) =>
            N(Parents.at(id)) is { kind: NodeKind.Expression } statement && statement.left == id;

        bool UniqueFunctionValue(int id, out int body)
        {
            body = N(id).left;
            return incoming[id] == 1 &&
                N(id) is { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } value && Token(value, "function") &&
                Parents.at(body) == id && incoming[body] == 1 && values[value.symbol].Count() == 1 &&
                !names.Contains(value.symbol) && get_symbol(value.symbol, c).function == body &&
                N(body) is { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0, children: 0,
                    internal_continuation: false } function && function.symbol == value.symbol;
        }
    }
}
