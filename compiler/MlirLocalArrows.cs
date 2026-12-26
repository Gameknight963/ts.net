using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal sealed record LocalArrow(MlirPlainClasses.RootCallSites Sites, Node[] Captures, bool UsesVisitorState = false);
    internal sealed record VisitorHelper(LocalArrow Arrow, HashSet<int> Callers);
    sealed record LocalFunctionCandidate(int Declaration, int Owner, int Body, MlirPlainClasses.RootCallSites Sites);
    readonly record struct ScalarArrayCapture(int Initializer, TypeKind Element, bool Mixed = false)
    {
        internal string Storage => Mixed ? NumberStringArrayStorage :
            Element == TypeKind.Number ? NumericArrayStorage : StringArrayStorage;
    }
    internal readonly Dictionary<int, LocalArrow> LocalArrowCalls = [];
    internal readonly Dictionary<int, LocalArrow> LocalArrowFunctions = [];
    internal readonly HashSet<int> ElidedLocalFunctionBindings = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field> LocalArrowCells = [];
    internal readonly HashSet<int> LocalArrowArrayReferences = [];
    internal readonly HashSet<int> VoidDirectArrows = [];
    internal readonly HashSet<int> LocalRecordCaptures = [];
    internal readonly Dictionary<int, VisitorHelper> ProvisionalVisitorHelpers = [];
    readonly HashSet<int> LocalCallbackCaptures = [];

    readonly Dictionary<int, LocalArrow> localArrowCandidates = [];
    readonly List<int[]> localArrowGroups = [];
    readonly Dictionary<int, HashSet<int>> localArrowReaders = [];
    readonly Dictionary<int, MlirPlainClasses.Field> localArrowCellCandidates = [];
    readonly HashSet<int> localArrowReferenceCandidates = [];
    readonly Dictionary<int, ScalarArrayCapture> localArrowScalarArrayCandidates = [];
    readonly Dictionary<int, MlirPlainClasses.RootCallSites> localRecordCalls = [];
    readonly Dictionary<int, int[]> localFunctionAliases = [];

    internal IEnumerable<MlirPlainClasses.RootCallSites> LocalRecordCallCandidates =>
        localArrowCandidates.Values.Select(arrow => arrow.Sites).Concat(scheduledRecordCallCandidates.Values);

    internal void RequireLocalRecordCalls(MlirPlainClasses.RootCallSites sites)
    {
        int symbol = sites.Function.symbol;
        if (!localRecordCalls.TryAdd(symbol, sites) && !localRecordCalls[symbol].Calls.SequenceEqual(sites.Calls))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A local function has conflicting typed call sites.");
    }

    internal bool CapturedOnlyByLocalArrows(int symbol) => localArrowReaders.ContainsKey(symbol);
    internal bool IsLocalArrowReader(int symbol, int function) =>
        localArrowReaders.TryGetValue(symbol, out var readers) && readers.Contains(function);
    internal IEnumerable<int> LocalArrowReadersOf(int symbol) =>
        localArrowReaders.TryGetValue(symbol, out HashSet<int> readers) ? readers : [];
    internal bool CanBorrowCapturedReference(int symbol) =>
        localArrowReferenceCandidates.Contains(symbol) && CapturedOnlyByLocalArrows(symbol);
    IEnumerable<int> ArrayCaptureCallSites(int symbol) =>
        localArrowCandidates.Values.Where(arrow => localArrowReaders[symbol].Contains(arrow.Sites.Function.symbol))
            .SelectMany(arrow => arrow.Sites.Calls);

    void FindLocalArrows(Compiler c)
    {
        var candidates = Declarations.Where(entry => !ElidedLocalFunctionBindings.Contains(entry.Value.Storage.symbol) &&
            entry.Value.Scope > 0 && !entry.Value.IsVar &&
            !entry.Value.IsParameter && entry.Value.Source is
                { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } &&
            N(LocalFunctionInitializer(entry.Value.Source, c)).kind == NodeKind.FunctionValue).ToArray();
        if (candidates.Length == 0) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var nameIds = ids.Where(id => N(id).kind == NodeKind.Name).ToArray();
        if (nameIds.Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var liveNames = nameIds.Where(id => !InEarlyDeadBranch(id, c, incoming)).ToArray();
        var names = liveNames.ToLookup(id => N(id).symbol);
        var namesByOwner = liveNames.ToLookup(Owner);
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var functions = new Dictionary<int, LocalFunctionCandidate>();

        foreach (var (id, declaration) in candidates)
        {
            var local = declaration.Source;
            if (declarations[local.symbol].Count() != 1 || incoming[id] != 1 ||
                incoming[local.left] != 1 || Parent(local.left) != id) continue;

            int initializer = LocalFunctionInitializer(local, c);
            var value = N(initializer);
            if (value is not { symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                LoopClosureSnapshots.ContainsKey(value.symbol) ||
                incoming[initializer] != 1 || Parent(value.left) != initializer ||
                get_symbol(value.symbol, c).function != value.left ||
                functionValues[value.symbol].Count() != 1 || names.Contains(value.symbol)) continue;

            int owner = Owner(id);
            var enclosing = N(owner);
            var function = N(value.left);
            var form = get_token(value.token, c).text;
            bool arrow = local.constant && function.third == 0 && is_text(form, "arrow function", c);
            bool ordinary = is_text(form, "function", c) && N(function.third) is { kind: NodeKind.Undefined } prototype &&
                is_text(get_token(prototype.token, c).text, "function prototype", c);
            if (owner == 0 || enclosing is { right: not 0 } or { internal_continuation: true } ||
                function is not { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0, constant: false, internal_continuation: false } ||
                !arrow && !ordinary ||
                function.symbol != value.symbol ||
                MlirPlainClasses.OrdinaryCallSites(c, this, local.symbol, function, names, incoming,
                    canOmit: SupportsDefault, supportsDefault: SupportsDefault) is not {} sites) continue;
            if (enclosing.fourth != 0)
            {
                var receiver = N(enclosing.fourth);
                if (enclosing.fourth != enclosing.children || receiver is not
                    { kind: NodeKind.Variable, symbol: not 0, name: 0, constant: false, left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                    !is_text(get_token(receiver.token, c).text, "this", c) ||
                    namesByOwner[value.left].Any(read => N(read).symbol == receiver.symbol &&
                        (!arrow || N(Parent(read)) is not { kind: NodeKind.ResolveThis, constant: false } resolve ||
                            resolve.left != read))) continue;
            }

            functions.Add(local.symbol, new(id, owner, value.left, sites));
        }

        var bindingsByBody = functions.ToDictionary(entry => entry.Value.Body, entry => entry.Key);
        var neighbors = functions.Keys.ToDictionary(binding => binding, _ => new HashSet<int>());
        var callees = functions.Keys.ToDictionary(binding => binding, _ => new HashSet<int>());
        var entries = functions.Keys.ToDictionary(binding => binding, _ => new List<int>());
        var visitorCallers = new Dictionary<int, HashSet<int>>();
        var unsupported = new HashSet<int>();
        foreach (var (binding, candidate) in functions)
        {
            foreach (int call in candidate.Sites.Calls)
            {
                int caller = Owner(call);
                if (caller == candidate.Owner) entries[binding].Add(call);
                else if (bindingsByBody.TryGetValue(caller, out int sibling) && functions[sibling].Owner == candidate.Owner)
                {
                    neighbors[binding].Add(sibling);
                    neighbors[sibling].Add(binding);
                    callees[sibling].Add(binding);
                }
                else
                {
                    int creation = InlineVisitorCreation(caller, candidate.Owner, c, incoming);
                    if (creation == 0)
                    {
                        unsupported.Add(binding);
                        continue;
                    }
                    entries[binding].Add(creation);
                    if (!visitorCallers.TryGetValue(binding, out var callers))
                        visitorCallers.Add(binding, callers = []);
                    callers.Add(caller);
                }
            }
        }

        var visited = new HashSet<int>();
        foreach (int binding in functions.Keys)
        {
            if (!visited.Add(binding)) continue;
            var group = new List<int> { binding };
            for (int i = 0; i < group.Count; i++)
                foreach (int neighbor in neighbors[group[i]])
                    if (visited.Add(neighbor)) group.Add(neighbor);
            bool hasSiblingCalls = neighbors[binding].Count != 0;
            bool visitorHelper = visitorCallers.ContainsKey(binding);
            if (!group.Any(symbol => entries[symbol].Count != 0) || group.Any(unsupported.Contains) ||
                hasSiblingCalls && group.Any(visitorCallers.ContainsKey) ||
                !hasSiblingCalls && !visitorHelper && Captured.Contains(binding)) continue;
            if (hasSiblingCalls && group.Any(symbol =>
            {
                var candidate = functions[symbol];
                int block = Parent(candidate.Declaration), body = N(candidate.Owner).left;
                return block != body && (Parent(block) != body || !IsDeclaratorGroup(block, incoming, c));
            })) continue;

            var links = group.SelectMany(caller => callees[caller].Select(callee => (Caller: caller, Callee: callee))).ToArray();
            var reachableEntries = group.ToDictionary(symbol => symbol, symbol => entries[symbol].ToHashSet());
            bool changed;
            do
            {
                changed = false;
                foreach (var (caller, callee) in links)
                {
                    var target = reachableEntries[callee];
                    int count = target.Count;
                    target.UnionWith(reachableEntries[caller]);
                    changed |= target.Count != count;
                }
            } while (changed);
            if (group.Any(symbol => reachableEntries[symbol].Count == 0 ||
                reachableEntries[symbol].Any(call => !Precedes(functions[symbol].Declaration, call)))) continue;

            var captures = group.ToDictionary(symbol => symbol, _ => new Dictionary<int, Node>());
            var cells = new Dictionary<int, MlirPlainClasses.Field>();
            var references = new HashSet<int>();
            var members = group.ToHashSet();
            if (!group.All(symbol => CollectCaptures(functions[symbol], reachableEntries[symbol], members, hasSiblingCalls,
                captures[symbol], cells, references))) continue;
            if (visitorHelper)
            {
                if (Captured.Contains(binding) && captures[binding].Count != 0)
                    ProvisionalVisitorHelpers.Add(binding, new(
                        new(functions[binding].Sites, captures[binding].Values.ToArray()), visitorCallers[binding]));
                continue;
            }

            // A nested closure can also read one of the group's captures.
            if (hasSiblingCalls)
            {
                var groupCaptures = captures.Values.SelectMany(values => values.Values).DistinctBy(node => node.symbol).ToArray();
                foreach (var capture in groupCaptures)
                    foreach (int read in names[capture.symbol])
                        for (int parent = Parents.at(read); parent != 0; parent = Parents.at(parent))
                            if (bindingsByBody.TryGetValue(parent, out int reader) && members.Contains(reader))
                                captures[reader].TryAdd(capture.symbol, capture);
            }
            // Callers must be able to supply all of their callees' captures.
            do
            {
                changed = false;
                foreach (var (caller, callee) in links)
                    if (caller != callee)
                        foreach (var (symbol, capture) in captures[callee])
                            changed |= captures[caller].TryAdd(symbol, capture);
            } while (changed);
            if (group.Any(symbol => captures[symbol].Keys.Any(capture =>
            {
                var (id, declaration) = declarations[capture].Single();
                return !declaration.IsParameter && reachableEntries[symbol].Any(call => !Precedes(id, call));
            }))) continue;
            foreach (int symbol in group)
                localArrowCandidates.Add(symbol, new(functions[symbol].Sites, captures[symbol].Values.ToArray()));
            foreach (var (symbol, field) in cells) localArrowCellCandidates.TryAdd(symbol, field);
            localArrowReferenceCandidates.UnionWith(references);
            if (hasSiblingCalls) localArrowGroups.Add(group.ToArray());
        }

        bool CollectCaptures(LocalFunctionCandidate candidate, HashSet<int> entryCalls, HashSet<int> members, bool grouped,
            Dictionary<int, Node> captures, Dictionary<int, MlirPlainClasses.Field> cells, HashSet<int> references)
        {
            int owner = candidate.Owner, function = candidate.Body;
            foreach (int symbol in namesByOwner[function].Select(read => N(read).symbol).Distinct())
            {
                if (!Captured.Contains(symbol) || members.Contains(symbol)) continue;
                var group = declarations[symbol];
                if (group.Count() != 1) return false;
                var (outerId, outer) = group.Single();
                // Local bindings of the arrow are not incoming captures.
                if (Owner(outerId) == function) continue;
                // Module bindings keep their own storage and initialization checks.
                if (outer.Scope == 0 && Owner(outerId) == 0) continue;
                // A let binding can hold a stable reference. Mutating the object or
                // list does not rebind it, so direct helpers may share that reference.
                bool mutable = names[symbol].Any(read =>
                    !MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true));
                if (Owner(outerId) != owner || outer.IsVar || outer.Storage.type == 0 ||
                    (outer.IsParameter ? !OrdinaryForwardingParameter(outer.Source) :
                        outer.Source is not { kind: NodeKind.Variable, left: not 0,
                            right: 0, third: 0, fourth: 0 } || !entryCalls.All(call => Precedes(outerId, call))) ||
                    names[symbol].Any(read => incoming[read] != 1 || IsWithin(read, outerId) ||
                        UnsupportedBindingUse(read, mutable) ||
                        mutable && !outer.IsParameter && Owner(read) == owner && !Precedes(outerId, read)))
                    return false;
                var type = get_type(outer.Storage.type, c);
                if (type.kind == TypeKind.String)
                {
                    // Pass the current value at each call. An arrow must not
                    // rebind the slot or observe another arrow rebinding it.
                    if (names[symbol].Any(read => Owner(read) != owner && UnsupportedBindingUse(read, mutable: false)))
                        return false;
                    captures.TryAdd(symbol, outer.Storage);
                    continue;
                }
                bool scalar = type.kind is TypeKind.Number or TypeKind.Boolean;
                int block = Parent(outerId), body = N(owner).left;
                bool bodyDeclaration = block == body || Parent(block) == body && IsDeclaratorGroup(block, incoming, c);
                if (mutable && (grouped && !scalar || !outer.IsParameter && !bodyDeclaration)) return false;
                captures.TryAdd(symbol, outer.Storage);
                if (mutable && scalar)
                    cells.TryAdd(symbol, new(get_symbol(symbol, c).name, 0,
                        type.kind == TypeKind.Number ? "!tsnet.number" : "!tsnet.optional_boolean"));
                if (mutable && !scalar) references.Add(symbol);
            }
            return true;
        }

        var byFunction = localArrowCandidates.Values.ToDictionary(candidate => get_symbol(candidate.Sites.Function.symbol, c).function);
        foreach (var outer in localArrowCandidates.Values.SelectMany(arrow => arrow.Captures).DistinctBy(node => node.symbol))
        {
            var (id, binding) = declarations[outer.symbol].Single();
            int owner = Owner(id);
            TrySetLocalArrowReaders(outer.symbol, names[outer.symbol].Select(Owner).Where(reader => reader != owner), byFunction, c);

            if (binding.Scope == 0 || binding.IsParameter || binding.IsVar ||
                binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0 } source ||
                incoming[id] != 1 || incoming[source.left] != 1) continue;
            var element = ScalarArrayElement(outer, c);
            if (c.NumberStringArrayLiteralHints.Contains(id) && IsNumberStringArrayLiteral(source.left, c))
                localArrowScalarArrayCandidates.Add(outer.symbol, new(source.left, element, Mixed: true));
            else if ((element is TypeKind.Number or TypeKind.String && ScalarArrayLiteral(source.left, element, c)) ||
                element == TypeKind.String && IsTypedStringArrayExpression(source.left, c, requirePresent: true))
                localArrowScalarArrayCandidates.Add(outer.symbol, new(source.left, element));
        }

        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        bool SupportsDefault(Node parameter) => declarations[parameter.symbol].Count() == 1 &&
            SupportsLocalDefault(declarations[parameter.symbol].Single().Key, parameter, c);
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
        bool Precedes(int declaration, int call) => BindingPrecedes(declaration, call, incoming, c);

        bool UnsupportedBindingUse(int read, bool mutable)
        {
            for (int child = read, id = Parent(read); id != 0; child = id, id = Parent(id))
            {
                var context = N(id);
                if (context.kind is NodeKind.Function or NodeKind.Property or NodeKind.Index) return false;
                if (context.kind == NodeKind.Destructure && context.left != child ||
                    context.left == child && (context.kind is NodeKind.ForOf or NodeKind.ForIn ||
                        !mutable && context.kind is (NodeKind.Assign or NodeKind.Update))) return true;
            }
            return false;
        }
    }

    internal int InlineVisitorCreation(int function, int owner, Compiler c, int[] incoming)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        if (function == 0 || owner == 0 || incoming[function] != 1) return 0;
        int creation = Parents.at(function);
        if (creation == 0 || incoming[creation] != 1 || N(creation) is not
            { kind: NodeKind.FunctionValue, right: 0, third: 0, fourth: 0, children: 0, constant: false } value ||
            value.left != function) return 0;
        int property = Parents.at(creation);
        if (property == 0 || incoming[property] != 1 || N(property) is not
            { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } field ||
            field.left != creation) return 0;
        int literal = Parents.at(property);
        if (literal == 0 || incoming[literal] != 1 || N(literal).kind != NodeKind.Object) return 0;
        int enclosing = literal;
        while (enclosing != 0 && N(enclosing).kind != NodeKind.Function) enclosing = Parents.at(enclosing);
        return enclosing == owner ? creation : 0;
    }

    void TrySetLocalArrowReaders(int symbol, IEnumerable<int> readerBodies, IReadOnlyDictionary<int, LocalArrow> byBody, Compiler c)
    {
        var readers = readerBodies.ToHashSet();
        if (readers.Count != 0 && readers.All(reader => byBody.TryGetValue(reader, out var arrow) &&
            arrow.Captures.Any(capture => capture.symbol == symbol)))
            localArrowReaders[symbol] = readers.Select(reader => get_node(reader, c).symbol).ToHashSet();
    }

    internal bool InsideFunctionBody(int id, int function, int[] incoming, Compiler c)
    {
        int body = get_node(function, c).left;
        for (; id != 0 && incoming[id] == 1; id = Parents.at(id))
            if (id == body) return true;
        return false;
    }

    internal bool BindingPrecedes(int declaration, int call, int[] incoming, Compiler c)
    {
        int Parent(int id) => Parents.at(id);
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int block = Parent(declaration);
        if (N(block).kind != NodeKind.Block || incoming[block] != 1 || incoming[declaration] != 1) return false;
        if (LaterStatement(declaration, block, call)) return true;
        if (N(Parent(block)).kind != NodeKind.Block || !IsDeclaratorGroup(block, incoming, c)) return false;
        return LaterStatement(block, Parent(block), call);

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
    }

    internal static bool IsDeclaratorGroup(int block, int[] incoming, Compiler c)
    {
        // The frontend groups multiple declarators without a new scope.
        var group = get_node(block, c);
        if (group is not { kind: NodeKind.Block, name: 0, children: not 0 } || incoming[block] != 1) return false;
        for (int child = group.children; child != 0;)
        {
            var declaration = get_node(child, c);
            if (declaration.kind != NodeKind.Variable) return false;
            child = declaration.next;
        }
        return true;
    }

    void FinalizeLocalArrows(Compiler c, bool afterRecordArguments = false)
    {
        if (afterRecordArguments && !LocalRecordCaptures.Overlaps(Captured) &&
            !OmittedParameters.Overlaps(Captured) && !EmptyOptionParameters.Overlaps(Captured) &&
            !LocalCallbackCaptures.Overlaps(Captured) &&
            localArrowGroups.Count == 0 && localRecordCalls.Count == 0 &&
            !localArrowScalarArrayCandidates.Keys.Any(Captured.Contains) && !capturedScalarArrayParameters.Overlaps(Captured) &&
            !localArrowReaders.Keys.Any(symbol => Captured.Contains(symbol) && HasReceiver(symbol))) return;

        if (afterRecordArguments)
            foreach (int symbol in LocalRecordCaptures.Where(Captured.Contains))
                if (CanBorrowCapturedReference(symbol) && PlainClasses.LocalInstances.TryGetValue(symbol, out var layout))
                    localArrowCellCandidates.TryAdd(symbol,
                        new(get_symbol(symbol, c).name, 0, "!tsnet.clr_record", Nested: layout));

        bool HasIntegerArray(Node node)
        {
            string storage = TypedArrayBindings.GetValueOrDefault(node.symbol);
            return OwnedIntegerStorage(storage) ||
                ArrayViewStorage(storage) && !localArrowReferenceCandidates.Contains(node.symbol);
        }
        bool HasReceiver(int symbol) => localArrowReaders.ContainsKey(symbol) && PlainClasses.Receivers.ContainsKey(symbol) &&
            Bindings.TryGetValue(symbol, out var receiver) && receiver.IsParameter &&
            !PlainClasses.Constructors.Contains(get_node(receiver.Scope, c).symbol);
        bool UsesDirectValue(int symbol) => HasReceiver(symbol) || LocalRecordCaptures.Contains(symbol) ||
            Bindings.TryGetValue(symbol, out var list) && HasRecordList(list.Storage) ||
            OmittedParameters.Contains(symbol) || EmptyOptionParameters.Contains(symbol) ||
            LocalCallbackCaptures.Contains(symbol) || HasScalarArray(symbol) ||
            capturedScalarArrayParameters.Contains(symbol);
        bool HasScalarArray(int symbol) =>
            localArrowScalarArrayCandidates.TryGetValue(symbol, out var candidate) &&
            localArrowReaders.ContainsKey(symbol) &&
            (!TypedArrayBindings.TryGetValue(symbol, out string storage) || storage == candidate.Storage) &&
            !PlainClasses.LocalInstances.ContainsKey(symbol) && !PlainClasses.Lists.ContainsKey(symbol) &&
            !NullableStringRowBindings.Contains(symbol) &&
            !PlainClasses.ListLiterals.ContainsKey(candidate.Initializer) &&
            !PlainClasses.TupleLiterals.ContainsKey(candidate.Initializer) &&
            !PlainClasses.RecordLiterals.ContainsKey(candidate.Initializer) &&
            (candidate.Storage == NumericArrayStorage || !NumericArrayLiterals.Contains(candidate.Initializer)) &&
            (candidate.Storage == StringArrayStorage || !StringArrayLiterals.Contains(candidate.Initializer)) &&
            (candidate.Mixed || !NumberStringArrayLiterals.Contains(candidate.Initializer));
        bool HasRecord(Node node) => LocalRecordCaptures.Contains(node.symbol) &&
            !TypedArrayBindings.ContainsKey(node.symbol) &&
            (!PlainClasses.NullableRecordBindings.Contains(node.symbol) ||
                localArrowCellCandidates.ContainsKey(node.symbol) ||
                Bindings.TryGetValue(node.symbol, out var binding) && binding.IsParameter);
        bool HasRecordList(Node node) => PlainClasses.Lists.ContainsKey(node.symbol) &&
            !PlainClasses.SparseRecordLists.Contains(node.symbol) &&
            !PlainClasses.CompletionListBindings.Contains(node.symbol) &&
            Bindings.TryGetValue(node.symbol, out var listBinding) &&
            (listBinding.IsParameter || !PlainClasses.FixedRecordArrays.ContainsKey(listBinding.Source.left)) &&
            localArrowReaders.ContainsKey(node.symbol);
        var eligible = localArrowCandidates.Values.Where(arrow =>
            !PlainClasses.ErasedFunctions.Contains(arrow.Sites.Function.symbol) &&
            (!LocalArrowFunctions.TryGetValue(arrow.Sites.Function.symbol, out var selected) || ReferenceEquals(selected, arrow)) &&
            arrow.Captures.All(node => get_type(node.type, c).kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String ||
                HasIntegerArray(node) || HasRecord(node) || HasRecordList(node) || HasReceiver(node.symbol) || OmittedParameters.Contains(node.symbol) ||
                EmptyOptionParameters.Contains(node.symbol) ||
                LocalCallbackCaptures.Contains(node.symbol) || HasScalarArray(node.symbol) ||
                capturedScalarArrayParameters.Contains(node.symbol)) &&
            arrow.Captures.Count(HasIntegerArray) <= 1)
            .Select(arrow => arrow.Sites.Function.symbol).ToHashSet();
        // One rejected arrow can invalidate other arrows through their shared cells.
        bool removed;
        do
        {
            removed = false;
            foreach (var group in localArrowGroups)
            {
                var arrows = group.Select(binding => localArrowCandidates[binding]);
                if (afterRecordArguments && arrows.All(arrow => eligible.Contains(arrow.Sites.Function.symbol)) &&
                    !arrows.SelectMany(arrow => arrow.Captures).Any(binding =>
                        HasIntegerArray(binding) || OmittedParameters.Contains(binding.symbol)))
                    continue;
                foreach (var arrow in arrows) removed |= eligible.Remove(arrow.Sites.Function.symbol);
            }
            foreach (var arrow in localArrowCandidates.Values)
                if (eligible.Contains(arrow.Sites.Function.symbol) && arrow.Captures.Any(binding =>
                    (localArrowCellCandidates.ContainsKey(binding.symbol) || localArrowReferenceCandidates.Contains(binding.symbol) ||
                     UsesDirectValue(binding.symbol) ||
                     get_type(binding.type, c).kind == TypeKind.String) &&
                    (!localArrowReaders.TryGetValue(binding.symbol, out var readers) || !readers.IsSubsetOf(eligible))))
                    removed |= eligible.Remove(arrow.Sites.Function.symbol);
        } while (removed);
        if (afterRecordArguments && Captured.Any(symbol =>
            UsesDirectValue(symbol) && (!localArrowReaders.TryGetValue(symbol, out var readers) ||
                !readers.IsSubsetOf(eligible))))
            throw new MlirTypedRejectionException(
                "Dynamic code is disabled. A local function capturing typed values requires a runtime lexical frame.");

        foreach (var (binding, arrow) in localArrowCandidates)
        {
            if (!eligible.Contains(arrow.Sites.Function.symbol) || LocalArrowFunctions.ContainsKey(arrow.Sites.Function.symbol)) continue;
            SelectDirectLocalFunction(binding, arrow);
            Captured.Remove(binding);
        }
        foreach (var (symbol, readers) in localArrowReaders)
        {
            if (!Captured.Contains(symbol) || !readers.IsSubsetOf(eligible)) continue;
            if (localArrowCellCandidates.TryGetValue(symbol, out var field)) LocalArrowCells.TryAdd(symbol, field);
            if (localArrowReferenceCandidates.Contains(symbol) && !UsesDirectValue(symbol))
                LocalArrowArrayReferences.Add(symbol);
            if (HasScalarArray(symbol))
            {
                var array = localArrowScalarArrayCandidates[symbol];
                if (array.Mixed) NumberStringArrayLiterals.Add(array.Initializer);
                else SelectScalarArrayLiteral(array.Initializer, array.Element, c);
                TypedArrayBindings.TryAdd(symbol, array.Storage);
            }
            Captured.Remove(symbol);
        }
        foreach (var sites in ModuleArrows.Values.Concat(ImmediateArrows.Values)
            .Concat(LocalArrowFunctions.Values.Select(arrow => arrow.Sites)))
            MarkVoidDirectArrow(sites, c);
        if (afterRecordArguments) ValidateRequiredLocalRecordCalls(allowScheduledCandidates: true);
    }

    void ValidateRequiredLocalRecordCalls(bool allowScheduledCandidates = false)
    {
        if (localRecordCalls.Values.Any(sites =>
        {
            int symbol = sites.Function.symbol;
            if (LocalArrowFunctions.TryGetValue(symbol, out var arrow))
                return sites.Calls.Any(call => LocalArrowCalls.GetValueOrDefault(call)?.Sites.Function.symbol != symbol) ||
                    (scheduledRecordCallCandidates.ContainsKey(symbol) && !Matches(arrow.Sites, sites));
            return !allowScheduledCandidates || !scheduledRecordCallCandidates.TryGetValue(symbol, out var candidate) ||
                !Matches(candidate, sites);
        }))
            throw new MlirTypedRejectionException(
                "Dynamic code is disabled. Passing records through a local function needs typed calls.");

        static bool Matches(MlirPlainClasses.RootCallSites actual, MlirPlainClasses.RootCallSites expected) =>
            actual.Calls.SequenceEqual(expected.Calls) &&
            actual.Arguments.Length == expected.Arguments.Length &&
            actual.Arguments.Zip(expected.Arguments).All(pair => pair.First.SequenceEqual(pair.Second));
    }

    void MarkVoidDirectArrow(MlirPlainClasses.RootCallSites sites, Compiler c)
    {
        if (sites.Calls.All(DiscardsResult) && HasOnlyBareReturns(sites.Function.left, c))
            VoidDirectArrows.Add(sites.Function.symbol);
        bool DiscardsResult(int child)
        {
            for (int parent = Parents.at(child); parent != 0; child = parent, parent = Parents.at(child))
            {
                var use = get_node(parent, c);
                if (use.kind is NodeKind.Expression or NodeKind.Sequence && use.left == child) return true;
                if (use.kind != NodeKind.Sequence || use.right != child) return false;
            }
            return false;
        }
    }

    internal static bool HasOnlyBareReturns(int id, Compiler c)
    {
        if (id == 0) return true;
        var node = get_node(id, c);
        if (node.kind is NodeKind.Function or NodeKind.FunctionValue or NodeKind.Break or NodeKind.Continue) return true;
        if (node.kind == NodeKind.Return) return node.left == 0;
        if (node.kind == NodeKind.Try) return false;
        if (!HasOnlyBareReturns(node.left, c) || !HasOnlyBareReturns(node.right, c) ||
            !HasOnlyBareReturns(node.third, c) || !HasOnlyBareReturns(node.fourth, c)) return false;
        for (int child = node.children; child != 0; child = get_node(child, c).next)
            if (!HasOnlyBareReturns(child, c)) return false;
        return true;
    }

    void TrimLocalArrowCaptures(Compiler c)
    {
        if (localArrowGroups.Count == 0) return;
        var groups = new List<LocalArrow[]>();
        var ownerGroups = new Dictionary<int, LocalArrow[]>();
        foreach (var bindings in localArrowGroups)
        {
            var arrows = bindings.Select(binding => localArrowCandidates[binding]).ToArray();
            // Other closure plans can replace a signature or its call sites.
            if (arrows.All(arrow => arrow.Captures.Length == 0) || arrows.Any(arrow =>
                !ReferenceEquals(LocalArrowFunctions.GetValueOrDefault(arrow.Sites.Function.symbol), arrow) ||
                arrow.Sites.Calls.Any(call => !ReferenceEquals(LocalArrowCalls.GetValueOrDefault(call), arrow)))) continue;
            groups.Add(arrows);
            foreach (var arrow in arrows)
                ownerGroups.Add(get_symbol(arrow.Sites.Function.symbol, c).function, arrows);
        }
        if (groups.Count == 0) return;

        var required = ownerGroups.Keys.ToDictionary(owner => owner, _ => new HashSet<int>());
        var captureSymbols = groups.SelectMany(group => group.SelectMany(arrow => arrow.Captures))
            .Select(capture => capture.symbol).ToHashSet();
        foreach (int id in Enumerable.Range(1, c.node_store.count()))
        {
            var node = get_node(id, c);
            if (node.kind != NodeKind.Name || !captureSymbols.Contains(node.symbol)) continue;
            // A nested body can use a capture when creating another closure.
            for (int parent = Parents.at(id); parent != 0; parent = Parents.at(parent))
                if (required.TryGetValue(parent, out var names)) names.Add(node.symbol);
        }

        var callsByGroup = new Dictionary<LocalArrow[], List<(int Caller, int Callee)>>();
        var otherCalls = new HashSet<LocalArrow[]>();
        foreach (var (call, target) in LocalArrowCalls)
        {
            int callee = get_symbol(target.Sites.Function.symbol, c).function;
            for (int parent = Parents.at(call); parent != 0; parent = Parents.at(parent))
            {
                if (!ownerGroups.TryGetValue(parent, out var group)) continue;
                if (ownerGroups.GetValueOrDefault(callee) != group)
                {
                    otherCalls.Add(group);
                    continue;
                }
                if (!callsByGroup.TryGetValue(group, out var links)) callsByGroup.Add(group, links = []);
                links.Add((parent, callee));
            }
        }
        foreach (var group in groups)
        {
            if (otherCalls.Contains(group)) continue;
            if (callsByGroup.TryGetValue(group, out var calls))
            {
                bool changed;
                do
                {
                    changed = false;
                    foreach (var (caller, callee) in calls)
                    {
                        int count = required[caller].Count;
                        required[caller].UnionWith(required[callee]);
                        changed |= required[caller].Count != count;
                    }
                }
                while (changed);
            }
            foreach (var arrow in group)
            {
                int owner = get_symbol(arrow.Sites.Function.symbol, c).function;
                var captures = arrow.Captures.Where(capture => required[owner].Contains(capture.symbol)).ToArray();
                if (captures.Length != arrow.Captures.Length)
                    UpdateDirectLocalFunction(arrow with { Captures = captures });
            }
        }
    }

    void SelectDirectLocalFunction(int binding, LocalArrow arrow)
    {
        bool ErasedCapture(Node capture) =>
            OmittedParameters.Contains(capture.symbol) || EmptyOptionParameters.Contains(capture.symbol);
        if (arrow.Captures.Any(ErasedCapture))
            arrow = arrow with { Captures = arrow.Captures.Where(capture => !ErasedCapture(capture)).ToArray() };
        ElidedLocalFunctionBindings.Add(binding);
        if (localFunctionAliases.TryGetValue(binding, out var aliases))
            ElidedLocalFunctionBindings.UnionWith(aliases);
        UpdateDirectLocalFunction(arrow);
    }

    void UpdateDirectLocalFunction(LocalArrow arrow)
    {
        LocalArrowFunctions[arrow.Sites.Function.symbol] = arrow;
        foreach (int call in arrow.Sites.Calls) LocalArrowCalls[call] = arrow;
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool IsVoidTypedBody => IsVoidPromiseCallback ||
            function is {} fn && (owner.captures.VoidDirectArrows.Contains(fn.symbol) ||
                owner.captures.VoidCallbackTargets.Contains(fn.symbol) ||
                owner.captures.PlainClasses.Constructors.Contains(fn.symbol) ||
                owner.captures.PlainClasses.VoidFunctions.Contains(fn.symbol) ||
                owner.captures.VoidRecordClosures.Contains(fn.symbol) ||
                owner.captures.TypedScheduledCallbacks.Contains(fn.symbol));

        Node[] LocalArrowCaptures(Node function) =>
            owner.captures.LocalArrowFunctions.TryGetValue(function.symbol, out var arrow) ? arrow.Captures :
            owner.captures.RecordSortCaptures.TryGetValue(function.symbol, out var array) ? [array] : [];

        IEnumerable<string> LocalArrowParameters(Node function) =>
            LocalArrowCaptures(function).Select(binding => $"%capture{binding.symbol}: {LocalArrowCaptureType(binding)}");

        string LocalArrowCaptureType(Node binding) => owner.captures.LocalArrowCells.TryGetValue(binding.symbol, out var field)
            ? owner.PlainClassType([field]) : owner.captures.LocalArrowArrayReferences.Contains(binding.symbol)
                ? LocalArrayReferenceType(binding) : owner.AbiType(binding);

        string LocalArrayReferenceType(Node binding) =>
            $"memref<1x{owner.StorageType(binding)}, \"tsnet.byref\">";

        bool HasLocalArrayReferenceParameter(int symbol) => owner.captures.LocalArrowArrayReferences.Contains(symbol) &&
            function is { } fn && LocalArrowCaptures(fn).Any(binding => binding.symbol == symbol);

        Value LocalArrayReference(Node binding)
        {
            string name = HasLocalArrayReferenceParameter(binding.symbol) ? "%capture" : "%s";
            return new(name + binding.symbol, LocalArrayReferenceType(binding));
        }

        Value LocalArrowArgument(Node binding, Node call)
        {
            if (owner.captures.LocalArrowCells.ContainsKey(binding.symbol)) return ReadLocalArrowCell(binding);
            if (!owner.captures.LocalArrowArrayReferences.Contains(binding.symbol))
                return DirectArgument(Read(binding), binding, call);
            Ready(binding);
            return LocalArrayReference(binding);
        }

        void InitializeLocalArrowCaptures(Node function)
        {
            foreach (var binding in LocalArrowCaptures(function))
                if (!owner.captures.LocalArrowCells.ContainsKey(binding.symbol) &&
                    !owner.captures.LocalArrowArrayReferences.Contains(binding.symbol))
                    packedValues.Add(binding.symbol, Unpack(new($"%capture{binding.symbol}", owner.AbiType(binding))));
        }

        Value ReadLocalArrowCell(Node binding)
        {
            string type = LocalArrowCaptureType(binding);
            if (HasLocalArrowCellParameter(binding.symbol))
                return new($"%capture{binding.symbol}", type);
            if (function is {} fn && ClosureMethod is {} closure &&
                owner.captures.CallbackReceiverBindings.GetValueOrDefault(fn.symbol) == binding.symbol)
                return ClosureReceiver(closure);
            Ready(binding);
            return Instruction($"memref.load %s{binding.symbol}[%zero_index] : memref<1x{type}>", type);
        }

        bool HasLocalArrowCellParameter(int symbol) => owner.captures.LocalArrowCells.ContainsKey(symbol) &&
            function is { } fn && LocalArrowCaptures(fn).Any(capture => capture.symbol == symbol);

        void StoreLocalArrowCell(Node binding, MlirPlainClasses.Field field, Value value, bool initialize)
        {
            Value cell;
            if (initialize)
            {
                string type = LocalArrowCaptureType(binding);
                cell = Instruction($"\"tsnet.clr_record_new\"() : () -> {type}", type);
                Line($"memref.store {cell.Name}, %s{binding.symbol}[%zero_index] : memref<1x{type}>");
            }
            else cell = ReadLocalArrowCell(binding);
            WriteClrField(cell, field, value, binding);
        }
    }
}
