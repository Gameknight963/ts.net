using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    sealed record NestedRowReturn(int Function, Dictionary<int, MlirLexicalBinding> Bindings,
        int[] NullableCalls, List<int> BareReturns, List<int> MissingValues, List<int> Comparisons)
    {
        internal bool MayBeMissing => NullableCalls.Length != 0;
    }

    internal readonly HashSet<int> NullableRowResultCalls = [];
    internal readonly HashSet<int> BareRowReturns = [];

    internal static bool IsTruthRead(int id, Compiler c, Vector<int> parents, int[] incoming = null)
    {
        for (int parent = parents.at(id); parent != 0; id = parent, parent = parents.at(id))
        {
            if (incoming != null && incoming[parent] != 1) return false;
            var consumer = get_node(parent, c);
            if (consumer.kind == NodeKind.For) return consumer.right == id;
            if (consumer.left == id && (consumer.kind is NodeKind.If or NodeKind.While or NodeKind.Do or NodeKind.Conditional ||
                consumer.kind == NodeKind.Unary && is_text(get_token(consumer.token, c).text, "!", c))) return true;
            if (consumer is not { kind: NodeKind.Binary, third: 0, fourth: 0, children: 0 } ||
                consumer.left != id && consumer.right != id) return false;
            int op = get_token(consumer.token, c).text;
            if (!is_text(op, "&&", c) && !is_text(op, "||", c)) return false;
        }
        return false;
    }

    NestedRowReturn PlanNestedRowReturn(int declaration, List<int> exits, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        int[] incoming, Func<int, bool> addProjection)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        int owner = Owner(declaration);
        var factory = N(owner);
        if (factory.symbol == 0 || !captures.RootFunctions.ContainsKey(factory.symbol) ||
            RecordResults.ContainsKey(factory.symbol) || captures.OwnedArrayReturns.ContainsKey(factory.symbol) ||
            !AlwaysReturnsOrThrows(factory.left, c)) return null;
        var ids = Enumerable.Range(1, c.node_store.count());
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var sites = FindRootCallSites(c, captures, names, functionValues, incoming)
            .FirstOrDefault(candidate => candidate.Function.symbol == factory.symbol);
        if (sites.Calls == null) return null;

        var bare = new List<int>();
        var missing = new List<int>();
        foreach (int id in ids)
        {
            if (N(id).kind != NodeKind.Return || Owner(id) != owner) continue;
            if (incoming[id] != 1) return null;
            for (int parent = Parent(id); parent != owner; parent = Parent(parent))
                if (N(parent).kind == NodeKind.Try) return null;
            int expression = N(id).left;
            if (expression == 0) bare.Add(id);
            else if (incoming[expression] != 1) return null;
            else if (MlirCapturePlan.IsExplicitUndefined(expression, c)) missing.Add(expression);
            else if (!exits.Contains(id)) return null;
        }

        bool mayBeMissing = bare.Count != 0 || missing.Count != 0;
        var module = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var bindings = new Dictionary<int, MlirLexicalBinding>();
        var comparisons = new List<int>();
        var work = new Queue<int>(sites.Calls);
        while (work.TryDequeue(out int reference))
        {
            int use = Parent(reference);
            if (use == 0 || incoming[reference] != 1 || incoming[use] != 1) return null;
            if (N(reference).kind == NodeKind.Name)
            {
                var (bindingId, binding) = declarations[N(reference).symbol].Single();
                if (binding.Scope != 0 && !captures.BindingPrecedes(bindingId, reference, incoming, c)) return null;
            }
            var consumer = N(use);
            if (IsTruthRead(reference, c, captures.Parents, incoming)) continue;
            if (consumer.left == reference)
            {
                if (consumer.kind == NodeKind.Expression) continue;
                if (consumer.kind == NodeKind.Variable && captures.Declarations.TryGetValue(use, out var binding))
                {
                    if (binding.IsParameter || binding.IsVar || !consumer.constant || consumer.right != 0 ||
                        consumer.third != 0 || consumer.fourth != 0 || declarations[consumer.symbol].Count() != 1 ||
                        binding.Scope == 0 && !module.Contains(use) || captures.Captured.Contains(consumer.symbol) ||
                        Instances.ContainsKey(consumer.symbol) || LocalInstances.ContainsKey(consumer.symbol) ||
                        !bindings.TryAdd(consumer.symbol, binding)) return null;
                    foreach (int name in names[consumer.symbol]) work.Enqueue(name);
                    continue;
                }
            }
            if (consumer is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0 } &&
                (consumer.left == reference || consumer.right == reference))
            {
                int op = get_token(consumer.token, c).text;
                int other = consumer.left == reference ? consumer.right : consumer.left;
                if (incoming[other] != 1 || !MlirCapturePlan.IsExplicitUndefined(other, c) ||
                    !is_text(op, "===", c) && !is_text(op, "!==", c)) return null;
                missing.Add(other);
                comparisons.Add(use);
                continue;
            }
            if (!addProjection(reference)) return null;
        }
        return new(factory.symbol, bindings, mayBeMissing ? sites.Calls : [], bare, missing, comparisons);
    }

    void PublishNestedRowReturn(NestedRowReturn result, Field[] fields)
    {
        RecordResults.Add(result.Function, fields);
        foreach (var (symbol, binding) in result.Bindings)
        {
            if (binding.Scope == 0) Instances.Add(symbol, fields);
            else LocalInstances.Add(symbol, fields);
            if (result.MayBeMissing) NullableRecordBindings.Add(symbol);
        }
        NullableRowResultCalls.UnionWith(result.NullableCalls);
        BareRowReturns.UnionWith(result.BareReturns);
        foreach (int value in result.MissingValues) MissingRecords.Add(value, fields);
        RecordComparisons.UnionWith(result.Comparisons);
    }
}
