using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> EmptyOptionParameters = [];
    internal readonly HashSet<int> EmptyOptionLocals = [];
    internal readonly HashSet<int> AbsentOptionReads = [];
    internal readonly HashSet<int> EmptyOptionArguments = [];
    readonly Dictionary<int, bool> optionBranches = [];
    readonly HashSet<int> optionGuardReads = [];
    readonly List<ScheduledEmptyOptions> scheduledEmptyOptions = [];

    sealed record OptionPlan(int[] Actuals, bool DefaultsToEmpty, bool OptionalWithoutDefault, bool IsLocal = false)
    {
        internal readonly HashSet<int> Links = [];
        internal readonly HashSet<int> SuppliedFields = [];
        internal readonly List<int> Reads = [];
        internal readonly Dictionary<int, int> AbsentShortCircuits = [];
        internal bool Invalid;
        internal bool HasEntry;
        internal bool HasMissingEntry;
    }

    sealed record ScheduledEmptyOptions((int Symbol, OptionPlan Plan)[] Bindings, int[] Captures, int[] Guards);

    static bool EmptyOptionObject(Node node) => node is
        { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, children: 0, constant: false };

    internal static bool EmptyOptionDefault(Node parameter, Compiler c) =>
        MlirPlainClasses.OrdinaryDefaultParameter(parameter) && EmptyOptionObject(get_node(parameter.left, c));

    void PlanOptionProperties(Compiler c, bool classMethods = false)
    {
        Node N(int id) => get_node(id, c);
        bool EmptyObject(int id) => id != 0 && EmptyOptionObject(N(id));
        bool EmptyDefault(Node p) => EmptyOptionDefault(p, c);
        bool OptionalRecordParameter(Node parameter) => MlirPlainClasses.OptionalRecordCandidate(parameter, c);
        bool Candidate(Node parameter) => classMethods
            ? MlirPlainClasses.DefaultMethodOptions(parameter, c) ||
                MlirPlainClasses.OptionalRecordCandidate(parameter, c) ||
                parameter.type != 0 && !parameter.constant && OrdinaryForwardingParameter(parameter) &&
                    get_type(parameter.type, c).kind is TypeKind.Shape or TypeKind.Any
            : EmptyDefault(parameter) || OptionalRecordParameter(parameter) ||
                parameter.type != 0 && !parameter.constant && OrdinaryForwardingParameter(parameter) &&
                    get_type(parameter.type, c).kind == TypeKind.Shape;
        if (classMethods && !PlainClasses.HasClassCallSites ||
            !Declarations.Values.Any(binding => binding.IsParameter && Candidate(binding.Source))) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        bool? exposesPrototype = null;
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var plans = new Dictionary<int, OptionPlan>();
        var alwaysOmitted = new HashSet<int>();
        var roots = MlirPlainClasses.FindRootCallSites(c, this, names,
            ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol), incoming,
            canOmit: EmptyDefault, supportsDefault: EmptyDefault, includeFixedFunctionFields: classMethods);
        var sites = classMethods ? PlainClasses.ClosedClassCallSites(c, this, names, incoming).Concat(roots) : roots;
        foreach (var (function, _, calls) in sites)
        {
            int position = 0;
            foreach (int id in MlirPlainClasses.CallbackNodes(c, function.children))
            {
                var parameter = N(id);
                int symbol = parameter.symbol;
                bool hasDefault = EmptyDefault(parameter);
                bool optional = OptionalRecordParameter(parameter) || classMethods &&
                    MlirPlainClasses.OptionalRecordCandidate(parameter, c);
                if (Candidate(parameter) && (!hasDefault || incoming[parameter.left] == 1) &&
                    (!Captured.Contains(symbol) || classMethods) &&
                    declarations[symbol].Count() == 1)
                    plans.TryAdd(symbol, new(calls.Select(call => call[position]).ToArray(), hasDefault, optional));
                if (optional &&
                    !Captured.Contains(symbol) && declarations[symbol].Count() == 1 &&
                    calls.All(call => MlirCapturePlan.IsMissingOwnedArrayArgument(call[position], c)) &&
                    names[symbol].All(read => incoming[read] == 1 && MlirPlainClasses.ReadOnlyUse(read, c, Parents)))
                    alwaysOmitted.Add(symbol);
                position++;
            }
        }

        // A named literal connects all the formals that receive it. An
        // unclassified use prevents folding properties of the component.
        foreach (int argument in plans.Values.SelectMany(plan => plan.Actuals).ToArray())
        {
            if (argument == 0 || N(argument) is not { kind: NodeKind.Name, symbol: not 0 } name ||
                plans.ContainsKey(name.symbol) || Captured.Contains(name.symbol) ||
                BindingAlreadyTyped(name.symbol) || declarations[name.symbol].Count() != 1) continue;
            var (declaration, binding) = declarations[name.symbol].Single();
            if (binding.IsParameter || binding.IsVar ||
                binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0,
                    right: 0, third: 0, fourth: 0, children: 0 } local ||
                incoming[local.left] != 1 || Parents.at(local.left) != declaration) continue;
            var fields = EmptyObject(local.left) ? [] : MlirPlainClasses.LiteralFields(local.left, c);
            if (fields == null) continue;
            int owner = scalar_owner(declaration, Parents, c);
            if (!names[name.symbol].All(read => binding.Scope == 0
                ? ModuleBindingPrecedes(declaration, read, incoming, c)
                : owner != 0 && scalar_owner(read, Parents, c) == owner &&
                    BindingPrecedes(declaration, read, incoming, c))) continue;
            var plan = new OptionPlan([], false, false, IsLocal: true) { HasEntry = true };
            plan.SuppliedFields.UnionWith(fields.Select(field => field.Name));
            plans.Add(name.symbol, plan);
        }

        var guards = ids.Select(FindGuard).Where(guard => guard.Read != 0)
            .ToLookup(guard => N(guard.Read).symbol);
        var forwards = new Dictionary<int, int>();
        foreach (var (symbol, plan) in plans)
            foreach (int argument in plan.Actuals)
            {
                if (plan.DefaultsToEmpty && argument == 0 || incoming[argument] == 1 &&
                    (EmptyObject(argument) || plan.DefaultsToEmpty &&
                        (IsExplicitUndefined(argument, c) ||
                         N(argument) is { kind: NodeKind.Name } omitted && alwaysOmitted.Contains(omitted.symbol))))
                    plan.HasEntry = true;
                else if (incoming[argument] == 1 && MlirPlainClasses.LiteralFields(argument, c) is {} fields)
                {
                    plan.HasEntry = true;
                    plan.SuppliedFields.UnionWith(fields.Select(field => field.Name));
                }
                else if (plan.OptionalWithoutDefault &&
                    (argument == 0 || incoming[argument] == 1 && IsExplicitUndefined(argument, c)))
                {
                    plan.HasEntry = true;
                    plan.HasMissingEntry = true;
                }
                else if (incoming[argument] == 1 && N(argument) is { kind: NodeKind.Name } source &&
                    plans.TryGetValue(source.symbol, out var input))
                {
                    plan.Links.Add(source.symbol);
                    input.Links.Add(symbol);
                    if (!forwards.TryAdd(argument, symbol) && forwards[argument] != symbol)
                    {
                        plan.Invalid = true;
                        plans[forwards[argument]].Invalid = true;
                    }
                }
                else plan.Invalid = true;
            }

        // Forwarded options share the set of possible fields. Erasure also requires
        // every entry to have no supplied fields.
        var visited = new HashSet<int>();
        foreach (int symbol in plans.Keys)
        {
            if (!visited.Add(symbol)) continue;
            var component = new List<int> { symbol };
            for (int i = 0; i < component.Count; i++)
                foreach (int linked in plans[component[i]].Links)
                    if (visited.Add(linked)) component.Add(linked);
            if (component.Any(member => plans[member].Invalid) ||
                !component.Any(member => plans[member].HasEntry)) continue;
            var supplied = component.SelectMany(member => plans[member].SuppliedFields).ToHashSet();
            bool mayBeMissingInput = component.Any(member => plans[member].HasMissingEntry);
            var branches = new Dictionary<int, bool>();
            var guardReads = new HashSet<int>();
            foreach (int member in component.Where(member => !plans[member].HasMissingEntry))
                foreach (var guard in guards[member])
                {
                    if (guard.AbsentKey != 0 && HasSuppliedField(guard.AbsentKey)) continue;
                    branches.Add(guard.Statement, guard.Taken);
                    guardReads.Add(guard.Read);
                }
            if (!component.All(AuditReads) || component.Any(member => plans[member].Reads.Count != 0) && MayExposePrototype())
                continue;
            foreach (var (statement, taken) in branches)
                optionBranches[statement] = taken;
            // Branch facts depend on the inputs and uses. Erasing their
            // storage also requires a typed plan for every capturing reader.
            if (supplied.Count == 0)
            {
                var parameters = component.Select(member => (member, plans[member])).ToArray();
                if (component.All(member => !Captured.Contains(member) || CapturedOnlyByLocalArrows(member)))
                    SelectEmptyOptions(parameters, guardReads);
                else
                    scheduledEmptyOptions.Add(new(parameters,
                        component.Where(Captured.Contains).Select(member => declarations[member].Single().Key).ToArray(),
                        guardReads.ToArray()));
            }
            else
            {
                optionGuardReads.UnionWith(guardReads);
                foreach (int member in component)
                {
                    AbsentOptionReads.UnionWith(plans[member].Reads.Where(read => !HasSuppliedField(N(read).name)));
                    AbsentOptionReads.UnionWith(plans[member].AbsentShortCircuits
                        .Where(entry => !HasSuppliedField(entry.Value)).Select(entry => entry.Key));
                }
            }

            bool HasSuppliedField(int name) => supplied.Contains(name) || supplied.Any(field => same(field, name, c));

            bool AuditReads(int symbol)
            {
                if (plans[symbol].IsLocal) return names[symbol].All(forwards.ContainsKey);
                // A missing value can share the empty-object representation
                // only when every use immediately normalizes it with a default.
                if (plans[symbol].HasMissingEntry)
                {
                    foreach (int reference in names[symbol])
                    {
                        if (forwards.TryGetValue(reference, out int target) &&
                            (plans[target].DefaultsToEmpty || plans[target].OptionalWithoutDefault))
                            continue;
                        bool absent = AuditAbsentPropertyUse(reference, symbol, plans[symbol]);
                        if (absent) continue;
                        return false;
                    }
                    return true;
                }
                foreach (int reference in names[symbol])
                {
                    if (forwards.ContainsKey(reference) || guardReads.Contains(reference) ||
                        InDeadBranch(reference, branches, c, incoming)) continue;
                    int read = Parents.at(reference);
                    bool absent = AuditAbsentPropertyUse(reference, symbol, plans[symbol]);
                    if (absent) continue;
                    if (read == 0 || incoming[reference] != 1 || incoming[read] != 1 ||
                        N(read) is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } member ||
                        member.left != reference || MlirPlainClasses.InheritedObjectProperty(member.name, c) ||
                        !MlirPlainClasses.ReadOnlyUse(read, c, Parents)) return false;
                    plans[symbol].Reads.Add(read);
                }
                return true;
            }

            bool AuditAbsentPropertyUse(int reference, int symbol, OptionPlan plan)
            {
                if (incoming[reference] != 1 || N(reference) is not { kind: NodeKind.Name } name || name.symbol != symbol)
                    return false;
                int parent = Parents.at(reference);
                var use = N(parent);
                if (use is { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } property &&
                    property.left == reference)
                {
                    if (!ReadAbsentProperty(property, parent)) return false;
                    if (!mayBeMissingInput) return true;
                    int conjunctionId = Parents.at(parent);
                    var guardedAnd = N(conjunctionId);
                    return guardedAnd is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0,
                            fourth: 0, children: 0 } && guardedAnd.right == parent &&
                        is_text(get_token(guardedAnd.token, c).text, "&&", c) && incoming[conjunctionId] == 1 &&
                        N(guardedAnd.left) is { kind: NodeKind.Name, symbol: not 0 } receiver &&
                        receiver.symbol == symbol && MarkShortCircuit(conjunctionId, property.name);
                }
                if (use is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } andNode ||
                    andNode.left != reference || !is_text(get_token(andNode.token, c).text, "&&", c) ||
                    incoming[parent] != 1 || N(andNode.right) is not
                        { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } guarded ||
                    N(guarded.left) is not { kind: NodeKind.Name, symbol: not 0 } guardedReceiver ||
                    guardedReceiver.symbol != symbol || !ReadAbsentProperty(guarded, andNode.right)) return false;
                return MarkShortCircuit(parent, guarded.name);

                bool MarkShortCircuit(int expression, int field) =>
                    plan.AbsentShortCircuits.TryAdd(expression, field) ||
                    plan.AbsentShortCircuits.GetValueOrDefault(expression) == field;

                bool ReadAbsentProperty(Node property, int read)
                {
                    if (MlirPlainClasses.InheritedObjectProperty(property.name, c) ||
                        !MlirPlainClasses.ReadOnlyUse(read, c, Parents)) return false;
                    if (!plan.Reads.Contains(read)) plan.Reads.Add(read);
                    return true;
                }
            }
        }

        // An absent option callback can be represented by no local at all
        // when every use is a condition that the existing omitted-value
        // analysis can fold. This avoids materializing a general undefined
        // value just to test whether an optional callback exists.
        foreach (var binding in Declarations.Values)
        {
            var local = binding.Source;
            int symbol = binding.Storage.symbol;
            if (binding.IsParameter || binding.IsVar || binding.Scope == 0 || !local.constant ||
                local is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } ||
                !AbsentOptionReads.Contains(local.left) || incoming[local.left] != 1 || Captured.Contains(symbol) ||
                !names[symbol].Any() || declarations[symbol].Count() != 1 ||
                !names[symbol].All(ConditionUse)) continue;
            OmittedOptionAliases.Add(symbol);

            bool ConditionUse(int read)
            {
                if (incoming[read] != 1) return false;
                int current = read;
                int parent;
                while ((parent = Parents.at(current)) != 0)
                {
                    var use = N(parent);
                    if (use.kind == NodeKind.Function) return false;
                    if ((use.kind is NodeKind.If or NodeKind.Conditional) && use.left == current)
                        return KnownFalsyOptionCondition(current, symbol) != null;
                    current = parent;
                }
                return false;
            }

            bool? KnownFalsyOptionCondition(int id, int option, int budget = 64)
            {
                if (budget == 0) return null;
                var value = N(id);
                if (AbsentOptionReads.Contains(id) || value is { kind: NodeKind.Name } name && name.symbol == option)
                    return false;
                if (value.kind == NodeKind.Unary && is_text(get_token(value.token, c).text, "!", c) &&
                    KnownFalsyOptionCondition(value.left, option, budget - 1) is bool negated)
                    return !negated;
                if (value.kind != NodeKind.Binary) return null;
                int operation = get_token(value.token, c).text;
                if (is_text(operation, "&&", c) || is_text(operation, "||", c))
                {
                    if (KnownFalsyOptionCondition(value.left, option, budget - 1) is not bool left) return null;
                    bool isOr = is_text(operation, "||", c);
                    return left == isOr ? left : KnownFalsyOptionCondition(value.right, option, budget - 1);
                }
                if ((is_text(operation, "===", c) || is_text(operation, "!==", c) ||
                    is_text(operation, "==", c) || is_text(operation, "!=", c)) &&
                    (IsOption(value.left, option) && IsUndefined(value.right) ||
                     IsOption(value.right, option) && IsUndefined(value.left)))
                    return is_text(operation, "===", c) || is_text(operation, "==", c);
                return null;

                bool IsOption(int expression, int candidate) =>
                    AbsentOptionReads.Contains(expression) ||
                    N(expression) is { kind: NodeKind.Name } reference && reference.symbol == candidate;
                bool IsUndefined(int expression) => N(expression).kind == NodeKind.Undefined;
            }
        }

        // Keep prototype-dependent reads on the ordinary path if the source
        // can get or modify a prototype explicitly.
        bool MayExposePrototype() => exposesPrototype ??= MayExposeObjectPrototype(c);

        (int Statement, int Read, bool Taken, int AbsentKey) FindGuard(int id)
        {
            if (incoming[id] != 1 || N(id) is not { kind: NodeKind.If, left: not 0 } statement ||
                incoming[statement.left] != 1) return default;
            var condition = N(statement.left);
            if (condition is { kind: NodeKind.HasProperty, left: not 0, right: not 0, third: 0,
                    fourth: 0, children: 0, constant: false } &&
                incoming[condition.left] == 1 && incoming[condition.right] == 1 &&
                N(condition.right) is { kind: NodeKind.Name, symbol: not 0 } &&
                plans.ContainsKey(N(condition.right).symbol) &&
                N(condition.left) is { kind: NodeKind.String } key &&
                !MlirPlainClasses.InheritedObjectProperty(get_token(key.token, c).text, c))
                return MayExposePrototype() ? default : (id, condition.right, false, get_token(key.token, c).text);
            if (condition is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 })
                return default;
            int operation = get_token(condition.token, c).text;
            bool negated = is_text(operation, "!==", c);
            if (!negated && !is_text(operation, "===", c)) return default;
            int type = condition.left, literal = condition.right;
            if (N(literal).kind == NodeKind.TypeOf) (type, literal) = (literal, type);
            if (incoming[type] != 1 || incoming[literal] != 1 ||
                N(type) is not { kind: NodeKind.TypeOf, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } test ||
                incoming[test.left] != 1 || N(test.left) is not { kind: NodeKind.Name, symbol: not 0 } ||
                !plans.ContainsKey(N(test.left).symbol) ||
                N(literal).kind != NodeKind.String) return default;
            return (id, test.left, is_text(get_token(N(literal).token, c).text, "object", c) != negated, 0);
        }
    }

    internal static bool MayExposeObjectPrototype(Compiler c, IReadOnlySet<int> comparedMethods = null)
    {
        Vector<int> parents = default;
        int[] incoming = null;
        bool hasParents = false;
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            if (comparedMethods?.Contains(id) == true) continue;
            var access = get_node(id, c);
            int name = access.kind switch
            {
                NodeKind.Property => access.name,
                NodeKind.String => get_token(access.token, c).text,
                _ => 0
            };
            if (name == 0 || !(is_text(name, "prototype", c) || is_text(name, "__proto__", c) ||
                is_text(name, "getPrototypeOf", c) || is_text(name, "setPrototypeOf", c))) continue;
            if (access.kind == NodeKind.String)
            {
                // A prototype-related word used only as a string comparison has no
                // prototype effect. Keep computed keys and API arguments conservative.
                if (!hasParents) { parents = il_node_parents(c); hasParents = true; }
                incoming ??= MlirPlainClasses.RecordIncomingEdges(c);
                int parent = parents.at(id);
                var expression = parent == 0 ? default : get_node(parent, c);
                if (incoming[id] == 1 && expression.kind == NodeKind.Binary &&
                    (expression.left == id || expression.right == id) &&
                    (is_text(get_token(expression.token, c).text, "===", c) ||
                     is_text(get_token(expression.token, c).text, "!==", c))) continue;
            }
            return true;
        }
        return false;
    }

    void SelectEmptyOptions(IEnumerable<(int Symbol, OptionPlan Plan)> bindings, IEnumerable<int> guards)
    {
        optionGuardReads.UnionWith(guards);
        foreach (var (symbol, plan) in bindings)
        {
            if (plan.IsLocal)
            {
                EmptyOptionLocals.Add(symbol);
                continue;
            }
            AbsentOptionReads.UnionWith(plan.Reads);
            AbsentOptionReads.UnionWith(plan.AbsentShortCircuits.Keys);
            EmptyOptionParameters.Add(symbol);
            EmptyOptionArguments.UnionWith(plan.Actuals);
        }
    }

    void FinishScheduledEmptyOptions(Compiler c, ScheduledRoutes routes,
        IReadOnlyDictionary<int, RecursiveImmediateCall> immediate,
        IReadOnlyDictionary<int, (int Binding, MlirPlainClasses.RootCallSites Sites)> helpers)
    {
        if (scheduledEmptyOptions.Count == 0) return;
        var names = routes.References.ToLookup(id => get_node(id, c).symbol);
        foreach (var (bindings, captures, guards) in scheduledEmptyOptions)
        {
            if (bindings.Any(binding => BindingAlreadyTyped(binding.Symbol) ||
                    IsOmittedOptionBinding(binding.Symbol) || ClosedScalarParameters.ContainsKey(binding.Symbol)) ||
                !captures.All(ScheduledCapture)) continue;
            SelectEmptyOptions(bindings, guards);
            FoldedShapeGuardReads.UnionWith(guards);
            foreach (int declaration in captures) Captured.Remove(Declarations[declaration].Storage.symbol);
        }

        bool ScheduledCapture(int declaration)
        {
            var binding = Declarations[declaration];
            int symbol = binding.Storage.symbol;
            int host = scalar_owner(declaration, Parents, c);
            return host != 0 && Captured.Contains(symbol) &&
                FindScheduledCaptureReaders(c, routes, immediate, helpers, names[symbol],
                    host, declaration, isParameter: true) is { Count: > 0 };
        }
    }

    int LocalFunctionInitializer(Node binding, Compiler c)
    {
        var initializer = get_node(binding.left, c);
        return binding.constant && initializer is { kind: NodeKind.Binary, right: not 0 } &&
            AbsentOptionReads.Contains(initializer.left) &&
            is_text(get_token(initializer.token, c).text, "||", c) ? initializer.right : binding.left;
    }
}
