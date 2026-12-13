using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> EmptyOptionParameters = [];
    internal readonly HashSet<int> AbsentOptionReads = [];
    internal readonly HashSet<int> EmptyOptionArguments = [];
    readonly Dictionary<int, bool> emptyOptionBranches = [];
    readonly HashSet<int> emptyOptionGuardReads = [];

    sealed record OptionPlan(int[] Actuals, bool DefaultsToEmpty, bool OptionalWithoutDefault)
    {
        internal readonly HashSet<int> Links = [];
        internal readonly HashSet<int> SuppliedFields = [];
        internal readonly List<int> Reads = [];
        internal bool Invalid;
        internal bool HasEntry;
        internal bool HasMissingEntry;
    }

    static bool EmptyOptionObject(Node node) => node is
        { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, children: 0, constant: false };

    internal static bool EmptyOptionDefault(Node parameter, Compiler c) =>
        MlirPlainClasses.OrdinaryDefaultParameter(parameter) && EmptyOptionObject(get_node(parameter.left, c));

    void PlanOptionProperties(Compiler c, bool classMethods = false)
    {
        Node N(int id) => get_node(id, c);
        bool EmptyObject(int id) => id != 0 && EmptyOptionObject(N(id));
        bool EmptyDefault(Node p) => EmptyOptionDefault(p, c);
        bool Candidate(Node parameter) => classMethods
            ? MlirPlainClasses.DefaultMethodOptions(parameter, c) ||
                MlirPlainClasses.OptionalRecordCandidate(parameter, c) ||
                parameter.type != 0 && !parameter.constant && OrdinaryForwardingParameter(parameter) &&
                    get_type(parameter.type, c).kind is TypeKind.Shape or TypeKind.Any
            : EmptyDefault(parameter);
        if (classMethods && PlainClasses.ClassMethodCalls.Count == 0 ||
            !Declarations.Values.Any(binding => binding.IsParameter && Candidate(binding.Source))) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        bool? exposesPrototype = null;
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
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
                bool optional = classMethods && MlirPlainClasses.OptionalRecordCandidate(parameter, c);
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
            if (supplied.Count != 0 && component.Any(member => Captured.Contains(member) || plans[member].OptionalWithoutDefault))
                continue;
            var branches = new Dictionary<int, bool>();
            var guardReads = new HashSet<int>();
            if (supplied.Count == 0)
                foreach (int member in component.Where(member => !plans[member].HasMissingEntry))
                    foreach (var guard in guards[member])
                    {
                        branches.Add(guard.Statement, guard.Taken);
                        guardReads.Add(guard.Read);
                    }
            if (!component.All(AuditReads)) continue;
            foreach (var (statement, taken) in branches)
                emptyOptionBranches[statement] = taken;
            // Branch facts depend on the inputs and uses. Erasing their
            // storage also requires a typed plan for every capturing reader.
            if (component.Any(member => Captured.Contains(member) && !CapturedOnlyByLocalArrows(member))) continue;
            emptyOptionGuardReads.UnionWith(guardReads);
            foreach (int member in component)
            {
                var plan = plans[member];
                AbsentOptionReads.UnionWith(plan.Reads.Where(read => !supplied.Contains(N(read).name)));
                if (supplied.Count != 0) continue;
                EmptyOptionParameters.Add(member);
                EmptyOptionArguments.UnionWith(plan.Actuals);
            }

            bool AuditReads(int symbol)
            {
                // A missing value can share the empty-object representation
                // only when every use immediately normalizes it with a default.
                if (plans[symbol].HasMissingEntry)
                    return names[symbol].All(reference => forwards.TryGetValue(reference, out int target) &&
                        plans[target].DefaultsToEmpty);
                foreach (int reference in names[symbol])
                {
                    if (forwards.ContainsKey(reference) || guardReads.Contains(reference) ||
                        InDeadBranch(reference, branches, c, incoming)) continue;
                    int read = Parents.at(reference);
                    if (read == 0 || incoming[reference] != 1 || incoming[read] != 1 ||
                        N(read) is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } member ||
                        member.left != reference || MlirPlainClasses.InheritedObjectProperty(member.name, c) ||
                        !MlirPlainClasses.ReadOnlyUse(read, c, Parents)) return false;
                    plans[symbol].Reads.Add(read);
                }
                return true;
            }
        }

        (int Statement, int Read, bool Taken) FindGuard(int id)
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
            {
                // A typed record has no user-mutable prototype. Leave membership to
                // compatibility when the program can name a prototype explicitly.
                exposesPrototype ??= ids.Any(node =>
                {
                    var access = N(node);
                    int name = access.kind switch
                    {
                        NodeKind.Property => access.name,
                        NodeKind.String => get_token(access.token, c).text,
                        _ => 0
                    };
                    return name != 0 && (is_text(name, "prototype", c) || is_text(name, "__proto__", c));
                });
                return exposesPrototype.Value ? default : (id, condition.right, false);
            }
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
            return (id, test.left, is_text(get_token(N(literal).token, c).text, "object", c) != negated);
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
