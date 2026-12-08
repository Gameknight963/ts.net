using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal sealed record LocalArrow(MlirPlainClasses.RootCallSites Sites, Node[] Captures);
    internal readonly Dictionary<int, LocalArrow> LocalArrowCalls = [];
    internal readonly Dictionary<int, LocalArrow> LocalArrowFunctions = [];
    internal readonly HashSet<int> LocalArrowDeclarations = [];

    readonly Dictionary<int, LocalArrow> localArrowCandidates = [];
    readonly Dictionary<int, HashSet<int>> localArrowReaders = [];

    bool CapturedOnlyByLocalArrows(int symbol) => localArrowReaders.ContainsKey(symbol);

    void FindLocalArrows(Compiler c)
    {
        var candidates = Declarations.Where(entry => entry.Value.Scope > 0 && !entry.Value.IsVar &&
            !entry.Value.IsParameter && entry.Value.Source is
                { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } &&
            N(entry.Value.Source.left).kind == NodeKind.FunctionValue).ToArray();
        if (candidates.Length == 0) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var nameIds = ids.Where(id => N(id).kind == NodeKind.Name).ToArray();
        if (nameIds.Any(id => is_text(N(id).name, "eval", c))) return;
        var names = nameIds.ToLookup(id => N(id).symbol);
        var namesByOwner = nameIds.ToLookup(Owner);
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        foreach (var (id, declaration) in candidates)
        {
            var local = declaration.Source;
            if (Captured.Contains(local.symbol) || declarations[local.symbol].Count() != 1 || incoming[id] != 1 ||
                incoming[local.left] != 1 || Parent(local.left) != id) continue;

            var value = N(local.left);
            if (value is not { symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                LoopClosureSnapshots.ContainsKey(value.symbol) ||
                !is_text(get_token(value.token, c).text, "arrow function", c) ||
                Parent(value.left) != local.left || get_symbol(value.symbol, c).function != value.left ||
                functionValues[value.symbol].Count() != 1 || names.Contains(value.symbol)) continue;

            int owner = Owner(id);
            var function = N(value.left);
            if (owner == 0 || N(owner) is { right: not 0 } or { fourth: not 0 } or { internal_continuation: true } ||
                function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0, internal_continuation: false } ||
                function.symbol != value.symbol ||
                MlirPlainClasses.OrdinaryCallSites(c, this, local.symbol, function, names, incoming) is not {} sites ||
                !sites.Calls.All(call => Owner(call) == owner && Precedes(id, call))) continue;

            var captures = new List<Node>();
            int arrayCaptures = 0;
            bool valid = true;
            foreach (int symbol in namesByOwner[value.left].Select(read => N(read).symbol).Distinct())
            {
                if (!Captured.Contains(symbol)) continue;
                var group = declarations[symbol];
                if (group.Count() != 1) { valid = false; break; }
                var (outerId, outer) = group.Single();
                // Local bindings of the arrow are not incoming captures.
                if (Owner(outerId) == value.left) continue;
                if (Owner(outerId) != owner || outer.IsVar || outer.Storage.type == 0 ||
                    (outer.IsParameter ? !OrdinaryForwardingParameter(outer.Source) :
                        outer.Source is not { kind: NodeKind.Variable, constant: true, left: not 0,
                            right: 0, third: 0, fourth: 0 } || !sites.Calls.All(call => Precedes(outerId, call))) ||
                    names[symbol].Any(read => incoming[read] != 1 || IsWithin(read, outerId) || WritesBinding(read)))
                {
                    valid = false;
                    break;
                }
                var type = get_type(outer.Storage.type, c);
                if (type.kind is not (TypeKind.Number or TypeKind.Boolean) && ++arrayCaptures != 1)
                {
                    valid = false;
                    break;
                }
                captures.Add(outer.Storage);
            }
            if (valid) localArrowCandidates.Add(local.symbol, new(sites, captures.ToArray()));
        }

        var byFunction = localArrowCandidates.Values.ToDictionary(candidate => get_symbol(candidate.Sites.Function.symbol, c).function);
        foreach (var outer in localArrowCandidates.Values.SelectMany(arrow => arrow.Captures).DistinctBy(node => node.symbol))
        {
            int owner = Owner(declarations[outer.symbol].Single().Key);
            var readers = names[outer.symbol].Select(Owner).Where(id => id != owner).ToHashSet();
            if (readers.Count != 0 && readers.All(id => byFunction.TryGetValue(id, out var arrow) &&
                arrow.Captures.Any(binding => binding.symbol == outer.symbol)))
                localArrowReaders.Add(outer.symbol, readers.Select(id => N(id).symbol).ToHashSet());
        }

        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }
        bool IsWithin(int id, int ancestor)
        {
            for (; id != 0; id = Parent(id))
                if (id == ancestor) return true;
            return false;
        }
        bool Precedes(int declaration, int call)
        {
            int block = Parent(declaration);
            if (N(block).kind != NodeKind.Block || incoming[block] != 1 || incoming[declaration] != 1) return false;
            if (LaterStatement(declaration, block, call)) return true;
            if (N(block).name != 0 || N(Parent(block)).kind != NodeKind.Block) return false;
            // The frontend groups multiple declarators in a transparent block.
            for (int child = N(block).children; child != 0; child = N(child).next)
                if (N(child).kind != NodeKind.Variable) return false;
            return LaterStatement(block, Parent(block), call);
        }
        bool LaterStatement(int declaration, int block, int call)
        {
            while (call != 0 && Parent(call) != block)
            {
                if (incoming[call] != 1) return false;
                call = Parent(call);
            }
            if (call == 0 || incoming[call] != 1) return false;
            for (int sibling = N(declaration).next; sibling != 0; sibling = N(sibling).next)
                if (sibling == call) return true;
            return false;
        }
        bool WritesBinding(int read)
        {
            for (int child = read, id = Parent(read); id != 0; child = id, id = Parent(id))
            {
                var context = N(id);
                if (context.kind is NodeKind.Function or NodeKind.Property or NodeKind.Index) return false;
                if (context.kind == NodeKind.Destructure && context.left != child ||
                    context.left == child && context.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForOf or NodeKind.ForIn)
                    return true;
            }
            return false;
        }
    }

    void FinalizeLocalArrows(Compiler c)
    {
        foreach (var (binding, arrow) in localArrowCandidates)
        {
            if (arrow.Captures.Any(node => get_type(node.type, c).kind is not (TypeKind.Number or TypeKind.Boolean) &&
                !OwnedIntegerStorage(TypedArrayBindings.GetValueOrDefault(node.symbol)))) continue;
            LocalArrowDeclarations.Add(binding);
            LocalArrowFunctions.Add(arrow.Sites.Function.symbol, arrow);
            foreach (int call in arrow.Sites.Calls) LocalArrowCalls.Add(call, arrow);
        }
        foreach (var (symbol, readers) in localArrowReaders)
            if (readers.All(LocalArrowFunctions.ContainsKey)) Captured.Remove(symbol);
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Node[] LocalArrowCaptures(Node function) =>
            owner.captures.LocalArrowFunctions.TryGetValue(function.symbol, out var arrow) ? arrow.Captures : [];

        IEnumerable<string> LocalArrowParameters(Node function) =>
            LocalArrowCaptures(function).Select(binding => $"%capture{binding.symbol}: {owner.AbiType(binding)}");

        void InitializeLocalArrowCaptures(Node function)
        {
            foreach (var binding in LocalArrowCaptures(function))
                packedValues.Add(binding.symbol, Unpack(new($"%capture{binding.symbol}", owner.AbiType(binding))));
        }
    }
}
