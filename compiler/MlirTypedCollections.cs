using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string NumericMapStorage = "!tsnet.numeric_map";
    internal const string NumericSetStorage = "!tsnet.numeric_set";
    internal enum CollectionMethod { Insert, Get, Has, Delete, Clear }
    internal readonly Dictionary<int, string> NumericCollectionBindings = [];
    internal readonly Dictionary<int, string> NumericCollectionConstructions = [];
    internal readonly HashSet<int> OrderedMapConstructions = [];
    internal readonly HashSet<int> NumericCollectionSizes = [];
    internal readonly Dictionary<int, CollectionMethod> NumericCollectionCalls = [];
    internal readonly Dictionary<int, CollectionAccumulator> NumericCollectionVisits = [];
    internal readonly HashSet<int> NumericCollectionVisitorFunctions = [];

    void PlanTypedCollections(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        string EmptyCollection(Node node)
        {
            if (node is not { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                N(node.left) is not { kind: NodeKind.BuiltinNamespace } target) return null;
            int name = get_token(target.token, c).text;
            if (is_text(name, "Map", c)) return NumericMapStorage;
            return is_text(name, "Set", c) ? NumericSetStorage : null;
        }
        var candidates = Declarations.Select(entry => (entry.Key, entry.Value, Type: EmptyCollection(N(entry.Value.Source.left))))
            .Where(entry => entry.Type != null).ToArray();
        if (candidates.Length == 0) return;
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(binding => binding.Value.Storage.symbol);
        var moduleDeclarations = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        ILookup<int, int> functionValues = null;
        var visitorFunctions = new Dictionary<int, int>();

        foreach (var (declaration, binding, type) in candidates)
        {
            bool isMap = type == NumericMapStorage;
            var bindings = new HashSet<int>();
            var sizes = new HashSet<int>();
            var calls = new Dictionary<int, CollectionMethod>();
            var visits = new Dictionary<int, CollectionAccumulator>();
            var pending = new Queue<int>();
            if (!AddBinding(declaration)) continue;
            bool valid = true;
            while (valid && pending.TryDequeue(out int symbol))
                valid = names[symbol].All(Use);
            if (!valid) continue;
            foreach (int symbol in bindings) NumericCollectionBindings.Add(symbol, type);
            NumericCollectionConstructions.Add(binding.Source.left, type);
            if (isMap && visits.Count != 0) OrderedMapConstructions.Add(binding.Source.left);
            NumericCollectionSizes.UnionWith(sizes);
            foreach (var (site, method) in calls) NumericCollectionCalls.Add(site, method);
            foreach (var (site, proof) in visits)
            {
                NumericCollectionVisits.Add(site, proof);
                var callback = N(N(site).children);
                NumericCollectionVisitorFunctions.Add(callback.symbol);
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
                    CollectionMethod? method = is_text(use.name, isMap ? "set" : "add", c) ? CollectionMethod.Insert :
                        isMap && is_text(use.name, "get", c) ? CollectionMethod.Get :
                        is_text(use.name, "has", c) ? CollectionMethod.Has :
                        is_text(use.name, "delete", c) ? CollectionMethod.Delete :
                        is_text(use.name, "clear", c) ? CollectionMethod.Clear : null;
                    if (method == null) return false;
                    int arity = method == CollectionMethod.Insert && isMap ? 2 : method == CollectionMethod.Clear ? 0 : 1;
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
                    if (method == CollectionMethod.Clear)
                    {
                        var statement = N(Parents.at(callId));
                        if (statement.kind != NodeKind.Expression || statement.left != callId) return false;
                    }
                    calls[callId] = method.Value;
                    if (method != CollectionMethod.Insert) return true;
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
