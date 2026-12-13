using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> ScheduledLocalHelpers = [];
    // Record flow analysis needs the call sites before the helper and its state are emitted.
    readonly Dictionary<int, MlirPlainClasses.RootCallSites> scheduledRecordCallCandidates = [];
    readonly HashSet<int> scheduledArrayCaptureCandidates = [];
    readonly HashSet<int> pendingScheduledArrayParameters = [];
    internal readonly HashSet<int> ScheduledRecordCaptureCandidates = [];
    internal readonly HashSet<int> PendingScheduledRecordParameters = [];

    Dictionary<int, (int Binding, MlirPlainClasses.RootCallSites Sites)> FindScheduledLocalCalls(
        Compiler c, int[] incoming, int[] references, IReadOnlyDictionary<int, int> schedulers,
        IReadOnlyDictionary<int, RecursiveImmediateCall> immediate)
    {
        var selected = new Dictionary<int, (int Binding, MlirPlainClasses.RootCallSites Sites)>();
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var candidates = Declarations.Where(entry => entry.Value.Scope > 0 && !entry.Value.IsVar &&
            !entry.Value.IsParameter && entry.Value.Source is { kind: NodeKind.Variable, constant: true, left: not 0,
                right: 0, third: 0, fourth: 0 } source && Captured.Contains(source.symbol) &&
            N(source.left).kind == NodeKind.FunctionValue).ToArray();
        if (candidates.Length == 0) return selected;
        var names = references.ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var values = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
            .ToLookup(id => N(id).symbol);
        var pending = new List<(int Declaration, int Host, int Binding, MlirPlainClasses.RootCallSites Sites)>();
        foreach (var (id, binding) in candidates)
        {
            var local = binding.Source;
            var value = N(local.left);
            int host = scalar_owner(id, Parents, c);
            if (host == 0 || N(host).internal_continuation || declarations[local.symbol].Count() != 1 ||
                incoming[id] != 1 || incoming[local.left] != 1 || BindingAlreadyTyped(local.symbol) ||
                value is not { symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                Parents.at(value.left) != local.left || get_symbol(value.symbol, c).function != value.left ||
                values[value.symbol].Count() != 1 || names.Contains(value.symbol)) continue;
            var function = N(value.left);
            int form = get_token(value.token, c).text;
            if (function is not { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0,
                    constant: false, internal_continuation: false } || function.symbol != value.symbol ||
                PlainClasses.Methods.Contains(function.symbol) || PlainClasses.ErasedFunctions.Contains(function.symbol) ||
                LocalArrowFunctions.ContainsKey(function.symbol) || TypedCallbackTargets.Contains(function.symbol) ||
                TypedScheduledCallbacks.Contains(function.symbol)) continue;
            bool arrow = function.third == 0 && is_text(form, "arrow function", c);
            bool ordinary = is_text(form, "function", c) && N(function.third) is { kind: NodeKind.Undefined } prototype &&
                is_text(get_token(prototype.token, c).text, "function prototype", c);
            if ((!arrow && !ordinary) ||
                MlirPlainClasses.OrdinaryCallSites(c, this, local.symbol, function, names, incoming) is not {} sites ||
                sites.Calls.Any(LocalArrowCalls.ContainsKey)) continue;
            pending.Add((id, host, local.symbol, sites));
        }

        // A helper can be reached through another helper already proved to
        // have only direct calls. No unproved call cycle can establish an entry.
        bool changed;
        do
        {
            changed = false;
            foreach (var (declaration, host, binding, sites) in pending)
            {
                int symbol = sites.Function.symbol;
                bool acrossCallback = false;
                var ready = new Dictionary<int, bool>();
                if (selected.ContainsKey(symbol) || !sites.Calls.All(ReadyAt) || !acrossCallback) continue;
                selected.Add(symbol, (binding, sites));
                changed = true;

                bool ReadyAt(int site)
                {
                    if (ready.TryGetValue(site, out bool proved)) return proved;
                    ready.Add(site, false);
                    int caller = scalar_owner(site, Parents, c);
                    if (caller == host)
                        proved = BindingPrecedes(declaration, site, incoming, c);
                    else if (caller != 0 && InsideFunctionBody(site, caller, incoming, c))
                    {
                        int target = N(caller).symbol;
                        if (immediate.TryGetValue(target, out var recursive))
                            proved = ReadyAt(recursive.Sites.Calls[0]);
                        else if (schedulers.TryGetValue(caller, out int scheduler) && Parents.at(caller) == N(scheduler).children)
                        {
                            acrossCallback = true;
                            proved = ReadyAt(scheduler);
                        }
                        else if (selected.TryGetValue(target, out var helper))
                            proved = helper.Sites.Calls.All(ReadyAt);
                    }
                    return ready[site] = proved;
                }
            }
        } while (changed);
        return selected;
    }

    void PlanScheduledCallCandidates(Compiler c)
    {
        if (ScheduledCallRoutes(c) is not {} routes) return;
        var immediate = FindRecursiveImmediateCalls(c, routes.Incoming, routes.References, routes.Schedulers);
        var existing = localArrowCandidates.Values.Select(arrow => arrow.Sites).ToArray();
        var functions = existing.Select(site => site.Function.symbol).ToHashSet();
        var calls = existing.SelectMany(site => site.Calls).ToHashSet();
        var helpers = FindScheduledLocalCalls(c, routes.Incoming, routes.References, routes.Schedulers, immediate);
        foreach (var (symbol, (_, sites)) in helpers)
        {
            if (functions.Contains(symbol) || sites.Calls.Any(calls.Contains)) continue;
            scheduledRecordCallCandidates.Add(symbol, sites);
            calls.UnionWith(sites.Calls);
        }
        PlanScheduledListCallbacks(c, routes, immediate);

        var reads = routes.References.ToLookup(id => get_node(id, c).symbol);
        foreach (var (id, binding) in Declarations)
        {
            var parameter = binding.Source;
            if (!binding.IsParameter || !Captured.Contains(parameter.symbol) ||
                CapturedOnlyByLocalArrows(parameter.symbol) || !OrdinaryForwardingParameter(parameter) ||
                parameter.type == 0) continue;
            var kind = get_type(parameter.type, c).kind;
            bool array = PlainClasses.HasClassArrayMethods && kind == TypeKind.Array;
            bool record = !parameter.constant && kind is TypeKind.Shape or TypeKind.Any;
            if (!array && !record) continue;
            int host = scalar_owner(id, Parents, c);
            if (host == 0 || FindScheduledCaptureReaders(c, routes, immediate, helpers, reads[parameter.symbol],
                host, id, isParameter: true) is not { Count: > 0 }) continue;
            if (array) scheduledArrayCaptureCandidates.Add(parameter.symbol);
            else ScheduledRecordCaptureCandidates.Add(parameter.symbol);
        }
    }

    internal bool IsScheduledLocalCall(int symbol) =>
        RecursiveImmediateEntries.ContainsKey(symbol) || ScheduledLocalHelpers.Contains(symbol);

    internal bool IsScheduledRecordCallCandidate(int symbol) => scheduledRecordCallCandidates.ContainsKey(symbol);
}
