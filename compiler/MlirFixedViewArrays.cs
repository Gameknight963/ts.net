using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal sealed record FixedViewArray(int Count, string Element)
    {
        internal string Storage => $"memref<{Count}x{Element}>";
    }

    sealed record FixedViewCandidate(int Symbol, int Literal, List<int> Elements,
        List<int> Lengths, List<int> Reads, HashSet<int> Aliases);

    readonly List<FixedViewCandidate> fixedViewCandidates = [];
    readonly HashSet<int> fixedViewElements = [];
    internal readonly Dictionary<int, FixedViewArray> FixedViewArrayBindings = [];
    internal readonly Dictionary<int, FixedViewArray> FixedViewArrayLiterals = [];
    internal readonly Dictionary<int, FixedViewArray> FixedViewArrayLengths = [];
    internal readonly Dictionary<int, FixedViewArray> FixedViewArrayReads = [];

    // Admit only the individual element expression, not uses of the whole array.
    internal bool IsFixedViewElement(int id) => fixedViewElements.Contains(id);

    void FindFixedViewArrays(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        var candidates = Declarations.Where(entry => LocalConstant(entry.Value) &&
            N(entry.Value.Source.left) is { kind: NodeKind.Array, children: not 0 }).ToArray();
        if (candidates.Length == 0) return;
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var countedLoops = new Dictionary<(int Loop, int Symbol), bool>();

        foreach (var (id, binding) in candidates)
        {
            int symbol = binding.Storage.symbol, literal = binding.Source.left;
            if (incoming[literal] != 1 || declarations[symbol].Count() != 1) continue;
            var elements = new List<int>();
            for (int item = N(literal).children; item != 0; item = N(item).next)
            {
                if (incoming[item] != 1 || N(item).kind is not (NodeKind.Name or NodeKind.Call))
                {
                    elements.Clear();
                    break;
                }
                elements.Add(item);
            }
            if (elements.Count == 0) continue;
            var candidate = new FixedViewCandidate(symbol, literal, elements, [], [], []);
            if (!names[symbol].All(CollectUse) || candidate.Reads.Count == 0) continue;
            fixedViewCandidates.Add(candidate);
            fixedViewElements.UnionWith(elements);

            bool CollectUse(int reference)
            {
                int access = Parent(reference);
                var node = N(access);
                if (incoming[reference] != 1 || incoming[access] != 1 || node.left != reference ||
                    node.third != 0 || node.fourth != 0 || node.children != 0 ||
                    !BindingPrecedes(id, reference, incoming, c)) return false;
                if (node.kind == NodeKind.Property && node.right == 0 && is_text(node.name, "length", c) &&
                    MlirPlainClasses.ReadOnlyUse(access, c, Parents))
                {
                    candidate.Lengths.Add(access);
                    return true;
                }
                if (node.kind != NodeKind.Index || node.right == 0 || !BoundedIndex(access, node.right)) return false;
                int consumer = Parent(access);
                if (!OwnedArrayUse(access, c) && !CollectAlias(access, consumer)) return false;
                candidate.Reads.Add(access);
                return true;
            }

            bool CollectAlias(int access, int declaration)
            {
                if (!Declarations.TryGetValue(declaration, out var alias) || !LocalConstant(alias) ||
                    alias.Source.left != access || declarations[alias.Storage.symbol].Count() != 1 ||
                    !names[alias.Storage.symbol].All(reference => incoming[reference] == 1 &&
                        BindingPrecedes(declaration, reference, incoming, c) && OwnedArrayUse(reference, c))) return false;
                candidate.Aliases.Add(alias.Storage.symbol);
                return true;
            }

            bool BoundedIndex(int access, int key)
            {
                if (N(key).kind == NodeKind.Number)
                {
                    double index = LiteralNumber(key);
                    return index >= 0 && index < elements.Count && index == Math.Truncate(index);
                }
                if (N(key) is not { kind: NodeKind.Name, symbol: not 0 } indexName ||
                    !Bindings.TryGetValue(indexName.symbol, out var counter) || counter.Scope <= 0 || counter.IsVar ||
                    counter.IsParameter || Captured.Contains(indexName.symbol)) return false;
                int loop = counter.Scope;
                var header = N(loop);
                if (header.kind != NodeKind.For || N(header.right) is not { kind: NodeKind.Binary, right: not 0 } test)
                    return false;
                int child = access;
                while (Parent(child) != loop)
                {
                    child = Parent(child);
                    if (child == 0 || incoming[child] != 1 || N(child).kind == NodeKind.Function) return false;
                }
                if (child != header.fourth) return false;
                var bound = N(test.right);
                if (bound.kind == NodeKind.Number)
                {
                    if (!(LiteralNumber(test.right) <= elements.Count)) return false;
                }
                else if (bound is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                    !is_text(bound.name, "length", c) || N(bound.left) is not { kind: NodeKind.Name } receiver ||
                    receiver.symbol != symbol) return false;
                var induction = (loop, indexName.symbol);
                if (!countedLoops.TryGetValue(induction, out bool counted))
                {
                    counted = CountedLoopCounter(loop, c, Parents,
                        local => local == indexName.symbol && counter.Storage.type != 0 &&
                            get_type(counter.Storage.type, c).kind == TypeKind.Number, _ => false, allowLength: true) != 0 &&
                        names[indexName.symbol].All(reference => Parent(reference) == header.third ||
                        MlirPlainClasses.ReadOnlyUse(reference, c, Parents));
                    countedLoops.Add(induction, counted);
                }
                return counted;
            }
        }

        bool LocalConstant(MlirLexicalBinding binding) =>
            binding is { Scope: > 0, IsVar: false, IsParameter: false, Source:
                { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } } &&
            !Captured.Contains(binding.Storage.symbol);

        double LiteralNumber(int id) => number(get_token(N(id).token, c).text, c);
    }

    void FinalizeFixedViewArrays(Compiler c)
    {
        foreach (var candidate in fixedViewCandidates)
        {
            string element = OwnedArrayValueStorage(candidate.Elements[0], c);
            if (!ArrayViewStorage(element) ||
                candidate.Elements.Any(id => OwnedArrayValueStorage(id, c) != element) ||
                candidate.Aliases.Any(symbol => TypedArrayBindings.ContainsKey(symbol)) ||
                TypedArrayBindings.ContainsKey(candidate.Symbol)) continue;
            var array = new FixedViewArray(candidate.Elements.Count, element);
            FixedViewArrayBindings.Add(candidate.Symbol, array);
            FixedViewArrayLiterals.Add(candidate.Literal, array);
            foreach (int length in candidate.Lengths) FixedViewArrayLengths.Add(length, array);
            foreach (int read in candidate.Reads) FixedViewArrayReads.Add(read, array);
            foreach (int alias in candidate.Aliases) TypedArrayBindings.Add(alias, element);
        }
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        // The planner proves each read is dominated by an immutable declaration.
        readonly Dictionary<int, Value> fixedViewValues = [];

        Value ReadFixedViewArray(Node node, string element)
        {
            var array = Expression(node.left);
            var index = ToInt32(NumericValue(Expression(node.right), node));
            return LoadFixedArrayItem(array, index, element);
        }

        Value FixedViewArrayLength(Node node, int count)
        {
            Expression(node.left);
            return Constant(count);
        }
    }
}
