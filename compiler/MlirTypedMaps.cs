using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string NumericMapStorage = "!tsnet.numeric_map";
    internal enum MapMethod { Set, Get, Has, Delete, Clear }
    internal readonly HashSet<int> NumericMapBindings = [];
    internal readonly HashSet<int> NumericMapConstructions = [];
    internal readonly HashSet<int> OrderedMapConstructions = [];
    internal readonly HashSet<int> NumericMapSizes = [];
    internal readonly Dictionary<int, MapMethod> NumericMapCalls = [];
    internal readonly Dictionary<int, CollectionAccumulator> NumericMapVisits = [];
    internal readonly HashSet<int> NumericMapVisitorFunctions = [];

    void PlanTypedMaps(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool EmptyMap(Node node) => node is { kind: NodeKind.Construct, left: not 0, right: 0, third: 0,
            fourth: 0, children: 0 } && N(node.left) is { kind: NodeKind.BuiltinNamespace } target &&
            is_text(get_token(target.token, c).text, "Map", c);
        var candidates = Declarations.Where(entry => EmptyMap(N(entry.Value.Source.left))).ToArray();
        if (candidates.Length == 0) return;
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(binding => binding.Value.Storage.symbol);
        var moduleDeclarations = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        ILookup<int, int> functionValues = null;
        var visitorFunctions = new Dictionary<int, int>();

        foreach (var (declaration, binding) in candidates)
        {
            var bindings = new HashSet<int>();
            var sizes = new HashSet<int>();
            var calls = new Dictionary<int, MapMethod>();
            var visits = new Dictionary<int, CollectionAccumulator>();
            var pending = new Queue<int>();
            if (!AddBinding(declaration)) continue;
            bool valid = true;
            while (valid && pending.TryDequeue(out int symbol))
                valid = names[symbol].All(Use);
            if (!valid) continue;
            NumericMapBindings.UnionWith(bindings);
            NumericMapConstructions.Add(binding.Source.left);
            if (visits.Count != 0) OrderedMapConstructions.Add(binding.Source.left);
            NumericMapSizes.UnionWith(sizes);
            foreach (var (site, method) in calls) NumericMapCalls.Add(site, method);
            foreach (var (site, proof) in visits)
            {
                NumericMapVisits.Add(site, proof);
                var callback = N(N(site).children);
                NumericMapVisitorFunctions.Add(callback.symbol);
                visitorFunctions.Add(callback.left, proof.Target);
            }

            bool AddBinding(int id)
            {
                var node = N(id);
                if (node is not { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0,
                    fourth: 0, children: 0 } || !Declarations.TryGetValue(id, out var candidate) ||
                    candidate.IsVar || candidate.IsParameter || declarations[node.symbol].Count() != 1 ||
                    (candidate.Scope == 0 ? !moduleDeclarations.Contains(id) : Captured.Contains(node.symbol)))
                    return false;
                if (bindings.Add(node.symbol)) pending.Enqueue(node.symbol);
                return true;
            }

            bool Use(int value)
            {
                // A chain can only progress along source parents.
                for (int id = value; id != 0;)
                {
                    int parent = Parents.at(id);
                    var use = N(parent);
                    if (use.kind == NodeKind.Variable && use.left == id) return AddBinding(parent);
                    if (use.kind == NodeKind.Expression && use.left == id) return N(id).kind == NodeKind.Call;
                    if (use is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                        use.left != id) return false;
                    if (is_text(use.name, "size", c))
                    {
                        if (!MlirPlainClasses.ReadOnlyUse(parent, c, Parents)) return false;
                        sizes.Add(parent);
                        return true;
                    }
                    int callId = Parents.at(parent);
                    var call = N(callId);
                    if (call is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } ||
                        call.left != parent) return false;
                    if (is_text(use.name, "forEach", c))
                    {
                        var statement = N(Parents.at(callId));
                        if (statement.kind != NodeKind.Expression || statement.left != callId ||
                            !il_collection_accumulator_site(callId, c, out int callback) ||
                            AnalyzeCollectionAccumulator(N(N(callback).left), c) is not { } visitor ||
                            declarations[visitor.Target].Count() != 1)
                            return false;
                        functionValues ??= Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
                            .ToLookup(id => N(id).symbol);
                        if (functionValues[N(callback).symbol].Count() != 1 || names.Contains(N(callback).symbol))
                            return false;
                        var target = declarations[visitor.Target].Single();
                        if (target.Value.IsVar || target.Value.IsParameter ||
                            target.Value.Source.kind != NodeKind.Variable || target.Value.Source.left == 0 ||
                            get_type(target.Value.Storage.type, c).kind != TypeKind.Number ||
                            EnclosingFunction(callId) == 0 || EnclosingFunction(callId) != EnclosingFunction(target.Key))
                            return false;
                        visits.Add(callId, visitor);
                        return true;
                    }
                    MapMethod? method = is_text(use.name, "set", c) ? MapMethod.Set :
                        is_text(use.name, "get", c) ? MapMethod.Get :
                        is_text(use.name, "has", c) ? MapMethod.Has :
                        is_text(use.name, "delete", c) ? MapMethod.Delete :
                        is_text(use.name, "clear", c) ? MapMethod.Clear : null;
                    if (method == null) return false;
                    int arity = method == MapMethod.Set ? 2 : method == MapMethod.Clear ? 0 : 1;
                    int argument = call.children;
                    for (int i = 0; i < arity; i++)
                    {
                        var node = N(argument);
                        if (argument == 0 || node.kind == NodeKind.Spread ||
                            node.kind != NodeKind.Undefined && get_type(node.type, c).kind != TypeKind.Number)
                            return false;
                        argument = node.next;
                    }
                    if (argument != 0) return false;
                    if (method == MapMethod.Clear)
                    {
                        var statement = N(Parents.at(callId));
                        if (statement.kind != NodeKind.Expression || statement.left != callId) return false;
                    }
                    calls[callId] = method.Value;
                    if (method != MapMethod.Set) return true;
                    id = callId;
                }
                return false;
            }
        }

        foreach (int target in visitorFunctions.Values.Distinct())
        {
            int declaration = declarations[target].Single().Key;
            int owner = EnclosingFunction(declaration);
            if (names[target].All(use => VisitorUse(use, target, declaration, owner)))
                Captured.Remove(target);
        }

        int EnclosingFunction(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }

        bool VisitorUse(int id, int target, int declaration, int owner)
        {
            for (int parent = Parents.at(id); parent != 0; parent = Parents.at(parent))
            {
                if (parent == declaration) return false;
                if (N(parent).kind == NodeKind.Function)
                    return parent == owner || visitorFunctions.GetValueOrDefault(parent) == target;
            }
            return false;
        }
    }
}
