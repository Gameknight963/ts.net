using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, MlirPlainClasses.RootCallSites> ScheduledListCallbackSites = [];
    readonly Dictionary<int, int> scheduledCallbackPresence = [];
    readonly Dictionary<int, int> scheduledCallbackCallOwners = [];
    readonly HashSet<ScheduledGuardHop> scheduledCallbackGuardHops = [];
    internal readonly HashSet<int> ElidedScheduledCallbackReads = [];
    internal readonly HashSet<int> ElidedScheduledCallbackCallees = [];
    internal readonly Dictionary<int, (int Read, bool PresentOnTrue)> ScheduledCallbackTypeTests = [];
    readonly Dictionary<int, int> scheduledCallbackDefaults = [];
    sealed record CallbackFormal(int Host, int Function, int[] Actuals, int[] Calls, int Default);
    readonly record struct ScheduledGuardHop(int Body, int Site, bool Recursive = false);

    internal bool HasScheduledCallbackDefault(Node parameter) => parameter.left != 0 &&
        scheduledCallbackDefaults.GetValueOrDefault(parameter.symbol) == parameter.left;

    internal static bool PureCallbackUndefined(int id, Compiler c) => IsExplicitUndefined(id, c) &&
        get_node(id, c) is { right: 0, third: 0, fourth: 0, children: 0 };

    void PlanScheduledListCallbacks(Compiler c, ScheduledRoutes routes,
        IReadOnlyDictionary<int, RecursiveImmediateCall> recursiveEntries)
    {
        if (routes.Schedulers.Count == 0) return;
        var (references, incoming, schedulers) = routes;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Owner(int id) => scalar_owner(id, Parents, c);
        var names = references.ToLookup(id => N(id).symbol);
        var definitions = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var values = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
            .ToLookup(id => N(id).symbol);
        ILookup<int, int> functionDeclarations = null;
        var formals = new Dictionary<int, CallbackFormal>();
        var destinations = new Dictionary<int, int>();
        var ambiguous = new HashSet<int>();
        bool SupportsDefault(Node parameter) => parameter.left != 0 && incoming[parameter.left] == 1 &&
            (EmptyOptionDefault(parameter, c) ||
             MlirPlainClasses.OrdinaryDefaultParameter(parameter) && PureCallbackUndefined(parameter.left, c));
        foreach (var sites in MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming,
                canOmit: SupportsDefault, supportsDefault: SupportsDefault)
            .Where(sites => RootFunctions.ContainsKey(sites.Function.symbol))
            .Concat(PlainClasses.ClosedClassCallSites(c, this, names, incoming)))
        {
            int function = sites.Function.symbol;
            int host = get_symbol(function, c).function;
            int position = 0;
            foreach (int parameterId in MlirPlainClasses.CallbackNodes(c, sites.Function.children))
            {
                int ordinal = position++;
                var parameter = N(parameterId);
                int symbol = parameter.symbol;
                if (!OrdinaryForwardingParameter(parameter) && !SupportsDefault(parameter) ||
                    parameter.type == 0 || get_type(parameter.type, c).kind is not (TypeKind.Shape or TypeKind.Any) ||
                    definitions[symbol].Count() != 1 || BindingAlreadyTyped(symbol) ||
                    IsOmittedOptionBinding(symbol) || EmptyOptionParameters.Contains(symbol)) continue;
                var actuals = sites.Arguments.Select(arguments => arguments[ordinal]).ToArray();
                if (!formals.TryAdd(symbol, new(host, function, actuals, sites.Calls, parameter.left))) return;
                foreach (var (call, actual) in sites.Calls.Zip(actuals))
                    if (actual != 0 && incoming[actual] == 1 && incoming[call] == 1 && Parents.at(actual) == call &&
                        !destinations.TryAdd(actual, symbol)) ambiguous.Add(actual);
            }
        }
        if (formals.Count == 0) return;
        var hosts = formals.Values.Select(formal => formal.Host).ToHashSet();
        var locals = new Dictionary<int, int[]>();
        var localWrites = new HashSet<int>();
        foreach (var (id, binding) in Declarations)
        {
            if (binding.IsParameter || binding.IsVar || binding.Scope <= 0 ||
                binding.Source is not { kind: NodeKind.Variable, left: not 0,
                    right: 0, third: 0, fourth: 0, children: 0 } local ||
                definitions[local.symbol].Count() != 1 || Captured.Contains(local.symbol) ||
                BindingAlreadyTyped(local.symbol) || IsOmittedOptionBinding(local.symbol) ||
                !LocalCallbackValue(local.left) || incoming[id] != 1 ||
                incoming[local.left] != 1 || Parents.at(local.left) != id) continue;
            int host = Owner(id);
            if (!hosts.Contains(host) || !InsideFunctionBody(id, host, incoming, c) ||
                !names[local.symbol].All(read => Owner(read) == host && BindingPrecedes(id, read, incoming, c))) continue;
            var inputs = new List<int> { local.left };
            if (!local.constant)
                foreach (int read in names[local.symbol])
                {
                    int assignmentId = Parents.at(read);
                    var assignment = N(assignmentId);
                    if (!PlainAssignment(assignment, c) || assignment.left != read ||
                        incoming[assignmentId] != 1 || incoming[assignment.right] != 1 ||
                        Parents.at(assignment.right) != assignmentId || !LocalCallbackValue(assignment.right)) continue;
                    int statementId = Parents.at(assignmentId);
                    if (statementId == 0 || incoming[statementId] != 1 ||
                        N(statementId) is not { kind: NodeKind.Expression, left: var value } || value != assignmentId) continue;
                    localWrites.Add(read);
                    inputs.Add(assignment.right);
                }
            locals.Add(local.symbol, inputs.ToArray());
            foreach (int input in inputs)
                if (!destinations.TryAdd(input, local.symbol)) ambiguous.Add(input);
        }

        foreach (int seed in formals.Keys)
        {
            if (!Captured.Contains(seed) || scheduledCallbackPresence.ContainsKey(seed) ||
                !names[seed].Any(read => GuardedInvocation(read, seed) != null)) continue;
            Node target = default;
            var leaves = new Dictionary<int, Node>();
            var typeTests = new Dictionary<int, (int Read, bool PresentOnTrue)>();
            var calls = new Dictionary<int, int>();
            var guardHops = new HashSet<ScheduledGuardHop>();
            var members = new HashSet<int> { seed };
            var pending = new Queue<int>();
            pending.Enqueue(seed);
            bool valid = true;
            while (valid && pending.TryDequeue(out int member))
            {
                valid = !BindingAlreadyTyped(member) && AcceptInputs(member) &&
                    names[member].All(read => AcceptRead(read, member));
            }
            if (!valid || target.symbol == 0 || calls.Count == 0 || !ObjectDefaultsAreUnused()) continue;
            var directCalls = new HashSet<int>();
            if (RootFunctions.ContainsKey(target.symbol))
            {
                if (!names[target.symbol].All(read => leaves.GetValueOrDefault(read).symbol == target.symbol ||
                        AcceptDirectCall(read))) continue;
                Captured.Remove(target.symbol);
            }

            var listCalls = calls.Keys.Concat(directCalls).ToArray();
            ScheduledListCallbackSites.Add(target.symbol,
                new(target, listCalls, listCalls.Select(call => new[] { N(call).children }).ToArray()));
            scheduledCallbackGuardHops.UnionWith(guardHops);
            foreach (int member in members)
            {
                ProjectedCallbackBindings.Add(member);
                if (!formals.TryGetValue(member, out var formal)) continue;
                scheduledCallbackPresence.Add(member, formal.Host);
                ProjectedCallbackArguments.Add(member);
                if (formal.Default != 0) scheduledCallbackDefaults.Add(member, formal.Default);
                foreach (int call in formal.Calls) scheduledCallbackCallOwners[call] = formal.Function;
            }
            foreach (var (argument, function) in leaves)
                ProjectedCallbackOptionValues.Add(argument, (default, function));
            foreach (var (comparison, test) in typeTests) ScheduledCallbackTypeTests.Add(comparison, test);
            TypedCallbackTargets.Add(target.symbol);
            VoidCallbackTargets.Add(target.symbol);
            foreach (var (call, read) in calls)
            {
                TypedCallbackCalls.Add(call, target);
                DirectCallbackCalls.Add(call);
                ElidedScheduledCallbackReads.Add(read);
                ElidedScheduledCallbackCallees.Add(N(call).left);
            }

            bool AcceptDirectCall(int read)
            {
                int id = Parents.at(read);
                if (id == 0 || incoming[read] != 1 || incoming[id] != 1 || calls.ContainsKey(id) ||
                    N(id) is not { kind: NodeKind.Call, left: var callee, right: 0,
                        third: 0, fourth: 0, children: not 0 } call || callee != read) return false;
                int argument = call.children, statement = Parents.at(id);
                return incoming[argument] == 1 && Parents.at(argument) == id &&
                    N(argument) is { next: 0, kind: not NodeKind.Spread } &&
                    !PureCallbackUndefined(argument, c) && statement != 0 && incoming[statement] == 1 &&
                    N(statement) is { kind: NodeKind.Expression, left: var expression } &&
                    expression == id && directCalls.Add(id);
            }

            void Follow(int symbol)
            {
                if (members.Add(symbol)) pending.Enqueue(symbol);
            }

            bool ObjectDefaultsAreUnused()
            {
                var defaults = members.Where(member => formals.TryGetValue(member, out var formal) &&
                    N(formal.Default).kind == NodeKind.Object).ToArray();
                if (defaults.Length == 0) return true;

                // Prove presence starting with callback values already verified
                // by this component. A forwarding cycle cannot prove itself.
                var present = new HashSet<int>();
                bool changed;
                do
                {
                    changed = false;
                    foreach (int member in members)
                    {
                        if (present.Contains(member) || !formals.TryGetValue(member, out var formal) ||
                            !formal.Actuals.All(actual => leaves.GetValueOrDefault(actual).symbol != 0 ||
                                N(actual) is { kind: NodeKind.Name } forwarded && present.Contains(forwarded.symbol)))
                            continue;
                        present.Add(member);
                        changed = true;
                    }
                } while (changed);
                return defaults.All(present.Contains);
            }

            bool AcceptInputs(int member)
            {
                var inputs = formals.TryGetValue(member, out var formal) ? formal.Actuals : locals[member];
                return inputs.All(input => AcceptActual(input, member));
            }

            bool AcceptActual(int actual, int destination)
            {
                if (actual == 0) return true;
                if (ambiguous.Contains(actual) || destinations.GetValueOrDefault(actual) != destination ||
                    ProjectedCallbackOptionValues.ContainsKey(actual)) return false;
                if (PureCallbackUndefined(actual, c))
                {
                    leaves.TryAdd(actual, default);
                    return true;
                }
                var value = N(actual);
                if (value.kind == NodeKind.Name && (formals.ContainsKey(value.symbol) || locals.ContainsKey(value.symbol)))
                {
                    Follow(value.symbol);
                    return true;
                }
                if (ScheduledListCallbackSites.ContainsKey(value.symbol) ||
                    TypedCallbackTargets.Contains(value.symbol)) return false;
                Node function;
                if (value.kind == NodeKind.Name)
                {
                    if (value is not { left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                        !RootFunctions.TryGetValue(value.symbol, out function) || WrittenFunctions.Contains(value.symbol) ||
                        definitions.Contains(value.symbol) || values.Contains(value.symbol) ||
                        TypedClosures.ContainsKey(value.symbol) || IgnoredCallbackParameters.ContainsKey(value.symbol) ||
                        N(function.third) is not { kind: NodeKind.Undefined } prototype ||
                        !is_text(get_token(prototype.token, c).text, "function prototype", c)) return false;
                    functionDeclarations ??= Enumerable.Range(1, c.node_store.count())
                        .Where(id => N(id).kind == NodeKind.Function).ToLookup(id => N(id).symbol);
                    if (functionDeclarations[value.symbol].Count() != 1 ||
                        functionDeclarations[value.symbol].Single() != get_symbol(value.symbol, c).function) return false;
                }
                else
                {
                    if (Owner(actual) != 0 || value is not { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0,
                            right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                        names.Contains(value.symbol) || values[value.symbol].Count() != 1 ||
                        Parents.at(value.left) != actual || get_symbol(value.symbol, c).function != value.left) return false;
                    function = N(value.left);
                    if (function.third != 0) return false;
                }
                if (function is not { kind: NodeKind.Function, left: not 0, right: 0,
                        fourth: 0, children: not 0, internal_continuation: false } ||
                    function.symbol != value.symbol || !HasOnlyBareReturns(function.left, c) ||
                    target.symbol != 0 && target.symbol != function.symbol) return false;
                var formal = N(function.children);
                if (formal.next != 0 || !OrdinaryForwardingParameter(formal) ||
                    formal.type == 0 || get_type(formal.type, c).kind is not (TypeKind.Array or TypeKind.Any)) return false;
                target = function;
                leaves.TryAdd(actual, function);
                return true;
            }

            bool AcceptRead(int read, int symbol)
            {
                if (ambiguous.Contains(read)) return false;
                if (localWrites.Contains(read)) return true;
                if (destinations.TryGetValue(read, out int destination))
                {
                    Follow(destination);
                    return true;
                }
                int parent = Parents.at(read);
                if (incoming[read] != 1 || parent == 0 || incoming[parent] != 1 || N(parent).left != read) return false;
                if (N(parent).kind == NodeKind.If) return true;
                if (N(parent).kind == NodeKind.TypeOf)
                {
                    int comparison = Parents.at(parent);
                    if (CallbackTypeTest(comparison) is not {} test || test.Read != read) return false;
                    return typeTests.TryAdd(comparison, test);
                }
                if (!formals.ContainsKey(symbol) || GuardedInvocation(read, symbol) is not {} invocation ||
                    !calls.TryAdd(invocation.Call, read)) return false;
                guardHops.UnionWith(invocation.Hops);
                return true;
            }
        }

        bool LocalCallbackValue(int id) => N(id) is
            { kind: NodeKind.Name, symbol: not 0, left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
            PureCallbackUndefined(id, c);

        (int Read, bool PresentOnTrue)? CallbackTypeTest(int id)
        {
            if (id == 0 || incoming[id] != 1 || N(id) is not
                { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } comparison)
                return null;
            int op = get_token(comparison.token, c).text;
            bool equal = is_text(op, "===", c);
            if (!equal && !is_text(op, "!==", c)) return null;
            int typeOf = comparison.left, literal = comparison.right;
            if (N(literal).kind == NodeKind.TypeOf) (typeOf, literal) = (literal, typeOf);
            if (incoming[typeOf] != 1 || incoming[literal] != 1 || Parents.at(typeOf) != id || Parents.at(literal) != id ||
                N(typeOf) is not { kind: NodeKind.TypeOf, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } test ||
                incoming[test.left] != 1 || Parents.at(test.left) != typeOf || N(test.left).kind != NodeKind.Name ||
                N(literal) is not { kind: NodeKind.String, left: 0, right: 0, third: 0, fourth: 0, children: 0 } tag)
                return null;
            int text = get_token(tag.token, c).text;
            bool function = is_text(text, "function", c);
            if (!function && !is_text(text, "undefined", c)) return null;
            return (test.left, function == equal);
        }

        (int Call, List<ScheduledGuardHop> Hops)? GuardedInvocation(int read, int symbol)
        {
            int callee = read, parent = Parents.at(read);
            if (N(parent) is { kind: NodeKind.Assert, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } assertion &&
                assertion.left == read && incoming[parent] == 1 &&
                is_text(get_token(assertion.token, c).text, "as", c) &&
                get_type(assertion.type, c).kind is TypeKind.Any or TypeKind.Shape)
            {
                callee = parent;
                parent = Parents.at(callee);
            }
            var use = N(parent);
            if (incoming[read] != 1 || parent == 0 || incoming[parent] != 1 || use.left != callee ||
                use is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: not 0 } ||
                N(use.children) is { kind: NodeKind.Spread } or { next: not 0 } ||
                N(Parents.at(parent)) is not { kind: NodeKind.Expression or NodeKind.Return } statement ||
                statement.left != parent || incoming[Parents.at(parent)] != 1 || TypedCallbackCalls.ContainsKey(parent)) return null;
            int body = Owner(parent);
            if (!schedulers.TryGetValue(body, out int scheduler) || Parents.at(body) != N(scheduler).children ||
                !InsideFunctionBody(parent, body, incoming, c)) return null;
            var hops = new List<ScheduledGuardHop> { new(body, scheduler) };
            // A closed recursive timer can only be entered through its IIFE
            // call. The same immutable formal remains present on re-entry.
            for (int child = scheduler, ancestor = Parents.at(child); ancestor != 0;
                 child = ancestor, ancestor = Parents.at(child))
            {
                if (incoming[ancestor] != 1) return null;
                var guard = N(ancestor);
                if (guard.kind == NodeKind.Function)
                {
                    if (child != guard.left) return null;
                    if (schedulers.TryGetValue(ancestor, out int registration) && Parents.at(ancestor) == N(registration).children)
                        hops.Add(new(ancestor, registration));
                    else if (recursiveEntries.TryGetValue(guard.symbol, out var recursive))
                    {
                        registration = recursive.Sites.Calls[0];
                        hops.Add(new(ancestor, registration, Recursive: true));
                    }
                    else return null;
                    ancestor = registration;
                    continue;
                }
                if (guard.kind != NodeKind.If) continue;
                if (guard.right == child && N(guard.left) is { kind: NodeKind.Name } condition &&
                    condition.symbol == symbol) return (parent, hops);
                if (CallbackTypeTest(guard.left) is {} test && N(test.Read).symbol == symbol &&
                    (test.PresentOnTrue ? guard.right : guard.third) == child) return (parent, hops);
            }
            return null;
        }
    }

    void ValidateScheduledListCallbacks(Compiler c)
    {
        if (scheduledCallbackGuardHops.Any(hop => !HasOriginalGuardEntry(hop)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A scheduled callback needs its original guarded entry.");
        var classFunctions = scheduledCallbackCallOwners.Values.Where(symbol => !RootFunctions.ContainsKey(symbol)).ToHashSet();
        if (scheduledCallbackCallOwners.Any(entry => !HasOriginalTarget(entry.Key, entry.Value)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A forwarded callback needs its original call target.");
        if (classFunctions.Count != 0 && PlainClasses.ClassMethodCalls.Any(call =>
                classFunctions.Contains(PlainClasses.Calls[call]) && !scheduledCallbackCallOwners.ContainsKey(call)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A forwarded callback needs closed class call sites.");
        if (ScheduledListCallbackSites.Values.Any(sites => !PlainClasses.Lists.ContainsKey(
                get_node(sites.Function.children, c).symbol)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A scheduled callback needs a proven record list argument.");
        if (ScheduledListCallbackSites.Values.Any(sites => sites.Calls.Any(call => !TypedCallbackCalls.ContainsKey(call) &&
                (!HasOriginalTarget(call, sites.Function.symbol) ||
                 PlainClasses.MissingScheduledListArguments.Contains(get_node(call, c).children)))))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A direct callback call needs its original target and list argument.");

        bool HasOriginalGuardEntry(ScheduledGuardHop hop)
        {
            int symbol = get_node(hop.Body, c).symbol;
            if (hop.Recursive) return RecursiveImmediateEntries.GetValueOrDefault(symbol) == hop.Site;
            return TypedScheduledCalls.TryGetValue(hop.Site, out var site) && site.Callback.symbol == symbol &&
                TypedScheduledCallbacks.Contains(symbol) && get_symbol(symbol, c).function == hop.Body;
        }

        bool HasOriginalTarget(int call, int function)
        {
            if (!RootFunctions.ContainsKey(function))
                return PlainClasses.ClassMethodCalls.Contains(call) && PlainClasses.Calls.GetValueOrDefault(call) == function;
            var callee = get_node(get_node(call, c).left, c);
            return callee.kind == NodeKind.Name && (callee.symbol == function ||
                ModuleFunctionAliases.GetValueOrDefault(callee.symbol).symbol == function);
        }
    }
}
