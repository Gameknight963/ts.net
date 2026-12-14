using static Tsnet.Compiler.CompilerFunctions;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed record TupleMap(int Creation, int[] Bindings, int[] Reads, int[] Writes, int[] Iterations,
        (int Name, int Value)[] Initializers, TupleResult Values, int[] Aliases, (int Read, int Index)[] Projections,
        int[] BareEntries, int[] PayloadReads, (int Assignment, int Operand)[] Unwraps, int[] ViewBranches,
        Dictionary<int, (int Name, int Value)[]> Directories, HashSet<int> DirectoryValues,
        int[] DirectoryReads, int[] DirectoryAssertions, int[] BareEntryBranches)
    {
        internal bool HasUntupledEntries => BareEntries.Length != 0 || Directories.Count != 0;
        internal bool OnlyBareEntries => Values.Returns.Length == 0;
        internal IEnumerable<int> PayloadProducers => Values.Returns.Select(tuple => tuple.Elements[0])
            .Where(id => !DirectoryValues.Contains(id)).Concat(BareEntries);
    }
    internal sealed record TupleMapLayout(Field[] Fields, bool Ordered, Field Tag = null, Field Directory = null);

    internal readonly List<TupleMap> TupleMapCandidates = [];
    internal readonly Dictionary<int, TupleMapLayout> TupleMaps = [];
    internal readonly Dictionary<int, TupleMapLayout> TupleMapCreations = [];
    internal readonly Dictionary<int, (int Name, int Value)[]> TupleMapInitializers = [];
    internal readonly HashSet<int> ModuleTupleMaps = [];
    internal readonly HashSet<int> TupleMapReads = [];
    internal readonly HashSet<int> TupleMapWrites = [];
    internal readonly HashSet<int> TupleMapIterations = [];
    internal readonly HashSet<int> TupleMapAliases = [];
    internal readonly Dictionary<int, Field> TupleMapTags = [];
    internal readonly Dictionary<int, Field> TupleMapPayloadReads = [];
    internal readonly Dictionary<int, Field> TupleMapDirectoryReads = [];
    internal readonly HashSet<int> TupleMapDirectoryValues = [];
    internal readonly HashSet<int> TupleMapBareElements = [];
    internal readonly HashSet<int> TupleMapUnwrapOperands = [];
    internal readonly Dictionary<int, int> TupleMapUnwraps = [];

    static IEnumerable<(int Call, RootCallSites Group, int Index)> MapCallArguments(IEnumerable<RootCallSites> groups)
    {
        foreach (var group in groups)
            for (int index = 0; index < group.Calls.Length; index++)
                yield return (group.Calls[index], group, index);
    }

    internal void PlanTupleMaps(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var declarations = captures.Declarations.ToLookup(pair => pair.Value.Storage.symbol);
        var tupleObjects = new Dictionary<(int Creation, int Budget), bool>();
        bool DirectoryLiteral(int id) => N(id) is
            { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false };
        int DirectoryDeclaration(int id)
        {
            if (N(id) is not { kind: NodeKind.Name, symbol: not 0 } name || declarations[name.symbol].Count() != 1)
                return 0;
            var (declaration, binding) = declarations[name.symbol].Single();
            return binding is { IsVar: false, IsParameter: false, Source: { kind: NodeKind.Variable, constant: true, left: not 0 } } &&
                DirectoryLiteral(binding.Source.left) ? declaration : 0;
        }

        bool TupleObject(int id, int budget = 32)
        {
            if (budget == 0) return false;
            int declaration = DirectoryDeclaration(id);
            if (declaration != 0) id = captures.Declarations[declaration].Source.left;
            if (!DirectoryLiteral(id)) return false;
            if (tupleObjects.TryGetValue((id, budget), out bool cached)) return cached;
            bool hasTuple = CallbackNodes(c, N(id).children).Any(child =>
                N(child) is { kind: NodeKind.Property, left: not 0 } property &&
                (N(property.left).kind is NodeKind.Array or NodeKind.Assert || TupleObject(property.left, budget - 1)));
            tupleObjects.Add((id, budget), hasTuple);
            return hasTuple;
        }
        bool HasMapInitializers(int id) => TupleObject(id) || CallbackNodes(c, N(id).children).Any(child =>
            N(child) is { kind: NodeKind.Property, left: not 0 } property &&
            (DirectoryLiteral(property.left) || DirectoryDeclaration(property.left) != 0));

        var ids = Enumerable.Range(1, c.node_store.count());
        int[] incoming = null;
        var bindingsWithLiterals = captures.Declarations.Select(pair =>
            (Binding: pair.Key, Creation: pair.Value.Source.left,
                NullPrototype: NullPrototypeRecordMapCall(pair.Value.Source.left, c, ref incoming)))
            .Where(candidate => candidate.NullPrototype != 0 || DirectoryLiteral(candidate.Creation) &&
                (N(candidate.Creation).children == 0 || HasMapInitializers(candidate.Creation)));
        var literalArguments = ids.Where(id => N(id).kind == NodeKind.Object &&
            N(captures.Parents.at(id)) is { kind: NodeKind.Call } call && call.left != id && HasMapInitializers(id))
            .Select(id => (Binding: 0, Creation: id, NullPrototype: 0));
        var candidates = bindingsWithLiterals.Concat(literalArguments).ToArray();
        if (candidates.Length == 0) return;
        incoming ??= RecordIncomingEdges(c);
        var names = ids.Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var module = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();
        Dictionary<int, (RootCallSites Group, int Index)> directCalls = null;
        Dictionary<int, RootCallSites> closedFunctions = null;
        bool? stableArrayBuffer = null;

        // Replacing or exposing Object could change the result of an intrinsic creation.
        var nullCreations = candidates.Where(candidate => candidate.NullPrototype != 0)
            .Select(candidate => candidate.NullPrototype).ToHashSet();
        if (nullCreations.Count != 0 && Enumerable.Range(1, c.node_store.count()).Any(ExposesObject))
            nullCreations.Clear();

        foreach (var (declarationId, creation, nullPrototype) in candidates)
        {
            if (nullPrototype != 0 && !nullCreations.Contains(nullPrototype)) continue;
            if (!TryPlanMap(declarationId, creation, nullPrototype, includeDirectoryTuples: true, out bool triedDirectoryTuples) &&
                triedDirectoryTuples)
                TryPlanMap(declarationId, creation, nullPrototype, includeDirectoryTuples: false, out _);
        }

        bool TryPlanMap(int declarationId, int creation, int nullPrototype, bool includeDirectoryTuples, out bool triedDirectoryTuples)
        {
            var bindings = new HashSet<int>();
            var reads = new List<int>();
            var writes = new List<int>();
            var iterations = new HashSet<int>();
            var keySources = new HashSet<int>();
            var callArguments = new HashSet<int>();
            var patterns = new List<int>();
            var literals = new List<(int Expression, int[] Elements)>();
            var initializers = new List<(int Name, int Value)>();
            var aliases = new HashSet<int>();
            var projections = new List<(int Read, int Index)>();
            var bareEntries = new List<int>();
            var directories = new Dictionary<int, (int Name, int Value)[]>();
            var directoryValues = new HashSet<int>();
            var directorySymbols = new HashSet<int>();
            var collectingDirectories = new HashSet<int>();
            var directoryReads = new HashSet<int>();
            var directoryAssertions = new HashSet<int>();
            var directoryArguments = new HashSet<int>();
            var payloadReads = new HashSet<int>();
            var unwraps = new List<(int Assignment, int Operand)>();
            var possibleViewBranches = new HashSet<int>();
            var assumedViewBranches = new HashSet<int>();
            var bareEntryBranches = new HashSet<int>();
            bool hasDirectoryTuples = false;
            bool validInitializers = incoming[creation] == 1 && (!HasMapInitializers(creation) || AddInitializers(creation, initializers, 32));
            triedDirectoryTuples = hasDirectoryTuples;
            if (!validInitializers ||
                !(declarationId == 0 ? ForwardArgument(captures.Parents.at(creation), creation) : AddBinding(declarationId)) ||
                reads.Count == 0 && iterations.Count == 0 ||
                literals.Count == 0 && (directories.Count == 0 || bareEntries.Count == 0 ||
                    bareEntryBranches.Count == 0 || projections.Count != 0) ||
                !keySources.IsSubsetOf(iterations) ||
                !callArguments.All(argument => UsesSameMap(argument) || directoryArguments.Contains(argument) ||
                    directories.Count == 0 && AssumedDeadViewArm(argument))) return false;
            if (HasUntupledEntries() && (patterns.Count != 0 || writes.Count != 0 ||
                literals.Count != 0 && literals[0].Elements.Length != 2)) return false;
            if (directories.Count != 0 && (iterations.Count == 0 || unwraps.Count == 0) ||
                hasDirectoryTuples && directoryReads.Count == 0) return false;
            if (directorySymbols.Any(symbol => !names[symbol].All(directoryValues.Contains))) return false;
            bindings.UnionWith(directorySymbols);
            TupleMapBareElements.UnionWith(bareEntries);
            TupleMapUnwrapOperands.UnionWith(unwraps.Select(unwrap => unwrap.Operand));
            TupleMapCandidates.Add(new(creation, bindings.ToArray(), reads.ToArray(), writes.ToArray(), iterations.ToArray(),
                initializers.ToArray(), new(patterns.ToArray(), literals.ToArray()), aliases.ToArray(), projections.ToArray(),
                bareEntries.ToArray(), payloadReads.ToArray(), unwraps.ToArray(), assumedViewBranches.ToArray(),
                directories, directoryValues, directoryReads.ToArray(), directoryAssertions.ToArray(),
                literals.Count == 0 ? bareEntryBranches.ToArray() : []));
            return true;

            bool HasUntupledEntries() => bareEntries.Count != 0 || directories.Count != 0;

            bool AddInitializers(int objectId, List<(int Name, int Value)> entries, int budget)
            {
                if (budget == 0) return false;
                var keys = new HashSet<int>();
                foreach (int id in CallbackNodes(c, N(objectId).children))
                {
                    if (incoming[id] != 1 || N(id) is not
                        { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                            children: 0, constant: false } property ||
                        InheritedObjectProperty(property.name, c) || !keys.Add(property.name) ||
                        incoming[property.left] != 1) return false;
                    if (TupleLiteralElements(property.left, c, incoming) is {} elements)
                    {
                        if (literals.Count != 0 && literals[0].Elements.Length != elements.Length) return false;
                        if (includeDirectoryTuples && (DirectoryLiteral(elements[0]) || DirectoryDeclaration(elements[0]) != 0))
                        {
                            hasDirectoryTuples = true;
                            if (elements.Length != 2 || !AddDirectory(elements[0], budget - 1)) return false;
                        }
                        literals.Add((property.left, elements));
                    }
                    else if (DirectoryLiteral(property.left) || DirectoryDeclaration(property.left) != 0)
                    {
                        if (!AddDirectory(property.left, budget - 1)) return false;
                    }
                    else bareEntries.Add(property.left);
                    entries.Add((property.name, property.left));
                }
                return true;
            }

            bool AddDirectory(int id, int budget)
            {
                int origin = id;
                int declaration = DirectoryDeclaration(id);
                if (declaration != 0)
                {
                    var binding = captures.Declarations[declaration];
                    if (binding.Scope == 0 ? !module.Contains(declaration) ||
                        !captures.ModuleBindingPrecedes(declaration, id, incoming, c) :
                        captures.Captured.Contains(binding.Storage.symbol) || !LocalDirectoryPrecedes(declaration, id)) return false;
                    origin = binding.Source.left;
                    if (incoming[origin] != 1) return false;
                    directorySymbols.Add(binding.Storage.symbol);
                }
                directoryValues.Add(id);
                if (directories.ContainsKey(origin)) return true;
                if (origin == creation || !collectingDirectories.Add(origin)) return false;
                var children = new List<(int Name, int Value)>();
                if (!AddInitializers(origin, children, budget)) return false;
                collectingDirectories.Remove(origin);
                directories.Add(origin, children.ToArray());
                return true;
            }

            bool LocalDirectoryPrecedes(int declaration, int id)
            {
                if (!captures.BindingPrecedes(declaration, id, incoming, c)) return false;
                int block = captures.Parents.at(declaration);
                int outer = MlirCapturePlan.IsDeclaratorGroup(block, incoming, c) ? captures.Parents.at(block) : block;
                for (int parent = captures.Parents.at(id); parent != block && parent != outer; parent = captures.Parents.at(parent))
                    if (parent == 0 || N(parent).kind is NodeKind.Function or NodeKind.FunctionValue or
                        NodeKind.ClassField or NodeKind.ClassStatic or NodeKind.ClassValue) return false;
                return true;
            }

            bool AddBinding(int binding)
            {
                if (!captures.Declarations.TryGetValue(binding, out var lexical) ||
                    lexical.IsParameter || lexical.IsVar || lexical.Source is not
                        { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } variable ||
                    declarations[variable.symbol].Count() != 1 ||
                    (lexical.Scope == 0 ? !module.Contains(binding) : captures.Captured.Contains(variable.symbol)))
                    return false;
                return bindings.Add(variable.symbol) && names[variable.symbol].All(Use);
            }

            bool Use(int value)
            {
                int access = captures.Parents.at(value);
                var use = N(access);
                if (access == 0 || incoming[value] != 1 || incoming[access] != 1) return false;
                if (use.kind == NodeKind.ForIn && use.right == value &&
                    captures.SupportsTypedArrayIteration(access, use with { kind = NodeKind.ForOf }, TypeKind.String, c))
                    return iterations.Add(access);
                if (use.kind == NodeKind.Call) return ForwardArgument(access, value);
                if (use.left != value) return false;
                if (use.kind == NodeKind.Variable) return AddBinding(access);
                int key = RecordReadName(use, c);
                bool safeKey = key != 0 ? nullPrototype != 0 || !InheritedObjectProperty(key, c) :
                    use is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    (SafeComputedKey(use.right, nullPrototype != 0) || EnumeratedKey(access, use));
                if (!safeKey) return false;

                int operation = captures.Parents.at(access);
                var parent = N(operation);
                if (parent.left == access && MlirCapturePlan.PlainAssignment(parent, c))
                {
                    if (incoming[operation] != 1 ||
                        N(captures.Parents.at(operation)) is not { kind: NodeKind.Expression } statement ||
                        statement.left != operation) return false;
                    int source = parent.right;
                    if (TupleLiteralElements(source, c, incoming) is not {} elements ||
                        literals.Count != 0 && literals[0].Elements.Length != elements.Length) return false;
                    writes.Add(operation);
                    literals.Add((source, elements));
                    return true;
                }
                if (CanDestructureRecord(operation, access, parent, c, captures, objectPattern: false))
                    patterns.Add(operation);
                else if (!EnumeratedKey(access, use) ||
                    !(parent.kind == NodeKind.Variable ? AddAlias(operation, access) :
                        !HasUntupledEntries() && UseTuple(access)))
                    return false;
                reads.Add(access);
                return true;
            }

            bool AddAlias(int id, int initializer)
            {
                if (incoming[id] != 1 || !captures.Declarations.TryGetValue(id, out var lexical) ||
                    lexical.Scope <= 0 || lexical.IsVar || lexical.IsParameter ||
                    lexical.Source is not { kind: NodeKind.Variable } local ||
                    local.left != initializer || captures.Captured.Contains(local.symbol) ||
                    declarations[local.symbol].Count() != 1 || !names[local.symbol].Any())
                    return false;
                if (!aliases.Add(local.symbol)) return false;
                var references = names[local.symbol];
                if (local.constant)
                    return references.All(read => captures.BindingPrecedes(id, read, incoming, c) && UseTuple(read));
                var targets = references.Where(read => N(captures.Parents.at(read)) is { kind: NodeKind.Assign } assignment &&
                    assignment.left == read).ToArray();
                if (targets.Length != 1 || !FindUnwrap(id, local.symbol, targets[0], out int branch, out int operand))
                    return false;
                unwraps.Add((captures.Parents.at(targets[0]), operand));
                bareEntryBranches.Add(branch);
                foreach (int read in references)
                {
                    int guard = FindViewGuard(read, branch);
                    if (guard != 0) possibleViewBranches.Add(guard);
                }
                return references.All(read => captures.BindingPrecedes(id, read, incoming, c) &&
                    (read == targets[0] || (captures.BindingPrecedes(branch, read, incoming, c) ?
                        UseUnwrapped(read, branch) : UseTuple(read))));
            }

            bool UseUnwrapped(int read, int unwrapBranch)
            {
                if (directories.Count == 0) return AssumedDeadViewArm(read) || UsePayload(read);
                if (FindViewGuard(read, unwrapBranch) != 0) return UsePayload(read);
                return InViewArm(read, out _, N(read).symbol) switch
                {
                    true => UsePayload(read),
                    false => ForwardDirectory(read),
                    null => false
                };
            }

            bool ForwardDirectory(int read)
            {
                int argument = read;
                int parent = captures.Parents.at(argument);
                while (N(parent) is { kind: NodeKind.Assert, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } assertion &&
                    assertion.left == argument && incoming[parent] == 1 &&
                    get_type(assertion.type, c).kind is TypeKind.Shape or TypeKind.Any or TypeKind.Unknown &&
                    is_text(get_token(assertion.token, c).text, "as", c))
                {
                    directoryAssertions.Add(parent);
                    argument = parent;
                    parent = captures.Parents.at(argument);
                }
                return incoming[argument] == 1 && parent != 0 && incoming[parent] == 1 && N(parent).kind == NodeKind.Call &&
                    directoryArguments.Add(argument) && directoryReads.Add(read) && ForwardArgument(parent, argument);
            }

            int FindViewGuard(int read, int unwrapBranch)
            {
                int call = captures.Parents.at(read);
                if (call == 0 || incoming[read] != 1 || incoming[call] != 1) return 0;
                var test = N(call);
                if (test.children != read || !MlirCapturePlan.IsArrayBufferViewTest(test, c) ||
                    incoming[test.left] != 1 || incoming[N(test.left).left] != 1) return 0;
                int guard = captures.Parents.at(call);
                if (guard == 0 || incoming[guard] != 1 ||
                    N(guard) is not { kind: NodeKind.If, third: not 0 } statement || statement.left != call ||
                    !captures.BindingPrecedes(unwrapBranch, read, incoming, c) ||
                    !(stableArrayBuffer ??= ArrayBufferUsesAreIntrinsic())) return 0;
                return guard;
            }

            bool AssumedDeadViewArm(int id)
            {
                if (InViewArm(id, out int guard) != false) return false;
                assumedViewBranches.Add(guard);
                return true;
            }

            bool? InViewArm(int id, out int guard, int symbol = 0)
            {
                guard = 0;
                if (id == 0 || possibleViewBranches.Count == 0) return null;
                for (int parent = captures.Parents.at(id); parent != 0; id = parent, parent = captures.Parents.at(parent))
                {
                    if (incoming[id] != 1 || incoming[parent] != 1 ||
                        N(parent).kind is NodeKind.Function or NodeKind.FunctionValue or NodeKind.ClassValue) return null;
                    if (!possibleViewBranches.Contains(parent)) continue;
                    var branch = N(parent);
                    if (symbol != 0 && N(N(branch.left).children).symbol != symbol) continue;
                    guard = parent;
                    return branch.right == id ? true : branch.third == id ? false : null;
                }
                return null;
            }

            bool FindUnwrap(int declaration, int symbol, int target, out int branchId, out int operand)
            {
                branchId = 0;
                int assignment = captures.Parents.at(target);
                var write = N(assignment);
                operand = write.right;
                if (!MlirCapturePlan.PlainAssignment(write, c) || incoming[assignment] != 1 || incoming[target] != 1)
                    return false;
                while (N(operand) is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, type: not 0 } assertion &&
                    get_type(assertion.type, c).kind is TypeKind.Array or TypeKind.Shape or TypeKind.Any or TypeKind.Unknown &&
                    is_text(get_token(assertion.token, c).text, "as", c))
                {
                    if (incoming[operand] != 1) return false;
                    operand = assertion.left;
                }
                int receiver = N(operand).left;
                if (N(receiver) is not { kind: NodeKind.Name } name || name.symbol != symbol ||
                    TupleIndex(operand, receiver) != 0) return false;

                int expression = assignment;
                int statement = captures.Parents.at(expression);
                while (N(statement) is { kind: NodeKind.Sequence, left: not 0, right: not 0, third: 0,
                    fourth: 0, children: 0 } sequence && sequence.right == expression)
                {
                    if (incoming[statement] != 1) return false;
                    expression = statement;
                    statement = captures.Parents.at(statement);
                }
                if (N(statement) is not { kind: NodeKind.Expression, next: 0 } final ||
                    final.left != expression || incoming[statement] != 1) return false;
                int arm = captures.Parents.at(statement);
                if (N(arm).kind == NodeKind.Block && incoming[arm] == 1)
                    statement = arm;

                branchId = captures.Parents.at(statement);
                var branch = N(branchId);
                if (branch is not { kind: NodeKind.If, name: 0, left: not 0 } ||
                    branch.right != statement || incoming[branchId] != 1) return false;
                var test = N(branch.left);
                if (!IsCertifiedArrayTest(test, c) || incoming[branch.left] != 1 || incoming[test.children] != 1 ||
                    N(test.children) is not { kind: NodeKind.Name } argument || argument.symbol != symbol) return false;
                int block = captures.Parents.at(declaration);
                // A loop must reinitialize the entry each time it tests it.
                if (captures.Parents.at(branchId) != block)
                {
                    if (!MlirCapturePlan.IsDeclaratorGroup(block, incoming, c)) return false;
                    block = captures.Parents.at(block);
                }
                return captures.Parents.at(branchId) == block &&
                    captures.BindingPrecedes(declaration, branchId, incoming, c);
            }

            bool UsePayload(int receiver)
            {
                int id = captures.Parents.at(receiver);
                if (id == 0 || incoming[id] != 1 || incoming[receiver] != 1) return false;
                var use = N(id);
                return (use.kind == NodeKind.Array || use.kind == NodeKind.Call && use.left != receiver ||
                    captures.OwnedArrayUse(receiver, c)) && payloadReads.Add(receiver);
            }

            bool UseTuple(int receiver)
            {
                int id = captures.Parents.at(receiver);
                var use = N(id);
                if (id == 0 || incoming[id] != 1 || incoming[receiver] != 1) return false;
                if (use.children == receiver && IsCertifiedArrayTest(use, c)) return true;
                if (!HasUntupledEntries()) return AddProjection(receiver);
                int symbol = N(receiver).symbol;
                for (int child = receiver, parent = id; parent != 0; child = parent, parent = captures.Parents.at(parent))
                {
                    var branch = N(parent);
                    if (incoming[parent] != 1 || branch.kind is NodeKind.Function or NodeKind.FunctionValue) return false;
                    if (branch.kind != NodeKind.If || branch.left == 0 ||
                        (child != branch.right && child != branch.third)) continue;
                    var test = N(branch.left);
                    if (!IsCertifiedArrayTest(test, c) || incoming[branch.left] != 1 || incoming[test.children] != 1 ||
                        N(test.children) is not { kind: NodeKind.Name } argument || argument.symbol != symbol) continue;
                    if (child == branch.right)
                        return literals.Count == 0 && bareEntryBranches.Contains(parent) || AddProjection(receiver);
                    return directories.Count == 0 && UsePayload(receiver);
                }
                return false;
            }

            bool AddProjection(int receiver)
            {
                int id = captures.Parents.at(receiver);
                if (TupleIndex(id, receiver) is not {} index) return false;
                // A wrapped directory's first item is accessible only through the audited unwrap.
                if (index == 0 && hasDirectoryTuples && !unwraps.Any(unwrap => unwrap.Operand == id)) return false;
                projections.Add((id, index));
                return true;
            }

            int? TupleIndex(int id, int receiver)
            {
                if (incoming[receiver] != 1 || id == 0 || incoming[id] != 1 ||
                    N(id) is not { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } index ||
                    index.left != receiver || incoming[index.right] != 1 ||
                    N(index.right) is not { kind: NodeKind.Number, token: not 0 } key ||
                    !ReadOnlyUse(id, c, captures.Parents, stopAtOuterProperty: true)) return null;
                double value = number(get_token(key.token, c).text, c);
                return value >= 0 && value < int.MaxValue && value == Math.Truncate(value) ? (int)value : null;
            }

            bool ForwardArgument(int call, int argument)
            {
                if (N(call).left == argument) return false;
                directCalls ??= DirectCalls();
                if (!directCalls.TryGetValue(call, out var site)) return false;
                int position = Array.IndexOf(site.Group.Arguments[site.Index], argument);
                if (position < 0) return false;
                int parameter = CallbackNodes(c, site.Group.Function.children).ElementAt(position);
                var formal = N(parameter);
                if (formal.constant || !OrdinaryForwardingParameter(formal) ||
                    !captures.Declarations.TryGetValue(parameter, out var lexical) || !lexical.IsParameter ||
                    declarations[formal.symbol].Count() != 1 || captures.Captured.Contains(formal.symbol)) return false;
                // Validate all callers after discovering aliases, including the recursive call's formal.
                callArguments.UnionWith(site.Group.Arguments.Select(args => args[position]));
                return !bindings.Add(formal.symbol) || names[formal.symbol].All(Use);
            }

            bool UsesSameMap(int argument) => argument != 0 && incoming[argument] == 1 &&
                (argument == creation || N(argument) is { kind: NodeKind.Name } name && bindings.Contains(name.symbol));

            bool EnumeratedKey(int access, Node use)
            {
                if (incoming[use.right] != 1 || N(use.right) is not { kind: NodeKind.Name, symbol: not 0 } key ||
                    declarations[key.symbol].Count() != 1) return false;
                var binding = declarations[key.symbol].Single().Value;
                int loop = binding.Scope;
                var iteration = N(loop);
                if (!binding.Source.constant || iteration.kind != NodeKind.ForIn ||
                    N(iteration.right) is not { kind: NodeKind.Name } receiver ||
                    receiver.symbol != N(use.left).symbol) return false;
                var target = N(iteration.left);
                if (target.kind == NodeKind.Block) target = N(target.children);
                if (target.symbol != key.symbol) return false;
                // This immutable key comes from the same map's own-key snapshot.
                // No accepted use can delete a key or replace the map's prototype.
                for (int child = access; child != 0 && N(child).kind != NodeKind.Function; child = captures.Parents.at(child))
                {
                    if (captures.Parents.at(child) != loop) continue;
                    if (child != iteration.fourth) return false;
                    keySources.Add(loop);
                    return true;
                }
                return false;
            }
        }

        bool ArrayBufferUsesAreIntrinsic()
        {
            foreach (int id in ids)
            {
                var node = N(id);
                int name = node.kind switch
                {
                    NodeKind.BuiltinNamespace => get_token(node.token, c).text,
                    NodeKind.Name when node.symbol == 0 => node.name,
                    _ => 0
                };
                if (name == 0) continue;
                if (is_text(name, "globalThis", c) || is_text(name, "global", c) || is_text(name, "self", c) ||
                    is_text(name, "window", c) || is_text(name, "Reflect", c) || is_text(name, "Function", c)) return false;
                int parent = captures.Parents.at(id);
                var use = N(parent);
                if (is_text(name, "Object", c))
                {
                    var invocation = N(captures.Parents.at(parent));
                    if (use.kind != NodeKind.Property || use.left != id ||
                        invocation.kind != NodeKind.Call || invocation.left != parent ||
                        !(is_text(use.name, "keys", c) || is_text(use.name, "values", c) || is_text(use.name, "entries", c) ||
                          is_text(use.name, "create", c) || is_text(use.name, "assign", c) || is_text(use.name, "hasOwn", c)))
                        return false;
                }
                if (!is_text(name, "ArrayBuffer", c)) continue;
                if (incoming[id] != 1 || parent == 0 || incoming[parent] != 1) return false;
                if (use.kind == NodeKind.Construct && use.left == id) continue;
                if (use.kind == NodeKind.Binary && use.right == id &&
                    is_text(get_token(use.token, c).text, "instanceof", c)) continue;
                var call = N(captures.Parents.at(parent));
                if (use.left != id || call.left != parent || !MlirCapturePlan.IsArrayBufferViewTest(call, c)) return false;
            }
            return true;
        }

        bool ExposesObject(int id)
        {
            var node = N(id);
            if (node.kind is not (NodeKind.Name or NodeKind.BuiltinNamespace)) return false;
            int text = node.kind == NodeKind.Name ? node.name : get_token(node.token, c).text;
            if (is_text(text, "globalThis", c)) return true;
            if (!is_text(text, "Object", c) || node.kind == NodeKind.Name && node.symbol != 0) return false;
            return !nullCreations.Contains(captures.Parents.at(captures.Parents.at(id)));
        }

        Dictionary<int, (RootCallSites Group, int Index)> DirectCalls()
        {
            var calls = new Dictionary<int, (RootCallSites, int)>();
            foreach (var (call, group, index) in MapCallArguments(ClosedFunctions().Values))
                calls.TryAdd(call, (group, index));
            return calls;
        }

        Dictionary<int, RootCallSites> ClosedFunctions()
        {
            if (closedFunctions != null) return closedFunctions;
            var values = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
                .ToLookup(id => N(id).symbol);
            return closedFunctions = FindRootCallSites(c, captures, names, values, incoming)
                .ToDictionary(group => get_symbol(group.Function.symbol, c).function);
        }

        bool SafeComputedKey(int key, bool nullPrototype)
        {
            if (incoming[key] != 1) return false;
            var expression = N(key);
            if (nullPrototype && expression.type != 0 && get_type(expression.type, c).kind == TypeKind.String) return true;
            if (expression.kind == NodeKind.Name)
            {
                if (declarations[expression.symbol].Count() != 1) return false;
                var binding = declarations[expression.symbol].Single().Value;
                if (binding.IsParameter || binding.IsVar || binding.Source is not
                    { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } local) return false;
                if (!SafeKeyValue(N(local.left))) return false;
                // Keep the original initialization and writes. Every possible
                // assigned value must be safe, including writes after a read.
                return local.constant || binding.Scope > 0 && !captures.Captured.Contains(local.symbol) &&
                    names[local.symbol].All(WriteKeepsKeySafe);
            }
            return SafeKeyValue(expression);
        }

        bool WriteKeepsKeySafe(int reference)
        {
            if (incoming[reference] != 1) return false;
            int parent = captures.Parents.at(reference);
            var write = N(parent);
            if (write.left != reference || write.kind != NodeKind.Assign)
                return ReadOnlyUse(reference, c, captures.Parents);
            if (incoming[parent] != 1) return false;
            return MlirCapturePlan.PlainAssignment(write, c) ? SafeKeyValue(N(write.right)) : KeyHasLiteralAffix(write, c);
        }

        bool SafeKeyValue(Node value)
        {
            int name = LiteralKey(value, c);
            return name != 0 ? !InheritedObjectProperty(name, c) : KeyHasLiteralAffix(value, c) ||
                value is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(value.token, c).text, "+", c) &&
                SafePrefixedEnumerationKey(value.left, value.right, c, captures, declarations, names, incoming, ClosedFunctions);
        }
    }

    static int NullPrototypeRecordMapCall(int id, Compiler c, ref int[] incoming)
    {
        Node N(int entry) => entry == 0 ? default : get_node(entry, c);
        var node = N(id);
        while (node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } &&
            get_type(node.type, c).kind is TypeKind.Shape or TypeKind.Any or TypeKind.Unknown &&
            is_text(get_token(node.token, c).text, "as", c))
        {
            incoming ??= RecordIncomingEdges(c);
            if (incoming[id] != 1) return 0;
            id = node.left;
            node = N(id);
        }
        if (!ObjectCreateCall(node, c)) return 0;
        incoming ??= RecordIncomingEdges(c);
        if (incoming[id] != 1 || incoming[node.left] != 1 ||
            incoming[N(node.left).left] != 1 || incoming[node.children] != 1) return 0;
        return N(node.children) is { kind: NodeKind.Null, left: 0, right: 0, third: 0, fourth: 0, children: 0, next: 0 }
            ? id : 0;
    }

    internal static bool KeyHasLiteralAffix(Node expression, Compiler c)
    {
        if (expression is not { left: not 0, right: not 0, third: 0, fourth: 0, children: 0 }) return false;
        int op = get_token(expression.token, c).text;
        if (expression.kind == NodeKind.Binary && is_text(op, "+", c))
            return KeyLiteralHasAffix(get_node(expression.left, c), c) || KeyLiteralHasAffix(get_node(expression.right, c), c);
        return expression.kind == NodeKind.Assign && get_node(expression.left, c).kind == NodeKind.Name &&
            is_text(op, "+=", c) && KeyLiteralHasAffix(get_node(expression.right, c), c);
    }

    static bool KeyLiteralHasAffix(Node node, Compiler c)
    {
        int text = LiteralKey(node, c);
        if (text == 0) return false;
        // Every default Object.prototype name consists of ASCII letters and underscores.
        for (int i = 0; i < text_size(text, c); i++)
            if (text_byte(text, i, c) is not (>= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or (byte)'_'))
                return true;
        return false;
    }

    static int LiteralKey(Node node, Compiler c) =>
        node is { kind: NodeKind.String, token: not 0, left: 0, right: 0, third: 0, fourth: 0, children: 0 }
            ? get_token(node.token, c).text : 0;
}

internal sealed partial class MlirFrontend
{
    void DeclareTupleMapHelpers()
    {
        if (RecordListPatterns != null || captures.PlainClasses.TupleMapReads.Count != 0 ||
            captures.PlainClasses.RecordListIterations.Count != 0)
            module.AppendLine("  func.func private @__tsnet_require_iterable_value(i1)");
    }

    static void BindTupleMapHelpers(Dictionary<string, MlirExternalBinding> bindings) =>
        bindings.Add("__tsnet_require_iterable_value", new("Tsnet.Runtime", "", "Js", "RequireIterableValue"));

    string TupleMapType(MlirPlainClasses.TupleMapLayout layout) =>
        $"!tsnet.{(layout.Ordered ? "clr_ordered_record_map" : "clr_record_map")}<{PlainClassFields(layout.Fields)}>";

    sealed partial class Body
    {
        Value CreateTupleMap(int creation, MlirPlainClasses.TupleMapLayout layout)
        {
            string type = owner.TupleMapType(layout);
            var map = Instruction($"\"tsnet.clr_record_map_new\"() : () -> {type}", type);
            if (owner.captures.PlainClasses.TupleMapInitializers.TryGetValue(creation, out var initializers))
                foreach (var (name, value) in initializers)
                {
                    var key = Literal(name);
                    Value entry;
                    bool directory = layout.Directory != null && owner.captures.PlainClasses.TupleMapDirectoryValues.Contains(value);
                    if (layout.Tag == null) entry = Expression(value);
                    else if (directory || owner.captures.PlainClasses.TupleMapBareElements.Contains(value))
                    {
                        string entryType = owner.PlainClassType(layout.Fields);
                        entry = Instruction($"\"tsnet.clr_record_new\"() : () -> {entryType}", entryType);
                        WriteClrField(entry, directory ? layout.Directory : layout.Fields[0], Expression(value), N(value));
                    }
                    else
                    {
                        entry = Expression(value);
                        WriteClrField(entry, layout.Tag, Boolean(true), N(value));
                    }
                    WriteTupleMapEntry(map, key, entry);
                }
            return map;
        }

        Value TupleMapKeys(Value map) =>
            Instruction($"\"tsnet.clr_record_map_keys\"({map.Name}) : ({map.Type}) -> {StringArrayStorage}", StringArrayStorage);

        Value TupleMapKey(Node access)
        {
            int name = MlirPlainClasses.RecordReadName(access, C);
            return name == 0 ? StringOperandOr(access.right, "undefined") : Literal(name);
        }

        Value ReadTupleMap(Node access)
        {
            var tuple = LookupRecordMap(access, owner.captures.PlainClasses.TupleMaps[N(access.left).symbol].Fields);
            Effect("__tsnet_require_iterable_value", Not(RecordsEqual(tuple, MissingRecord(tuple.Type))));
            return tuple;
        }

        Value LookupRecordMap(Value map, MlirPlainClasses.Field[] layout, Value key)
        {
            string type = owner.PlainClassType(layout);
            return Instruction($"\"tsnet.clr_record_map_read\"({map.Name}, {key.Name}) : ({map.Type}, {key.Type}) -> {type}", type);
        }

        Value LookupRecordMap(Node access, MlirPlainClasses.Field[] layout) =>
            LookupRecordMap(Expression(access.left), layout, TupleMapKey(access));

        Value TestRecordMapMembership(Node call, MlirPlainClasses.Field[] layout)
        {
            int receiver = call.children;
            var record = LookupRecordMap(Expression(receiver), layout,
                StringOperandOr(N(receiver).next, "undefined"));
            return Not(RecordsEqual(record, MissingRecord(record.Type)));
        }

        Value WriteTupleMap(Node assignment)
        {
            var access = N(assignment.left);
            var map = Expression(access.left);
            var key = TupleMapKey(access);
            var tuple = Expression(assignment.right);
            WriteTupleMapEntry(map, key, tuple);
            return tuple;
        }

        void WriteTupleMapEntry(Value map, Value key, Value tuple) =>
            Line($"\"tsnet.clr_record_map_write\"({map.Name}, {key.Name}, {tuple.Name}) : ({map.Type}, {key.Type}, {tuple.Type}) -> ()");
    }
}

internal sealed partial class MlirCapturePlan
{
    void ConfirmTupleViewBranches()
    {
        foreach (var map in PlainClasses.TupleMapCandidates)
        {
            if (map.ViewBranches.Length == 0 && map.Directories.Count == 0) continue;
            if (map.PayloadProducers.Any(id => !PresentTupleMapPayloads.Contains(id)))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A tuple map guard needs present byte arrays.");
            foreach (int branch in map.ViewBranches)
                Confirm(branch, true);
            foreach (int branch in map.BareEntryBranches)
                Confirm(branch, false);
        }

        void Confirm(int branch, bool outcome)
        {
            if (!KnownBranches.TryAdd(branch, outcome) && KnownBranches[branch] != outcome)
                throw new MlirTypedRejectionException("Dynamic code is disabled. A tuple map guard has incompatible outcomes.");
        }
    }
}
