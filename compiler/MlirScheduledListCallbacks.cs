using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, MlirPlainClasses.RootCallSites> ScheduledListCallbackSites = [];
    readonly Dictionary<int, int> scheduledCallbackPresence = [];
    internal readonly HashSet<int> ElidedScheduledCallbackReads = [];

    void PlanScheduledListCallbacks(Compiler c, ScheduledRoutes routes)
    {
        if (routes.Schedulers.Count == 0) return;
        var (references, incoming, schedulers) = routes;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Owner(int id) => scalar_owner(id, Parents, c);
        var names = references.ToLookup(id => N(id).symbol);
        var definitions = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var values = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
            .ToLookup(id => N(id).symbol);
        foreach (var sites in MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming))
        {
            if (!RootFunctions.ContainsKey(sites.Function.symbol)) continue;
            int host = get_symbol(sites.Function.symbol, c).function;
            int position = 0;
            foreach (int parameterId in MlirPlainClasses.CallbackNodes(c, sites.Function.children))
            {
                int ordinal = position++;
                var parameter = N(parameterId);
                int symbol = parameter.symbol;
                if (!Captured.Contains(symbol) || !OrdinaryForwardingParameter(parameter) ||
                    parameter.type == 0 || get_type(parameter.type, c).kind is not (TypeKind.Shape or TypeKind.Any) ||
                    definitions[symbol].Count() != 1 || BindingAlreadyTyped(symbol)) continue;

                Node target = default;
                var actuals = new Dictionary<int, Node>();
                bool absent = false;
                if (!sites.Arguments.All(arguments => AcceptActual(arguments[ordinal])) || !absent || target.symbol == 0)
                    continue;
                var calls = new List<int>();
                if (!names[symbol].All(AcceptRead) || calls.Count == 0) continue;
                ScheduledListCallbackSites.Add(target.symbol,
                    new(target, calls.ToArray(), calls.Select(call => new[] { N(call).children }).ToArray()));
                scheduledCallbackPresence.Add(symbol, host);
                ProjectedCallbackArguments.Add(symbol);
                ProjectedCallbackBindings.Add(symbol);
                foreach (var (argument, function) in actuals)
                    ProjectedCallbackOptionValues.Add(argument, (default, function));
                TypedCallbackTargets.Add(target.symbol);
                VoidCallbackTargets.Add(target.symbol);
                foreach (int call in calls)
                {
                    TypedCallbackCalls.Add(call, target);
                    DirectCallbackCalls.Add(call);
                    ElidedScheduledCallbackReads.Add(N(call).left);
                }

                bool AcceptActual(int actual)
                {
                    if (actual == 0) { absent = true; return true; }
                    if (incoming[actual] != 1 || ProjectedCallbackOptionValues.ContainsKey(actual)) return false;
                    if (IsExplicitUndefined(actual, c))
                    {
                        absent = true;
                        actuals.TryAdd(actual, default);
                        return true;
                    }
                    var value = N(actual);
                    if (value is not { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0,
                            right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                        Owner(actual) != 0 || ScheduledListCallbackSites.ContainsKey(value.symbol) ||
                        TypedCallbackTargets.Contains(value.symbol) || names.Contains(value.symbol) ||
                        values[value.symbol].Count() != 1 || Parents.at(value.left) != actual ||
                        get_symbol(value.symbol, c).function != value.left) return false;
                    var function = N(value.left);
                    if (function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0,
                            fourth: 0, children: not 0, internal_continuation: false } ||
                        function.symbol != value.symbol || !HasOnlyBareReturns(function.left, c) ||
                        target.symbol != 0 && target.symbol != function.symbol) return false;
                    var formal = N(function.children);
                    if (formal.next != 0 || !OrdinaryForwardingParameter(formal) ||
                        formal.type == 0 || get_type(formal.type, c).kind != TypeKind.Array) return false;
                    target = function;
                    actuals.TryAdd(actual, function);
                    return true;
                }

                bool AcceptRead(int read)
                {
                    int parent = Parents.at(read);
                    var use = N(parent);
                    if (incoming[read] != 1 || parent == 0 || incoming[parent] != 1 || use.left != read) return false;
                    if (use.kind == NodeKind.If) return true;
                    if (use is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: not 0 } ||
                        N(use.children) is { kind: NodeKind.Spread } or { next: not 0 } ||
                        N(Parents.at(parent)) is not { kind: NodeKind.Expression } statement ||
                        statement.left != parent || TypedCallbackCalls.ContainsKey(parent) ||
                        !schedulers.TryGetValue(Owner(parent), out int scheduler)) return false;
                    // The registration runs only in this true arm. The formal
                    // has no writes, so the later invocation has the same target.
                    for (int child = scheduler, ancestor = Parents.at(child); ancestor != 0;
                         child = ancestor, ancestor = Parents.at(child))
                    {
                        if (incoming[ancestor] != 1) return false;
                        var guard = N(ancestor);
                        if (guard.kind == NodeKind.Function) return false;
                        if (guard.kind != NodeKind.If || guard.right != child ||
                            N(guard.left) is not { kind: NodeKind.Name } condition || condition.symbol != symbol) continue;
                        calls.Add(parent);
                        return true;
                    }
                    return false;
                }
            }
        }
    }

    void ValidateScheduledListCallbacks(Compiler c)
    {
        if (ScheduledListCallbackSites.Values.Any(sites => !PlainClasses.Lists.ContainsKey(
                get_node(sites.Function.children, c).symbol)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A scheduled callback needs a proven record list argument.");
    }
}
