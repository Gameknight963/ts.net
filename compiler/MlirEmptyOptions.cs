using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> EmptyOptionParameters = [];
    internal readonly HashSet<int> AbsentOptionReads = [];
    internal readonly HashSet<int> EmptyOptionArguments = [];

    sealed record OptionPlan(int[] Actuals, bool DefaultsToEmpty)
    {
        internal readonly HashSet<int> Links = [];
        internal readonly HashSet<int> SuppliedFields = [];
        internal readonly List<int> Reads = [];
        internal bool Invalid;
        internal bool HasEntry;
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
                parameter.type != 0 && !parameter.constant && OrdinaryForwardingParameter(parameter) &&
                    get_type(parameter.type, c).kind is TypeKind.Shape or TypeKind.Any
            : EmptyDefault(parameter);
        if (classMethods && PlainClasses.ClassMethodCalls.Count == 0 ||
            !Declarations.Values.Any(binding => binding.IsParameter && Candidate(binding.Source))) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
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
                if (Candidate(parameter) && (!hasDefault || incoming[parameter.left] == 1) &&
                    (!Captured.Contains(symbol) || classMethods && CapturedOnlyByLocalArrows(symbol)) &&
                    declarations[symbol].Count() == 1)
                    plans.TryAdd(symbol, new(calls.Select(call => call[position]).ToArray(), hasDefault));
                if (classMethods && MlirPlainClasses.OptionalRecordCandidate(parameter, c) &&
                    !Captured.Contains(symbol) && declarations[symbol].Count() == 1 &&
                    calls.All(call => MlirCapturePlan.IsMissingOwnedArrayArgument(call[position], c)) &&
                    names[symbol].All(read => incoming[read] == 1 && MlirPlainClasses.ReadOnlyUse(read, c, Parents)))
                    alwaysOmitted.Add(symbol);
                position++;
            }
        }

        var forwards = new HashSet<int>();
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
                else if (incoming[argument] == 1 && N(argument) is { kind: NodeKind.Name } source &&
                    plans.TryGetValue(source.symbol, out var input))
                {
                    plan.Links.Add(source.symbol);
                    input.Links.Add(symbol);
                    forwards.Add(argument);
                }
                else plan.Invalid = true;
            }

        foreach (var (symbol, plan) in plans)
            foreach (int reference in names[symbol])
            {
                if (forwards.Contains(reference)) continue;
                int read = Parents.at(reference);
                if (read == 0 || incoming[reference] != 1 || incoming[read] != 1 ||
                    N(read) is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } member ||
                    member.left != reference || MlirPlainClasses.InheritedObjectProperty(member.name, c) ||
                    !MlirPlainClasses.ReadOnlyUse(read, c, Parents))
                    plan.Invalid = true;
                else plan.Reads.Add(read);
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
            if (supplied.Count != 0 && component.Any(Captured.Contains)) continue;
            foreach (int member in component)
            {
                var plan = plans[member];
                AbsentOptionReads.UnionWith(plan.Reads.Where(read => !supplied.Contains(N(read).name)));
                if (supplied.Count != 0) continue;
                EmptyOptionParameters.Add(member);
                EmptyOptionArguments.UnionWith(plan.Actuals);
            }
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
