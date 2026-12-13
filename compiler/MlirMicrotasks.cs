using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly record struct TypedScheduledCall(Node Callback, int ModuleAlias, int? TimeoutDelay);
    internal readonly Dictionary<int, TypedScheduledCall> TypedScheduledCalls = [];
    internal readonly HashSet<int> TypedScheduledCallbacks = [];
    internal readonly Dictionary<int, bool> TypedMicrotaskAliases = [];

    void PlanTypedScheduledCalls(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var calls = ids.Where(id => N(id) is { kind: NodeKind.Call, left: not 0 } call &&
            (IsQueue(N(call.left)) || IsTimeout(N(call.left)))).ToArray();
        var aliases = Declarations.Where(entry => !entry.Value.IsVar && !entry.Value.IsParameter &&
            entry.Value.Source is { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } source &&
            QueueInitializer(source.left, out _)).ToArray();
        if (calls.Length == 0 && aliases.Length == 0) return;
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        foreach (int id in calls)
        {
            var call = N(id);
            bool timeout = IsTimeout(N(call.left));
            if (!TryCallback(id, out var function, timeout)) continue;
            int? delay = timeout ? N(call.children).next : null;
            SelectCall(id, function, 0, delay);
        }

        if (aliases.Length == 0 || names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var nestedFunctions = ids.Where(id => N(id).kind == NodeKind.Function)
            .ToLookup(id => Parents.at(id) == 0 ? 0 : scalar_owner(Parents.at(id), Parents, c));
        foreach (var (declaration, alias) in aliases)
        {
            int symbol = alias.Storage.symbol;
            bool isModule = alias.Scope == 0;
            if (declarations[symbol].Count() != 1 || RootFunctions.ContainsKey(symbol) ||
                StaticBindings.ContainsKey(symbol) || (isModule ? !module.Contains(declaration) : Captured.Contains(symbol)) ||
                incoming[alias.Source.left] != 1 || !QueueInitializer(alias.Source.left, out int fallback)) continue;
            var dormant = new List<int>();
            if (fallback != 0 && !CollectFallback(fallback, dormant)) continue;
            var sites = new List<(int Call, Node Callback)>();
            bool valid = true;
            foreach (int reference in names[symbol])
            {
                int call = Parents.at(reference);
                if (call == 0 || N(call).left != reference || incoming[reference] != 1 ||
                    !TryCallback(call, out var function) ||
                    (!isModule && !BindingPrecedes(declaration, reference, incoming, c)))
                {
                    valid = false;
                    break;
                }
                sites.Add((call, function));
            }
            if (!valid) continue;
            TypedMicrotaskAliases.Add(symbol, isModule);
            Captured.Remove(symbol);
            PlainClasses.ErasedFunctions.UnionWith(dormant);
            foreach (var (call, function) in sites) SelectCall(call, function, isModule ? symbol : 0);
        }

        bool TryCallback(int id, out Node function, bool timeout = false)
        {
            function = default;
            var call = N(id);
            int parent = Parents.at(id);
            if (call is not { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0, children: not 0 } ||
                parent == 0 || incoming[id] != 1 || N(parent) is not { kind: NodeKind.Expression } statement ||
                statement.left != id || incoming[call.children] != 1 ||
                N(call.children) is not { kind: NodeKind.FunctionValue, left: not 0, symbol: not 0, constant: false,
                    right: 0, third: 0, fourth: 0, children: 0 } callback ||
                values[callback.symbol].Count() != 1 || names.Contains(callback.symbol) ||
                get_symbol(callback.symbol, c).function != callback.left ||
                N(callback.left) is not { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0,
                    children: 0, internal_continuation: false } body) return false;
            int form = get_token(callback.token, c).text;
            if (!(body.third == 0 && is_text(form, "arrow function", c)) &&
                !(timeout && is_text(form, "function", c) && N(body.third) is { kind: NodeKind.Undefined } prototype &&
                    is_text(get_token(prototype.token, c).text, "function prototype", c))) return false;
            if (callback.next != 0)
            {
                var delay = N(callback.next);
                if (!timeout || incoming[callback.next] != 1 || delay.next != 0 || delay.kind == NodeKind.Spread ||
                    delay.kind != NodeKind.Undefined && (delay.type == 0 || get_type(delay.type, c).kind != TypeKind.Number))
                    return false;
            }
            function = body;
            return true;
        }

        void SelectCall(int id, Node function, int moduleAlias, int? timeoutDelay = null)
        {
            TypedScheduledCalls.Add(id, new(function, moduleAlias, timeoutDelay));
            TypedScheduledCallbacks.Add(function.symbol);
        }

        bool QueueInitializer(int id, out int fallback)
        {
            fallback = 0;
            var initializer = N(id);
            if (IsQueue(initializer)) return true;
            if (initializer is not { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 } ||
                !IsQueue(N(initializer.right)) || !BuiltinFunctionTest(N(initializer.left), out var tested) ||
                !IsQueue(tested)) return false;
            // The runtime provides this native global as a read-only binding.
            fallback = initializer.third;
            return true;
        }

        bool CollectFallback(int id, List<int> dormant)
        {
            var node = N(id);
            if (incoming[id] != 1) return false;
            if (node is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 } &&
                BuiltinFunctionTest(N(node.left), out _))
                return CollectFallback(node.right, dormant) && CollectFallback(node.third, dormant);
            if (node is { kind: NodeKind.BuiltinNamespace or NodeKind.Name or NodeKind.Undefined or NodeKind.Number or
                NodeKind.String or NodeKind.Boolean or NodeKind.Null, left: 0, right: 0, third: 0, fourth: 0, children: 0 }) return true;
            if (node is not { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0,
                    constant: false } || incoming[node.left] != 1 || values[node.symbol].Count() != 1 ||
                names.Contains(node.symbol) || RootFunctions.ContainsKey(node.symbol) || nestedFunctions.Contains(node.left) ||
                Parents.at(node.left) != id || get_symbol(node.symbol, c).function != node.left ||
                N(node.left) is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                    internal_continuation: false } function || function.symbol != node.symbol) return false;
            dormant.Add(node.symbol);
            return true;
        }

        bool BuiltinFunctionTest(Node test, out Node builtin)
        {
            builtin = default;
            if (test is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 }) return false;
            int op = get_token(test.token, c).text;
            if (!is_text(op, "==", c) && !is_text(op, "===", c)) return false;
            return Matches(N(test.left), N(test.right), out builtin) || Matches(N(test.right), N(test.left), out builtin);

            bool Matches(Node kind, Node text, out Node target)
            {
                target = default;
                if (kind is not { kind: NodeKind.TypeOf, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                    text is not { kind: NodeKind.String, left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                    !is_text(get_token(text.token, c).text, "function", c)) return false;
                target = N(kind.left);
                return target is { kind: NodeKind.BuiltinNamespace, left: 0, right: 0, third: 0, fourth: 0, children: 0 };
            }
        }

        bool IsQueue(Node target) =>
            target is { kind: NodeKind.BuiltinNamespace, left: 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            is_text(get_token(target.token, c).text, "queueMicrotask", c);

        bool IsTimeout(Node target) =>
            target is { kind: NodeKind.BuiltinNamespace, left: 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            is_text(get_token(target.token, c).text, "setTimeout", c);
    }

    sealed record ScheduledRoutes(int[] References, int[] Incoming, Dictionary<int, int> Schedulers);

    ScheduledRoutes ScheduledCallRoutes(Compiler c)
    {
        if (TypedScheduledCalls.Count == 0 || Captured.Count == 0) return null;
        Node N(int id) => get_node(id, c);
        var references = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name).ToArray();
        if (references.Any(id => is_text(N(id).name, "eval", c))) return null;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var schedulers = TypedScheduledCalls.Where(entry => !PlainClasses.Methods.Contains(entry.Value.Callback.symbol) &&
                !PlainClasses.ClosureMethods.ContainsKey(entry.Value.Callback.symbol) &&
                !LocalArrowFunctions.ContainsKey(entry.Value.Callback.symbol) &&
                !TypedCallbackTargets.Contains(entry.Value.Callback.symbol))
            .ToDictionary(entry => get_symbol(entry.Value.Callback.symbol, c).function, entry => entry.Key);
        return new(references, incoming, schedulers);
    }

    HashSet<int> FindScheduledCaptureReaders(Compiler c, ScheduledRoutes routes,
        IReadOnlyDictionary<int, RecursiveImmediateCall> immediate,
        IReadOnlyDictionary<int, (int Binding, MlirPlainClasses.RootCallSites Sites)> helpers,
        IEnumerable<int> uses, int host, int declaration, bool isParameter)
    {
        var incoming = routes.Incoming;
        var readers = new HashSet<int>();
        var proven = new Dictionary<(int Site, int Destination), bool>();
        return uses.All(site => Follow(site, host)) ? readers : null;

        bool Follow(int site, int destination)
        {
            var key = (site, destination);
            if (proven.TryGetValue(key, out bool ready)) return ready;
            proven.Add(key, false);
            return proven[key] = FollowEntry(site, destination);
        }

        bool FollowEntry(int site, int destination)
        {
            if (incoming[site] != 1) return false;
            int reader = scalar_owner(site, Parents, c);
            if (reader == destination)
            {
                if (destination != host || isParameter)
                    return InsideFunctionBody(site, destination, incoming, c);
                return BindingPrecedes(declaration, site, incoming, c);
            }
            if (reader == 0 || !InsideFunctionBody(site, reader, incoming, c)) return false;
            int symbol = get_node(reader, c).symbol;
            if (immediate.TryGetValue(symbol, out var recursive))
            {
                int entry = recursive.Sites.Calls[0];
                // Even recursive callers that only reschedule need to
                // carry the enclosing holder into the next invocation.
                if (readers.Add(symbol) && recursive.Sites.Calls.Any(call =>
                        call != entry && !Follow(call, reader))) return false;
                return Follow(entry, destination);
            }
            if (helpers.TryGetValue(symbol, out var helper))
            {
                readers.Add(symbol);
                return helper.Sites.Calls.All(call => Follow(call, destination));
            }
            if (!routes.Schedulers.TryGetValue(reader, out int scheduler) ||
                Parents.at(reader) != get_node(scheduler, c).children) return false;
            readers.Add(symbol);
            return Follow(scheduler, destination);
        }
    }

    void PlanScheduledCallbackState(Compiler c)
    {
        if (ScheduledCallRoutes(c) is not {} routes) return;
        var (references, incoming, schedulers) = routes;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Owner(int id) => scalar_owner(id, Parents, c);

        var immediate = FindRecursiveImmediateCalls(c, incoming, references, schedulers);
        var helpers = FindScheduledLocalCalls(c, incoming, references, schedulers, immediate);
        foreach (var (symbol, call) in immediate)
        {
            SelectDirectLocalFunction(call.Binding, new(call.Sites, []));
            VoidDirectArrows.Add(symbol);
            RecursiveImmediateEntries.Add(symbol, call.Sites.Calls[0]);
            PlainClasses.ErasedFunctions.Add(call.Factory);
            Captured.Remove(call.Binding);
        }
        foreach (var (symbol, (binding, sites)) in helpers)
        {
            SelectDirectLocalFunction(binding, new(sites, []));
            MarkVoidDirectArrow(sites, c);
            ScheduledLocalHelpers.Add(symbol);
            Captured.Remove(binding);
        }
        FinishScheduledEmptyOptions(c, routes, immediate, helpers);
        var names = references.Where(id => Captured.Contains(N(id).symbol) && !ElidedScheduledCallbackReads.Contains(id))
            .ToLookup(id => N(id).symbol);
        foreach (var (symbol, host) in scheduledCallbackPresence)
            if (names[symbol].All(read => Owner(read) == host)) Captured.Remove(symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var states = new Dictionary<int, (Dictionary<int, MlirPlainClasses.Field> Fields, HashSet<int> Targets)>();
        var arrayLiterals = new Dictionary<int, int>();
        foreach (var reads in names)
        {
            int symbol = reads.Key;
            bool projectedPresence = scheduledCallbackPresence.ContainsKey(symbol);
            bool arrayParameter = pendingScheduledArrayParameters.Contains(symbol);
            bool recordParameter = PendingScheduledRecordParameters.Contains(symbol);
            if (declarations[symbol].Count() != 1 ||
                (!projectedPresence && !arrayParameter && !recordParameter && BindingAlreadyTyped(symbol)) ||
                LocalArrowCells.ContainsKey(symbol) || LocalArrowArrayReferences.Contains(symbol) ||
                VisitorStateFields.ContainsKey(symbol) || IsOmittedOptionBinding(symbol) ||
                EmptyOptionParameters.Contains(symbol) || ClosedScalarParameters.GetValueOrDefault(symbol) == PrimitiveValueStorage ||
                PrimitiveLocals.Contains(symbol) || PrimitiveIndexLocals.Contains(symbol)) continue;
            var (declaration, binding) = declarations[symbol].Single();
            int host = Owner(declaration);
            var function = N(host);
            int hostSymbol = function.symbol;
            if (hostSymbol == 0 || function.internal_continuation || VisitorStates.ContainsKey(hostSymbol) || binding.IsVar)
                continue;
            int fieldName = binding.Storage.name;
            MlirPlainClasses.Field[] receiverLayout = null;
            if (fieldName == 0)
            {
                if (!binding.IsParameter || function.fourth != declaration || declaration != function.children ||
                    !PlainClasses.Methods.Contains(hostSymbol) || PlainClasses.Constructors.Contains(hostSymbol) ||
                    !PlainClasses.Receivers.TryGetValue(symbol, out receiverLayout)) continue;
                fieldName = get_token(binding.Source.token, c).text;
                if (!is_text(fieldName, "this", c) || reads.Any(read =>
                    N(Parents.at(read)) is not { kind: NodeKind.ResolveThis, constant: false } resolve || resolve.left != read))
                    continue;
            }
            string storage = projectedPresence ? "i1" : ScalarClosureStorage(binding.Storage, c);
            if (arrayParameter) storage = TypedArrayBindings[symbol];
            var recordLayout = recordParameter ? PlainClasses.LocalInstances[symbol] : receiverLayout;
            if (recordLayout != null) storage = "!tsnet.clr_record";
            MlirPlainClasses.Field[] rowLayout = null;
            int arrayLiteral = 0;
            if (PlainClasses.PendingScheduledRecordLists.Contains(symbol))
            {
                storage = PlainClasses.SparseRecordLists.Contains(symbol)
                    ? MlirPlainClasses.NumericRecordMapStorage : "!tsnet.clr_record_list";
                rowLayout = PlainClasses.Lists[symbol];
            }
            if (binding.IsParameter)
            {
                bool projectedDefault = projectedPresence && HasScheduledCallbackDefault(binding.Source);
                if (storage == null || (!projectedDefault && !OrdinaryForwardingParameter(binding.Source)) ||
                    receiverLayout == null && (N(function.fourth).symbol == symbol || PlainClasses.Receivers.ContainsKey(symbol)) ||
                    StringOrRegExpParameters.Contains(symbol)) continue;
            }
            else
            {
                if (binding.Source is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 })
                    continue;
                int block = Parents.at(declaration), body = function.left;
                // A field in the host's state has exactly one lifetime per invocation.
                if (block != body && (Parents.at(block) != body || !IsDeclaratorGroup(block, incoming, c))) continue;
                if (storage == null)
                {
                    storage = ScheduledArrayStorage(binding.Storage, incoming, c, out arrayLiteral);
                    if (storage == null || !reads.All(read =>
                            MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true))) continue;
                }
            }

            if (FindScheduledCaptureReaders(c, routes, immediate, helpers, reads, host, declaration, binding.IsParameter)
                is not { Count: > 0 } readers) continue;
            if (!states.TryGetValue(hostSymbol, out var plan))
                states.Add(hostSymbol, plan = ([], []));
            plan.Fields.Add(symbol, new(fieldName, 0, storage, Nested: recordLayout, RowLayout: rowLayout));
            plan.Targets.UnionWith(readers);
            if (arrayLiteral != 0) arrayLiterals.Add(symbol, arrayLiteral);
        }

        var owners = states.Values.SelectMany(plan => plan.Targets).ToLookup(target => target);
        foreach (var (host, (fields, targets)) in states)
        {
            // A closed Action can carry one receiver. Leave both lifetimes intact
            // when a callback would need fields from two separate invocations.
            if (targets.Any(target => owners[target].Count() != 1) ||
                fields.Values.Select(field => field.Name).Distinct().Count() != fields.Count) continue;
            var state = new MlirPlainClasses.ClosureObject(null, fields, fields.Values.ToArray());
            VisitorStates.Add(host, state);
            foreach (var (symbol, field) in fields)
            {
                if (field.Storage is StringArrayStorage or NumericArrayStorage)
                {
                    if (!pendingScheduledArrayParameters.Remove(symbol))
                        TypedArrayBindings.Add(symbol, field.Storage);
                    if (arrayLiterals.TryGetValue(symbol, out int literal))
                        (field.Storage == StringArrayStorage ? StringArrayLiterals : NumericArrayLiterals).Add(literal);
                }
                // The method itself keeps using its receiver argument.
                if (!PlainClasses.Receivers.ContainsKey(symbol)) VisitorStateFields.Add(symbol, field);
                PendingScheduledRecordParameters.Remove(symbol);
                PlainClasses.PendingScheduledRecordLists.Remove(symbol);
                Captured.Remove(symbol);
            }
            foreach (int target in targets)
            {
                PlainClasses.ClosureMethods.Add(target, state);
                PlainClasses.Methods.Add(target);
                if (IsScheduledLocalCall(target))
                {
                    UpdateDirectLocalFunction(LocalArrowFunctions[target] with { UsesVisitorState = true });
                    continue;
                }
                VisitorStateCallbacks.Add(target);
                VoidCallbackTargets.Add(target);
            }
        }
        if (ScheduledLocalHelpers.Count != 0)
            PublishArrayParameters(FindLocalArrayParameters(c,
                ScheduledLocalHelpers.Select(symbol => LocalArrowFunctions[symbol].Sites), incoming: incoming));
    }

    string ScheduledArrayStorage(Node binding, int[] incoming, Compiler c, out int literal)
    {
        literal = 0;
        var element = ScalarArrayElement(binding, c);
        int initializer = binding.left;
        if (element is not (TypeKind.String or TypeKind.Number) || initializer == 0 || incoming[initializer] != 1) return null;
        if (element == TypeKind.String && IsTypedStringArrayExpression(initializer, c, requirePresent: true))
            return StringArrayStorage;
        var source = get_node(initializer, c);
        if (element == TypeKind.Number && source.kind == NodeKind.Name &&
            TypedArrayBindings.GetValueOrDefault(source.symbol) == NumericArrayStorage) return NumericArrayStorage;
        if (!CanSelectLocalArrayLiteral(initializer, element, incoming, c)) return null;
        literal = initializer;
        return element == TypeKind.String ? StringArrayStorage : NumericArrayStorage;
    }
}

internal sealed partial class MlirFrontend
{
    const string ScheduledActionType = "!tsnet.clr_delegate<() -> ()>";

    sealed partial class Body
    {
        Value EnqueueScheduledCall(MlirCapturePlan.TypedScheduledCall call, Node source)
        {
            if (call.ModuleAlias != 0)
                Line($"\"tsnet.static_check\"() {{slot = \"{call.ModuleAlias}\"}} : () -> ()");
            var action = owner.captures.VisitorStateCallbacks.Contains(call.Callback.symbol)
                ? CreateTypedCallback(call.Callback, DeclaringCallbackState(call.Callback))
                : Instruction(
                    $"\"tsnet.clr_delegate\"() {{callee = @{owner.FunctionName(call.Callback)}}} : () -> {ScheduledActionType}",
                    ScheduledActionType);
            if (call.TimeoutDelay is int delay)
                Effect("__tsnet_typed_timeout_enqueue", action, NumericValue(OptionalNumberOperand(delay, source, exact: true), source));
            else Effect("__tsnet_typed_microtask_enqueue", action);
            return new("", "void");
        }

        Value DeclaringCallbackState(Node callback)
        {
            var state = owner.captures.PlainClasses.ClosureMethods[callback.symbol];
            if (ReferenceEquals(state, ClosureMethod)) return ClosureReceiver(state);
            if (function is {} fn && ReferenceEquals(state, owner.captures.VisitorStates.GetValueOrDefault(fn.symbol)))
                return VisitorState();
            throw RejectTyped(callback, "A callback needs its declaring function's state");
        }
    }
}
