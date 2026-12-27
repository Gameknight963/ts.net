using System.Globalization;
using System.Text;
using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    static bool CallbackArgumentMatches(Node value, int expectedType, Compiler compiler)
    {
        if (value.type == expectedType) return true;
        if (get_type(expectedType, compiler) is not { kind: TypeKind.Any, flags: var flags }) return false;
        if ((flags & TypeFlags.TypedError) != 0) return value.kind == NodeKind.Null;
        return true;
    }

    static bool RecordCallbackSignatureMatchesCall(int callId, int signatureType, Compiler compiler)
    {
        if (get_node(callId, compiler) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call ||
            get_type(signatureType, compiler) is not { kind: TypeKind.CallbackSignature } signature) return false;
        int parameter = signature.fields;
        for (int argument = call.children; argument != 0; argument = get_node(argument, compiler).next)
        {
            var value = get_node(argument, compiler);
            if (parameter == 0 || value.kind == NodeKind.Spread || value.type == 0) return false;
            var expected = get_field(parameter, compiler);
            if (!CallbackArgumentMatches(value, expected.type, compiler)) return false;
            parameter = get_field(parameter, compiler).next;
        }
        return parameter == 0;
    }

    internal const string SelfRecordField = "\"self\"";
    internal const string SelfListField = "\"self_list\"";
    const string NestedListField = "!tsnet.clr_record_list";
    internal const string NestedRecordField = "!tsnet.clr_record";
    internal const string SelfOrderedMapField = "\"self_ordered_map\"";
    internal readonly Dictionary<int, Field[]> RecordResults = [];
    internal readonly Dictionary<int, Field[]> MissingRecords = [];
    internal readonly HashSet<int> RecordComparisons = [];
    internal readonly HashSet<int> RecordScalarShortCircuits = [];
    internal readonly Dictionary<int, Field> OptionalRecordScalarReads = [];
    internal readonly Dictionary<int, Field> OptionalRecordListLengthReads = [];
    internal readonly Dictionary<int, Field[]> GuardedRecordChoices = [];
    internal readonly HashSet<int> OptionalRecordParameters = [];
    internal readonly HashSet<int> DefaultRecordParameters = [];
    internal readonly HashSet<int> RecordArrayTruthReads = [];
    internal readonly HashSet<int> ArrayBitwiseShortCircuits = [];
    internal readonly HashSet<int> RecursiveRecordReads = [];
    internal readonly HashSet<int> NullableRecordBindings = [];
    internal readonly HashSet<int> ImplicitUndefinedRecordResults = [];
    internal readonly HashSet<int> RecordStringLocals = [];
    internal readonly HashSet<int> PrimitiveRecordInputs = [];
    internal readonly Dictionary<int, int> RequiredPrimitiveRecordParameters = [];
    internal readonly Dictionary<int, HashSet<int>> ProvisionalVisitorRecordCaptures = [];
    internal readonly HashSet<int> RecursiveListFields = [];
    internal readonly HashSet<int> RecordListArrayTests = [];
    internal readonly HashSet<int> RecordListSearches = [];
    internal readonly HashSet<int> RecordListIterations = [];
    internal readonly Dictionary<int, Field> RecursiveFieldDeletes = [];
    internal readonly HashSet<int> AbsentOptionalCallbackCalls = [];
    internal readonly HashSet<int> NullableOptionalCallbackCalls = [];

    static int OptionalRecordScalarMember(Node chain, Compiler c, int[] incoming) =>
        chain is { kind: NodeKind.OptionalChain, constant: false, children: not 0, right: 0, third: 0, fourth: 0 } &&
        incoming[chain.children] == 1 &&
        get_node(chain.children, c) is { kind: NodeKind.ChainProperty, constant: true, name: not 0,
            left: 0, right: 0, third: 0, children: 0, next: 0 } step ? step.name : 0;

    static int OptionalRecordListLengthMember(Node chain, Compiler c, int[] incoming)
    {
        if (chain is not { kind: NodeKind.OptionalChain, constant: false, children: not 0,
                right: 0, third: 0, fourth: 0 } || incoming[chain.children] != 1)
            return 0;
        var first = get_node(chain.children, c);
        if (first is not { kind: NodeKind.ChainProperty, constant: true, name: not 0,
                left: 0, right: 0, third: 0, children: 0, next: not 0 } ||
            first.fourth != 0 && get_node(first.fourth, c).kind != NodeKind.Undefined ||
            incoming[first.next] != 1)
            return 0;
        var second = get_node(first.next, c);
        return second is { kind: NodeKind.ChainProperty, constant: true,
                left: 0, right: 0, third: 0, children: 0, next: 0 } &&
            (second.fourth == 0 || get_node(second.fourth, c).kind == NodeKind.Undefined) &&
            is_text(second.name, "length", c) ? first.name : 0;
    }

    static bool OwnRecordScalar(Field field) => field is
        { Optional: false, OwnKeyFlag: 0, Nested: null, ArraySlot: 0, MethodSymbol: 0, StoredClosure: 0,
            Storage: "f64" or "!tsnet.number" or "i1" or "!tsnet.optional_boolean" or
                "!tsnet.string" or "!tsnet.optional_string" };

    internal static int RecordReadName(Node node, Compiler c)
    {
        if (node is not { left: not 0, third: 0, fourth: 0, children: 0 }) return 0;
        if (node is { kind: NodeKind.Property, right: 0 }) return node.name;
        if (node.kind != NodeKind.Index || node.right == 0) return 0;
        var key = get_node(node.right, c);
        return key is { kind: NodeKind.String, left: 0, right: 0, third: 0, fourth: 0, children: 0 }
            ? get_token(key.token, c).text : 0;
    }

    static bool RecordAsAssertion(Node node, Compiler c, bool list = false)
    {
        if (node is not { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0,
                children: 0, constant: false, type: not 0 } ||
            !is_text(get_token(node.token, c).text, "as", c)) return false;
        var type = get_type(node.type, c);
        // List callers audit the original elements and every consumer of the assertion.
        return list ? type is { kind: TypeKind.Array, element: not 0 } &&
            get_type(type.element, c).kind is TypeKind.Shape or TypeKind.Any : type.kind == TypeKind.Shape;
    }

    // The assertion identifies a candidate receiver. Its layout and presence still need proof.
    internal static int RecordReceiverNameNode(int receiver, int[] incoming, Compiler c)
    {
        if (receiver == 0 || incoming[receiver] != 1) return 0;
        var node = get_node(receiver, c);
        if (node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } &&
            get_type(node.type, c).kind == TypeKind.Shape && is_text(get_token(node.token, c).text, "as", c))
        {
            receiver = node.left;
            if (incoming[receiver] != 1) return 0;
            node = get_node(receiver, c);
        }
        return node.kind == NodeKind.Name ? receiver : 0;
    }

    internal static bool RecordDefaultArgumentMissing(int id, Compiler c) =>
        id == 0 || get_node(id, c) is { kind: NodeKind.Undefined, right: 0, third: 0, fourth: 0, children: 0 };

    static (int Condition, bool PresentOnTrue) RecordPresenceTest(int reference, Compiler c, Vector<int> parents)
    {
        int parent = parents.at(reference);
        var use = get_node(parent, c);
        bool negated = use is { kind: NodeKind.Unary, right: 0, third: 0, fourth: 0, children: 0 } &&
            use.left == reference && is_text(get_token(use.token, c).text, "!", c);
        int condition = negated ? parent : reference;
        var branch = get_node(parents.at(condition), c);
        return branch.kind is NodeKind.If or NodeKind.Conditional && branch.left == condition
            ? (condition, !negated) : default;
    }

    static bool IsIfAssignment(int assignment, Compiler c, Vector<int> parents, int[] incoming)
    {
        int condition = assignment;
        for (int parent = parents.at(condition); parent != 0 && incoming[parent] == 1; parent = parents.at(condition))
        {
            var test = get_node(parent, c);
            if (test.kind == NodeKind.If) return test.left == condition;
            if (!MlirCapturePlan.Conjunction(test, c) || test.right != condition ||
                incoming[test.left] != 1 || incoming[test.right] != 1) return false;
            condition = parent;
        }
        return false;
    }

    sealed class OptionalRecordParameter(int body)
    {
        internal readonly int Body = body;
        internal bool MayBeMissing;
        internal bool HasSuppliedValue;
        internal readonly HashSet<int> Rebindings = [];
        internal readonly HashSet<int> GuardReferences = [];
        internal readonly HashSet<int> DefaultedArguments = [];
        internal readonly Dictionary<int, bool> PresenceTests = [];
    }

    sealed class RecordBinding(MlirLexicalBinding lexical = null, int result = 0, RecordList list = null,
        OptionalRecordParameter optional = null, bool allReturnsPresent = false, bool hasDefault = false,
        bool recursiveListElements = false, bool nestedRecord = false, int recordType = 0)
    {
        internal readonly MlirLexicalBinding Lexical = lexical;
        internal readonly int Result = result;
        internal readonly RecordList List = list;
        internal readonly OptionalRecordParameter Optional = optional;
        internal readonly bool AllReturnsPresent = allReturnsPresent;
        internal readonly bool HasDefault = hasDefault;
        internal readonly bool RecursiveListElements = recursiveListElements;
        internal readonly bool NestedRecord = nestedRecord;
        internal readonly int RecordType = recordType;
        internal readonly List<RecordBinding> Connected = [];
        internal readonly List<RecordBinding> ValueInputs = [];
        internal readonly Dictionary<int, Field[]> Literals = list?.Records ?? [];
        internal readonly List<int> Reads = [];
        internal readonly List<int> OptionalScalarReads = [];
        internal readonly List<int> OptionalListLengthReads = [];
        internal readonly List<int> ReceiverAssertions = [];
        internal readonly List<int> Assignments = [];
        internal readonly Dictionary<int, int[]> ComputedAssignments = [];
        internal readonly Dictionary<int, int[]> ComputedReads = [];
        internal readonly List<int> Deletes = [];
        internal readonly List<int> Patterns = [];
        internal readonly List<int> ScalarShortCircuits = [];
        internal readonly List<int> GuardedChoices = [];
        internal readonly HashSet<int> Missing = [];
        internal readonly HashSet<int> Comparisons = [];
        internal readonly HashSet<int> Rebindings = [];
        internal bool HasMissingInput;
        internal bool HasNullInput;
        internal bool HasUntrackedMissingInput;
        internal bool HasImplicitUndefinedReturn;
        internal bool MayReceiveMissingRecord;
        internal bool StoredInTuple;
        internal bool HasDeletionHint;
        internal bool Unsupported;
        internal bool HasOtherValueInput;
    }

    sealed record RecursiveListUse(int Field, int Assertion, RecordBinding Owner, RecordBinding Elements, bool ArrayTest);
    sealed record RecordFieldListResult(RecordBinding Output, Dictionary<int, bool> Bindings,
        HashSet<int> Returns, List<int> Indices, List<int> Lengths, RecordPredicate Filter = null)
    {
        internal readonly Dictionary<int, RecordPredicate> Predicates = [];
    }
    sealed record LinkedRecordUses(Dictionary<int, Field> Reads, Dictionary<int, Field[]> ComparisonOperands,
        List<int> Assertions, Dictionary<int, (Field[] Fields, bool Self)> Selections,
        List<(int Comparison, int Missing)> MissingComparisons);
    readonly record struct MappedListOverride(int Name, int Initializer);
    sealed record MappedListHolder(RecordBinding Owner, RecordBinding Source, int Spread, int Field, int Value,
        MappedListOverride[] Overrides);
    sealed record RecordSpread(RecordBinding Owner, RecordBinding Source, int SourceExpression);

    internal static int SoleReturn(Node function, Compiler c)
    {
        if (function.left == 0) return 0;
        var body = get_node(function.left, c);
        var first = body.kind == NodeKind.Block && body.children != 0 ? get_node(body.children, c) : body;
        return first.kind == NodeKind.Return && first.next == 0 ? first.left : 0;
    }

    internal static int[] RecordReturnExpressions(Node function, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> returns, int[] incoming) =>
        RecordReturnExpressions(function, c, captures, returns, incoming, out _, allowImplicitUndefined: false);

    static int[] RecordReturnExpressions(Node function, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> returns, int[] incoming, out bool implicitUndefined, bool allowImplicitUndefined = true)
    {
        implicitUndefined = false;
        int single = SoleReturn(function, c);
        if (single != 0) return [single];
        implicitUndefined = !AlwaysReturnsOrThrows(function.left, c);
        if (implicitUndefined && !allowImplicitUndefined) return [];
        int owner = get_symbol(function.symbol, c).function;
        var expressions = new List<int>();
        foreach (int statement in returns[owner])
        {
            if (captures.InDeadClosedShapeBranch(statement, c, incoming)) continue;
            var node = get_node(statement, c);
            if (incoming[statement] != 1) return [];
            for (int parent = captures.Parents.at(statement); parent != owner; parent = captures.Parents.at(parent))
                if (parent == 0 || get_node(parent, c).kind == NodeKind.Try) return [];
            if (node.left != 0) expressions.Add(node.left);
            else if (allowImplicitUndefined) implicitUndefined = true;
            else return [];
        }
        return expressions.ToArray();
    }

    internal void SelectRecordArguments(Compiler c, MlirCapturePlan captures)
    {
        // This marker is only used while matching literal properties against a proved layout.
        const string missingField = "";
        const string emptyObjectInitializer = "empty object";
        const string primitiveField = MlirCapturePlan.PrimitiveValueStorage;
        var provisionalCallbackTargets = new HashSet<int>();
        Node N(int id) => get_node(id, c);
        void AddRecordLiteral(int literal, Field[] layout)
        {
            if (!RecordLiterals.TryAdd(literal, layout) && !SameFieldLayout(RecordLiterals[literal], layout))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A shared object literal has incompatible row layouts.");
        }
        bool Shape(Node node) => node.type != 0 && get_type(node.type, c).kind == TypeKind.Shape;
        bool CouldBeRecord(Node node) => node.type != 0 && get_type(node.type, c).kind is TypeKind.Shape or TypeKind.Any or TypeKind.RecordUnion;
        IEnumerable<int> Nodes(int first)
        {
            for (int id = first; id != 0; id = N(id).next) yield return id;
        }
        var flatModule = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var optionalListAtReads = literalLists.SelectMany(list => list.AtReads ?? [])
            .Where(id => N(id).kind == NodeKind.OptionalChain).ToHashSet();
        var rowOwners = literalLists.Where(list => list.Owner != null).Select(list => list.Symbol).ToHashSet();
        var rowResults = new HashSet<int>();
        foreach (var list in literalLists)
        {
            if (list.Owner?.Result is not {} result) continue;
            rowOwners.UnionWith(result.Bindings.Keys);
            rowResults.Add(result.Function);
        }
        var bindings = new Dictionary<int, RecordBinding>();
        var mutableLocals = new Dictionary<int, int>();
        var capturedConstLocals = new Dictionary<int, int>();
        var declarations = captures.Declarations.ToLookup(d => d.Value.Storage.symbol);
        var projectedRecordNames = declarations.SelectMany(group => group)
            .Where(entry => entry.Value.Scope > 0 && CouldBeRecord(entry.Value.Storage))
            .Select(entry => LinkedPropertyRead(entry.Value.Source.left))
            .Where(read => read != 0).Select(read => RecordReadName(N(read), c)).ToHashSet();
        foreach (int index in literalLists.SelectMany(list => list.Indices))
        {
            var read = N(captures.Parents.at(index));
            int name = RecordReadName(read, c);
            if (read.left == index && name != 0 && CouldBeRecord(read))
                projectedRecordNames.Add(name);
        }
        foreach (int spreadId in Enumerable.Range(1, c.node_store.count()))
        {
            var spread = N(spreadId);
            int parent = captures.Parents.at(spreadId);
            if (spread is not { kind: NodeKind.Spread, left: not 0 } || parent == 0 ||
                N(parent).kind != NodeKind.Object ||
                N(spread.left) is not { kind: NodeKind.Property } property ||
                RecordReadName(property, c) == 0 || !CouldBeRecord(property)) continue;
            projectedRecordNames.Add(RecordReadName(property, c));
        }
        HashSet<int> nestedRecordNames = null;
        foreach (var group in declarations)
        {
            if (group.Count() != 1) continue;
            var (id, source) = group.Single();
            var node = source.Source;
            bool mutableLocal = !source.IsParameter && !node.constant && source.Scope > 0;
            bool capturedConstLocal = !source.IsParameter && node.constant && source.Scope > 0 &&
                captures.Captured.Contains(node.symbol);
            if (!CouldBeRecord(source.Storage) || node.kind != NodeKind.Variable || captures.RegExpBindings.Contains(node.symbol) ||
                captures.OmittedParameters.Contains(node.symbol) || captures.EmptyOptionParameters.Contains(node.symbol) ||
                captures.EmptyOptionLocals.Contains(node.symbol) ||
                captures.TypedArrayBindings.ContainsKey(node.symbol) || captures.ByteRecordBindings.Contains(node.symbol) ||
                captures.TypedCallbackBindings.ContainsKey(node.symbol) || rowOwners.Contains(node.symbol) ||
                source.Scope == 0 && !flatModule.Contains(id) ||
                source.Scope != 0 && captures.Captured.Contains(node.symbol) &&
                    !(source.IsParameter && !node.constant && (captures.CapturedOnlyByLocalArrows(node.symbol) ||
                        captures.ScheduledRecordCaptureCandidates.Contains(node.symbol) ||
                        captures.ReturnedClosureRecordCaptureCandidates.Contains(node.symbol)) ||
                        mutableLocal || capturedConstLocal) ||
                Instances.ContainsKey(node.symbol) || LocalInstances.ContainsKey(node.symbol) ||
                LocalRecordChoices.ContainsKey(node.symbol))
                continue;

            bool optional = source.IsParameter && OptionalRecordCandidate(node, c);
            bool hasDefault = source.IsParameter && OrdinaryDefaultParameter(node) && DefaultRecordInitializer(node.left);
            bool parameterPattern = source.IsParameter && RecordPatternParameter(node, c);
            if (source.IsParameter
                ? !parameterPattern && !optional && !hasDefault && (!OrdinaryForwardingParameter(node) || node.constant)
                : source.IsVar || !node.constant && !mutableLocal && (source.Scope <= 0 || N(node.left).kind != NodeKind.Index) ||
                    node.fourth != 0 || node.left == 0 ||
                    N(node.left).kind is not (NodeKind.Object or NodeKind.Name or NodeKind.Call or NodeKind.Conditional or NodeKind.Index) &&
                    !optionalListAtReads.Contains(node.left) &&
                    !(mutableLocal && N(node.left).kind is (NodeKind.Property or NodeKind.Assert)) &&
                    !(mutableLocal && MlirCapturePlan.IsExplicitUndefined(node.left, c)) &&
                    !ExposedClosureRecordReads.ContainsKey(node.left) &&
                    !(node.constant && source.Scope > 0 && CanProjectRecord(node.left, source.Storage))) continue;
            var binding = new RecordBinding(source, optional: optional ? new(N(ReturnOwner(id)).left) : null,
                hasDefault: hasDefault);
            if (parameterPattern) binding.Patterns.Add(node.right);
            bindings.Add(node.symbol, binding);
            if (mutableLocal) mutableLocals.Add(node.symbol, id);
            if (capturedConstLocal) capturedConstLocals.Add(node.symbol, id);
        }
        bool CanProjectRecord(int input, Node storage)
        {
            int read = LinkedPropertyRead(input, allowIndexedReceiver: true);
            if (read == 0) return false;
            if (Shape(storage)) return true;
            return NestedRecordNames().Contains(RecordReadName(N(read), c));
        }
        HashSet<int> NestedRecordNames() => nestedRecordNames ??= Enumerable.Range(1, c.node_store.count()).Where(id =>
            N(id) is { kind: NodeKind.Property, left: not 0 } member &&
            projectedRecordNames.Contains(member.name) && IsDistinctRecordInitializer(id, N(member.left)))
            .Select(id => N(id).name).ToHashSet();

        bool DistinctRecordValue(Node value, int name) =>
            value.kind == NodeKind.Object && CouldBeRecord(value) ||
            Shape(value) && field(value.type, name, c) == 0;

        bool IsDistinctRecordInitializer(int property, Node value)
        {
            var member = N(property);
            if (!DistinctRecordValue(value, member.name)) return false;
            int ownerId = captures.Parents.at(property);
            if (ownerId == 0 || N(ownerId) is not { kind: NodeKind.Object } owner) return false;
            // A narrowed self-link producer can be missing its optional link.
            return value.kind == NodeKind.Object || Nodes(owner.children).All(id =>
                N(id).kind != NodeKind.Property || field(value.type, N(id).name, c) == 0);
        }

        bool DefaultRecordInitializer(int id) => N(id) is { kind: NodeKind.Object } ||
            N(id) is { kind: NodeKind.Name } name && captures.Bindings.TryGetValue(name.symbol, out var binding) &&
            binding is { Scope: 0, IsVar: false, IsParameter: false, Source: { constant: true, left: not 0 } source } &&
            N(source.left).kind == NodeKind.Object;
        if (bindings.Count == 0 && ClosureRecordSnapshots.Count == 0 && captures.RootFunctions.Count == 0 && captures.ModuleArrows.Count == 0 && captures.ImmediateArrows.Count == 0 &&
            literalLists.Count == 0 && TupleMapCandidates.Count == 0) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        bool canDestructureArrays = captures.OwnedIntegerConstructions.Count != 0 || captures.OwnedArrayViews.Count != 0;
        var functionReturns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(ReturnOwner);
        var names = ids.Where(id => N(id).kind == NodeKind.Name && !captures.IsOmittedStackCaptureRead(id) &&
            !ConstructorRoutingNames.Contains(id))
            .ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = RecordIncomingEdges(c);
        var recordCopyInputs = captures.RecordCopyCalls.Where(entry => !captures.InDeadBranch(entry.Key, c, incoming))
            .SelectMany(entry => entry.Value.Inputs.Where(entry.Value.IsRecordInput)).ToHashSet();
        var byteRecordFieldInitializers = captures.ByteRecordFields.Values.SelectMany(field => field.Values).ToHashSet();
        var tupleInputs = TupleMapCandidates.SelectMany(map => map.Values.Returns)
            .SelectMany(tuple => tuple.Elements).Where(id => N(id).kind == NodeKind.Name).ToHashSet();
        var tupleRecords = new Dictionary<int, RecordBinding>();
        var tupleRecordAliases = new Dictionary<int, int>();
        var tupleRecordProjections = new Dictionary<int, RecordBinding>();
        var visitorReaders = new Dictionary<int, HashSet<int>>();
        var visitorHelpersByBody = captures.ProvisionalVisitorHelpers.Values
            .ToDictionary(helper => get_symbol(helper.Arrow.Sites.Function.symbol, c).function);
        foreach (var (symbol, declaration) in capturedConstLocals)
        {
            bool returnedRecordClosure = captures.ReturnedClosureRecordCaptures.Values.Contains(symbol);
            if (!captures.CapturedOnlyByLocalArrows(symbol) && !returnedRecordClosure)
            {
                if (InlineVisitorReaders(symbol, declaration) is not {} readers)
                {
                    bindings.Remove(symbol);
                    continue;
                }
                visitorReaders.Add(symbol, readers);
            }
            if (!returnedRecordClosure && !names[symbol].All(read => ReadAfterDeclaration(declaration, read)))
            {
                visitorReaders.Remove(symbol);
                bindings.Remove(symbol);
            }
        }
        foreach (var (symbol, binding) in bindings)
        {
            if (mutableLocals.TryGetValue(symbol, out int declaration))
            {
                if (captures.Captured.Contains(symbol) && !captures.CanBorrowCapturedReference(symbol))
                {
                    if (InlineVisitorReaders(symbol, declaration) is {} readers) visitorReaders.Add(symbol, readers);
                    else binding.Unsupported = true;
                }
                if (!names[symbol].All(read => ReadAfterDeclaration(declaration, read))) binding.Unsupported = true;
            }
            if (binding.Lexical.IsParameter && captures.Captured.Contains(symbol) &&
                !names[symbol].All(read => ReadOnlyUse(read, c, captures.Parents, stopAtOuterProperty: true)))
                binding.Unsupported = true;
        }
        bool ReadAfterDeclaration(int declaration, int read) =>
            captures.BindingPrecedes(declaration, read, incoming, c) ||
            ReturnOwner(read) is > 0 and int reader && captures.IsLocalArrowReader(N(read).symbol, N(reader).symbol) ||
            (visitorReaders.TryGetValue(N(read).symbol, out var readers) && readers.Contains(ReturnOwner(read)));

        bool IsMutableRecordLocal(RecordBinding binding) => binding.Lexical is
            { IsParameter: false, Scope: > 0, Source.constant: false };
        HashSet<int> InlineVisitorReaders(int symbol, int declaration)
        {
            int owner = ReturnOwner(declaration);
            if (owner == 0) return null;
            var readers = new HashSet<int>();
            foreach (int function in names[symbol].Select(ReturnOwner).Where(reader => reader != owner).Distinct())
            {
                if (visitorHelpersByBody.TryGetValue(function, out var helper) &&
                    helper.Arrow.Captures.Any(capture => capture.symbol == symbol))
                {
                    readers.Add(function);
                    readers.UnionWith(helper.Callers);
                    continue;
                }
                int creation = captures.InlineVisitorCreation(function, owner, c, incoming);
                if (creation == 0 || !captures.BindingPrecedes(declaration, creation, incoming, c)) return null;
                readers.Add(function);
            }
            return readers.Count == 0 ? null : readers;
        }
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var hasDefinedNumber = DefinedRecordNumbers(c, captures, names, declarations, incoming, hasEval: false);
        var consumed = new HashSet<int>();
        consumed.UnionWith(ClosureRecordSnapshots.Keys);
        var listAliasInputs = new HashSet<int>();
        var linkedReceivers = new HashSet<int>();
        var linkedInputs = new Dictionary<int, int>();
        var suppliedParameters = new HashSet<int>();
        var borrowedConstructorLayouts = new Dictionary<RecordBinding, (Field[] Layout, int[] Arguments)>();
        var directRecordParameters = new HashSet<RecordBinding>();
        var directRecordResults = new HashSet<RecordBinding>();
        var results = new Dictionary<int, RecordBinding>();
        var resultCalls = new Dictionary<int, RecordBinding>();
        var returned = new List<(RecordBinding Binding, int Expression)>();
        var elementOrigins = new Dictionary<int, RecordBinding>();
        var listOrigins = new List<RecordBinding>();
        var pendingStoredListFields = new HashSet<(int Receiver, int Field)>();
        var listFieldInitializers = new Dictionary<int, (RecordBinding Source, RecordBinding Owner)>();
        var returnedSelfListInitializers = new HashSet<int>();
        var initializerNames = new HashSet<int>();
        var possibleInitializedFields = new Dictionary<(RecordBinding Owner, int Name), RecordBinding>();
        var initializedFields = new Dictionary<(RecordBinding Owner, int Name), RecordBinding>();
        var recursiveElements = new Dictionary<RecordBinding, RecordBinding>();
        var recursiveLiterals = new Dictionary<int, RecordBinding>();
        var nestedElements = new Dictionary<(RecordBinding Owner, int Name), RecordBinding>();
        var nestedRecords = new Dictionary<(RecordBinding Owner, int Name), RecordBinding>();
        var nestedRecordWrites = new Dictionary<int, RecordBinding>();
        var pendingRecordReads = new List<(RecordBinding Owner, int Read, RecordBinding Destination)>();
        var recordReads = new HashSet<int>();
        var selfListProjections = new HashSet<(RecordBinding Owner, int Name)>();
        var nestedNames = new HashSet<int>();
        var emptyListFields = new List<(RecordBinding Owner, Field Field)>();
        var pendingListFields = new Queue<(RecordBinding Owner, Field Field, int Budget)>();
        var nestedListWrites = new HashSet<int>();
        var distinctNestedListInitializers = new HashSet<int>();
        var distinctNestedListFields = new HashSet<(RecordBinding Owner, int Name)>();
        var sourceListWrites = new Dictionary<int, (RecordBinding Source, RecordBinding Owner)>();
        var nestedListOwners = new Dictionary<int, RecordBinding>();
        var listLiteralFields = new Dictionary<int, (RecordBinding Owner, int Name)>();
        var nestedFields = new Dictionary<RecordBinding, Dictionary<int, RecordBinding>>();
        var nestedRecordFields = new Dictionary<RecordBinding, Dictionary<int, RecordBinding>>();
        var recursiveUses = new Dictionary<int, RecursiveListUse>();
        var listFieldArguments = new List<(int Read, RecordBinding Source, RecordBinding Owner)>();
        var fieldMaps = new Dictionary<int, RecordFieldListResult>();
        var fieldFilters = new Dictionary<int, RecordFieldListResult>();
        var fieldPredicates = new Dictionary<int, RecordPredicate>();
        var mappedListFields = new Dictionary<int, RecordBinding>();
        var mappedListHolders = new Dictionary<int, MappedListHolder>();
        var recordSpreads = new Dictionary<int, RecordSpread>();
        var indexedSpreadInputs = new Dictionary<RecordBinding, List<RecordBinding>>();
        var untrackedSpreadInputs = new HashSet<RecordBinding>();
        var recursiveSearches = new HashSet<int>();
        var recursiveFieldNames = new HashSet<int>();
        var recursiveListReceiverLinks = new HashSet<int>();
        var iterationBindings = new HashSet<int>();
        int ReturnOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = captures.Parents.at(id);
            return id;
        }

        int[] RecordReturns(Node function) => RecordReturnExpressions(function, c, captures, functionReturns, incoming);

        var originsByLiteral = literalLists.GroupBy(list => list.Literal).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => new RecordBinding(list: group.First()));
        foreach (var list in literalLists)
        {
            var origin = originsByLiteral.GetValueOrDefault(list.Literal) ?? new RecordBinding(list: list);
            listOrigins.Add(origin);
            if (list.Flow is { FieldInitializers.Count: > 0 } initializers)
                foreach (int initializer in initializers.FieldInitializers)
                {
                    if (originsByLiteral.TryGetValue(initializer, out var exactOrigin))
                        listFieldInitializers[initializer] = (exactOrigin, null);
                    else if (!listFieldInitializers.TryAdd(initializer, (origin, null)))
                    {
                        listFieldInitializers[initializer].Source.Unsupported = true;
                        origin.Unsupported = true;
                    }
                    initializerNames.Add(N(captures.Parents.at(initializer)).name);
                }
            if (list.Flow is { FieldStores.Count: > 0 } flow)
                foreach (int store in flow.FieldStores)
                {
                    var member = N(N(store).left);
                    if (N(member.left) is { kind: NodeKind.Name, symbol: not 0 } receiver)
                        pendingStoredListFields.Add((receiver.symbol, member.name));
                }
            foreach (int index in list.Indices) AddElementOrigin(index, origin);
            foreach (int call in list.AtReads ?? []) AddElementOrigin(call, origin);
            foreach (int loop in list.Iterations ?? [])
            {
                if (IterationBinding(loop, N(loop)) is not {} iteration)
                {
                    origin.Unsupported = true;
                    continue;
                }
                int symbol = iteration.Storage.symbol;
                if (!bindings.TryGetValue(symbol, out var element))
                    bindings.Add(symbol, element = new(iteration));
                iterationBindings.Add(symbol);
                Connect(origin, element);
            }
        }

        RecordBinding Origin(int id)
        {
            var node = N(id);
            return node.kind switch
            {
                NodeKind.Name => bindings.GetValueOrDefault(node.symbol),
                NodeKind.Index => tupleRecordProjections.GetValueOrDefault(id) ?? elementOrigins.GetValueOrDefault(id),
                NodeKind.Call or NodeKind.OptionalChain when elementOrigins.TryGetValue(id, out var origin) => origin,
                NodeKind.Property when ExposedClosureRecordReads.TryGetValue(id, out int source) =>
                    bindings.GetValueOrDefault(source),
                _ => resultCalls.GetValueOrDefault(id)
            };
        }

        void Connect(RecordBinding first, RecordBinding second)
        {
            if (first == second) return;
            first.Connected.Add(second);
            second.Connected.Add(first);
        }

        void AddElementOrigin(int expression, RecordBinding origin)
        {
            if (!elementOrigins.TryGetValue(expression, out var previous))
            {
                elementOrigins.Add(expression, origin);
                return;
            }
            var previousLayout = previous.List?.Records.Values.FirstOrDefault();
            var currentLayout = origin.List?.Records.Values.FirstOrDefault();
            if (previous.List?.Literal == origin.List?.Literal && previousLayout != null && currentLayout != null &&
                SameFieldLayout(previousLayout, currentLayout))
                Connect(previous, origin);
            else
            {
                previous.Unsupported = true;
                origin.Unsupported = true;
            }
        }

        RecordBinding RecursiveElements(RecordBinding owner)
        {
            if (!recursiveElements.TryGetValue(owner, out var elements))
            {
                recursiveElements.Add(owner, elements = new(recursiveListElements: true,
                    recordType: owner.RecordType != 0 ? owner.RecordType : owner.Lexical?.Storage.type ?? 0));
                Connect(owner, elements);
            }
            return elements;
        }

        RecordBinding ListFieldElements(RecordBinding owner, int reference, bool knownChild = false)
        {
            var member = N(reference);
            var key = (owner, member.name);
            if (!knownChild && !HasDistinctElements(reference, member))
            {
                if (initializerNames.Contains(member.name))
                {
                    // Leave the owner and its rows separate until we know which
                    // literal, if any, initializes this field.
                    nestedNames.Add(member.name);
                    if (!possibleInitializedFields.TryGetValue(key, out var candidate))
                        possibleInitializedFields.Add(key, candidate = new(recursiveListElements: true,
                            recordType: member.type != 0 && get_type(member.type, c) is { kind: TypeKind.Array, element: not 0 } candidateArray
                                ? candidateArray.element : 0));
                    return candidate;
                }
                selfListProjections.Add(key);
                return RecursiveElements(owner);
            }
            nestedNames.Add(member.name);
            if (!nestedElements.TryGetValue(key, out var elements))
                nestedElements.Add(key, elements = new(recursiveListElements: true,
                    recordType: member.type != 0 && get_type(member.type, c) is { kind: TypeKind.Array, element: not 0 } elementArray
                        ? elementArray.element : 0));
            return elements;

            bool HasDistinctElements(int reference, Node member)
            {
                if (HasClassListField(reference)) return true;
                var type = member.type == 0 ? default : get_type(member.type, c);
                if (type is { kind: TypeKind.Array, element: not 0 })
                {
                    // Treat the matching store as a candidate. ConnectSourceListWrites
                    // checks its actual owner and joins the layouts before code is emitted.
                    return IsDistinctRecordType(type.element) ||
                        get_type(type.element, c).kind == TypeKind.Any &&
                        N(member.left) is { kind: NodeKind.Name, symbol: not 0 } receiver &&
                        pendingStoredListFields.Contains((receiver.symbol, member.name));
                }
                // The frontend can erase a possibly absent array's element type.
                // A producer at push can still identify a candidate element layout.
                int method = captures.Parents.at(reference);
                int call = captures.Parents.at(method);
                return N(method) is { kind: NodeKind.Property } target && target.left == reference &&
                    is_text(target.name, "push", c) && N(call) is { kind: NodeKind.Call, children: not 0 } invocation &&
                    invocation.left == method && Nodes(invocation.children).All(item => IsDistinctRecordType(N(item).type));
            }

            int OwnerRecordType()
            {
                if (owner.RecordType != 0 && get_type(owner.RecordType, c).kind is TypeKind.Shape or TypeKind.RecordUnion)
                    return owner.RecordType;
                int lexicalType = owner.Lexical?.Storage.type ?? 0;
                if (lexicalType != 0 && get_type(lexicalType, c).kind is TypeKind.Shape or TypeKind.RecordUnion)
                    return lexicalType;
                if (owner.List is { } sourceList && N(sourceList.Literal).type != 0 &&
                    get_type(N(sourceList.Literal).type, c) is { kind: TypeKind.Array, element: not 0 } sourceArray &&
                    get_type(sourceArray.element, c).kind is TypeKind.Shape or TypeKind.RecordUnion)
                    return sourceArray.element;
                return 0;
            }

            bool IsDistinctRecordType(int type)
            {
                if (type == 0 || get_type(type, c).kind is not (TypeKind.Shape or TypeKind.RecordUnion)) return false;
                int ownerType = OwnerRecordType();
                // Equal row and owner types are recursive self-lists. A distinct type
                // needs its own nested-list layout, even when it has the same field name.
                if (ownerType != 0) return type != ownerType;
                // Unions have no single concrete field layout. Without an owner type proof,
                // leave them on the fallback path instead of guessing from a shared name.
                return get_type(type, c).kind == TypeKind.Shape && field(type, member.name, c) == 0;
            }
        }

        var arrayCheckedFields = new HashSet<(int Receiver, int Name)>();
        foreach (int id in ids)
        {
            var test = N(id);
            if (IsCertifiedArrayTest(test, c) &&
                N(ListField(test.children)) is { kind: NodeKind.Property, right: 0 } property &&
                N(property.left) is { kind: NodeKind.Name } receiver)
                arrayCheckedFields.Add((receiver.symbol, property.name));
        }

        var recursiveAliases = new Dictionary<int, (int Field, RecordBinding Owner, int[] Reads)>();
        foreach (var group in declarations)
        {
            if (group.Count() != 1) continue;
            var (declaration, lexical) = group.Single();
            var variable = lexical.Source;
            if (lexical is not { IsParameter: false, IsVar: false, Scope: > 0 } ||
                variable is not { kind: NodeKind.Variable, constant: true, left: not 0, fourth: 0 } ||
                lexical.Storage.type == 0 || get_type(lexical.Storage.type, c).kind is not (TypeKind.Array or TypeKind.Any) ||
                captures.Captured.Contains(variable.symbol) || Lists.ContainsKey(variable.symbol) ||
                captures.TypedArrayBindings.ContainsKey(variable.symbol) || rowOwners.Contains(variable.symbol) ||
                NestedRowBindings.ContainsKey(variable.symbol) || LocalInstances.ContainsKey(variable.symbol) ||
                N(variable.left) is not { kind: NodeKind.Property, right: 0 } field ||
                RecordReadName(field, c) == 0 || Reads.ContainsKey(variable.left) ||
                incoming[variable.left] != 1 || incoming[field.left] != 1 ||
                N(field.left).kind != NodeKind.Name || Origin(field.left) is not {} owner ||
                consumed.Contains(field.left))
                continue;
            int[] references = names[variable.symbol].ToArray();
            if (references.Length == 0 || !references.All(reference =>
                    ReadAfterDeclaration(declaration, reference) && IsRecursiveAliasRead(reference)) ||
                !IsRecordArray(variable.left) && !references.Any(reference => IsCertifiedArrayTest(N(captures.Parents.at(reference)), c)))
                continue;
            bindings.Remove(variable.symbol);
            consumed.Add(field.left);
            owner.Reads.Add(variable.left);
            recursiveFieldNames.Add(field.name);
            recursiveAliases.Add(variable.symbol, (variable.left, owner, references));
        }

        bool IsRecursiveAliasRead(int reference)
        {
            int id = captures.Parents.at(reference);
            if (id == 0 || incoming[id] != 1 || incoming[reference] != 1) return false;
            var use = N(id);
            if (IsCertifiedArrayTest(use, c)) return use.children == reference;
            if (use.kind == NodeKind.Property && use.left == reference)
            {
                int call = captures.Parents.at(id);
                if (call != 0 && incoming[call] == 1 && N(call).left == id && SearchNeedle(N(call)) != 0)
                    return true;
            }
            if (use.left != reference || use.third != 0 || use.fourth != 0 || use.children != 0) return false;
            return use.kind switch
            {
                NodeKind.Index => IsNumericIndex(use.right) && ReadOnlyUse(id, c, captures.Parents, stopAtOuterProperty: true),
                NodeKind.Property => use.right == 0 && is_text(use.name, "length", c) && ReadOnlyUse(id, c, captures.Parents),
                _ => false,
            };
        }

        int SearchNeedle(Node call) => call is
            { kind: NodeKind.Call, left: not 0, children: not 0, right: 0, third: 0, fourth: 0 } &&
            N(call.left) is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } member &&
            is_text(member.name, "indexOf", c) && incoming[call.left] == 1 && incoming[call.children] == 1 &&
            N(call.children) is { kind: NodeKind.Name, next: 0 } && Origin(call.children) != null
                ? call.children : 0;

        void RegisterRecursiveUse(int id, Node operation, int needle, RecursiveListUse use)
        {
            recursiveUses.Add(id, use);
            if (operation.kind == NodeKind.Index) elementOrigins.Add(id, use.Elements);
            if (needle == 0) return;
            consumed.Add(needle);
            Connect(use.Elements, Origin(needle));
            recursiveSearches.Add(id);
        }

        var predicateCandidates = new Dictionary<int, RecordPredicate>();
        var nestedPredicateCalls = new HashSet<int>();
        var recordPredicateParameters = new HashSet<int>();
        foreach (var predicate in literalLists.SelectMany(list => list.Predicates?.Values ?? Enumerable.Empty<RecordPredicate>()))
            ReserveNestedPredicates(predicate);
        foreach (int id in ids)
        {
            var call = N(id);
            int some = MlirCapturePlan.MethodReceiver(call, "some", c);
            int filter = MlirCapturePlan.MethodReceiver(call, "filter", c);
            int receiver = filter != 0 ? filter : some != 0 ? some : MlirCapturePlan.MethodReceiver(call, "every", c);
            if (receiver == 0 || !IsRecordArray(receiver) ||
                PlanRecordPredicate(id, receiver, some != 0, c, captures, incoming) is not {} predicate)
                continue;
            predicateCandidates.Add(id, filter != 0 ? predicate with { Filter = true } : predicate);
            ReserveNestedPredicates(predicate);
        }

        void ReserveNestedPredicates(RecordPredicate predicate)
        {
            recordPredicateParameters.Add(predicate.Item);
            foreach (var child in predicate.Children)
                if (nestedPredicateCalls.Add(child.Call) && child.Records != null)
                    ReserveNestedPredicates(child.Records);
        }

        var listUseDepths = new Dictionary<int, int>();
        int ListUseDepth(int id)
        {
            var path = new Stack<int>();
            int current = id;
            while (current != 0 && !listUseDepths.ContainsKey(current))
            {
                path.Push(current);
                current = captures.Parents.at(current);
            }
            int depth = current == 0 ? 0 : listUseDepths[current];
            while (path.TryPop(out int child)) listUseDepths[child] = ++depth;
            return listUseDepths[id];
        }
        var typedFieldIndices = ids.Where(id => N(id) is { kind: NodeKind.Index, left: not 0 } index &&
                N(index.left).kind == NodeKind.Property && IsRecordArray(index.left))
            .OrderByDescending(ListUseDepth).ThenBy(id => id).ToArray();
        foreach (int id in typedFieldIndices.Concat(ids))
        {
            if (recursiveUses.ContainsKey(id)) continue;
            if (nestedPredicateCalls.Contains(id)) continue;
            var operation = N(id);
            bool arrayTest = IsCertifiedArrayTest(operation, c);
            int needle = SearchNeedle(operation);
            int mapReceiver = MlirCapturePlan.MethodReceiver(operation, "map", c);
            var predicate = predicateCandidates.GetValueOrDefault(id);
            int list = operation.kind switch
            {
                NodeKind.Index when IsNumericIndex(operation.right) &&
                    ReadOnlyUse(id, c, captures.Parents, stopAtOuterProperty: true) => operation.left,
                NodeKind.Property when is_text(operation.name, "length", c) &&
                    ReadOnlyUse(id, c, captures.Parents) => operation.left,
                NodeKind.ForOf when operation is { constant: true, left: not 0, fourth: not 0, children: 0 } => operation.right,
                NodeKind.Call when arrayTest => operation.children,
                NodeKind.Call when needle != 0 => N(operation.left).left,
                NodeKind.Call when mapReceiver != 0 && IsRecordArray(mapReceiver) => mapReceiver,
                NodeKind.Call when predicate != null => predicate.Source,
                NodeKind.Call when operation.left != 0 && N(operation.left) is { kind: NodeKind.Property, right: 0 } member &&
                    is_text(member.name, "push", c) && Nodes(operation.children).All(arg => N(arg).kind != NodeKind.Spread) =>
                    member.left,
                _ => 0
            };
            if (list == 0 || incoming[id] != 1 || incoming[list] != 1 ||
                operation.third != 0 || operation.kind != NodeKind.ForOf &&
                    (operation.right != 0 && operation.kind != NodeKind.Index || operation.fourth != 0))
                continue;
            if (N(list) is { kind: NodeKind.Name } listName &&
                recursiveAliases.TryGetValue(listName.symbol, out var alias))
            {
                var aliasElements = ListFieldElements(alias.Owner, alias.Field);
                RegisterRecursiveUse(id, operation, needle, new(alias.Field, 0, alias.Owner, aliasElements, arrayTest));
                RegisterFieldListCall(id, aliasElements, mapReceiver != 0, predicate);
                continue;
            }
            int field = ListField(list);
            int assertion = field == list ? 0 : list;
            if (incoming[field] != 1 || N(field) is not { kind: NodeKind.Property, right: 0 } access ||
                RecordReadName(access, c) == 0 || Reads.ContainsKey(field)) continue;
            bool namedReceiver = N(access.left).kind == NodeKind.Name;
            if (!arrayTest && !IsRecordArray(list) &&
                !(namedReceiver && arrayCheckedFields.Contains((N(access.left).symbol, access.name)))) continue;
            int rootReceiver = access.left;
            List<int> links = null, linkAssertions = null;
            while (incoming[rootReceiver] == 1 && !Reads.ContainsKey(rootReceiver))
            {
                var receiver = N(rootReceiver);
                if (receiver is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    NonNullAssertion(rootReceiver))
                    (linkAssertions ??= []).Add(rootReceiver);
                else if (RecordReadName(receiver, c) != 0)
                    (links ??= []).Add(rootReceiver);
                else break;
                rootReceiver = receiver.left;
            }
            if (incoming[rootReceiver] != 1 || N(rootReceiver).kind is not (NodeKind.Name or NodeKind.Index) ||
                Origin(rootReceiver) is not {} owner || consumed.Contains(rootReceiver)) continue;
            MlirLexicalBinding iteration = null;
            if (operation.kind == NodeKind.ForOf)
            {
                iteration = IterationBinding(id, operation);
                if (iteration == null) continue;
            }
            consumed.Add(rootReceiver);
            if (N(rootReceiver).kind == NodeKind.Index) listAliasInputs.Add(rootReceiver);
            if (links != null)
            {
                owner.Reads.AddRange(links);
                recursiveListReceiverLinks.UnionWith(links);
            }
            if (linkAssertions != null) owner.ReceiverAssertions.AddRange(linkAssertions);
            var elements = ListFieldElements(owner, field);
            if (iteration != null)
            {
                int symbol = iteration.Storage.symbol;
                var binding = new RecordBinding(iteration);
                bindings.Add(symbol, binding);
                iterationBindings.Add(symbol);
                Connect(elements, binding);
            }
            owner.Reads.Add(field);
            recursiveFieldNames.Add(access.name);
            RegisterRecursiveUse(id, operation, needle, new(field, assertion, owner, elements, arrayTest));
            RegisterFieldListCall(id, elements, mapReceiver != 0, predicate);
        }
        foreach (var source in listOrigins.Where(origin => origin.List.Flow is { FieldArguments.Length: > 0 }))
        {
            foreach (int read in source.List.Flow.FieldArguments)
            {
                var field = N(read);
                int receiver = field.left;
                if (Origin(receiver) is not {} owner || !consumed.Add(receiver))
                {
                    source.Unsupported = true;
                    continue;
                }
                if (N(receiver).kind == NodeKind.Index) listAliasInputs.Add(receiver);
                owner.Reads.Add(read);
                recursiveFieldNames.Add(field.name);
                Connect(source, ListFieldElements(owner, read, knownChild: true));
                listFieldArguments.Add((read, source, owner));
            }
        }
        var recursiveFieldReads = recursiveUses.Values.Select(use => use.Field)
            .Concat(listFieldArguments.Select(argument => argument.Read)).ToHashSet();

        void RegisterFieldListCall(int id, RecordBinding elements, bool map, RecordPredicate predicate)
        {
            bool filter = predicate?.Filter == true;
            if (!map && !filter)
            {
                if (predicate != null) fieldPredicates.Add(id, predicate);
                return;
            }
            var output = new RecordBinding(recursiveListElements: true, recordType: elements.RecordType);
            Connect(elements, output);
            if (filter) fieldFilters.Add(id, new(output, [], [], [], [], predicate));
            else fieldMaps.Add(id, new(output, [], [], [], []));
        }

        MlirLexicalBinding IterationBinding(int id, Node loop)
        {
            int declaration = loop.left;
            if (incoming[declaration] != 1) return null;
            if (N(declaration).kind == NodeKind.Block) declaration = N(declaration).children;
            if (incoming[declaration] != 1 ||
                N(declaration) is not { kind: NodeKind.Variable, constant: true, symbol: not 0, right: 0,
                    third: 0, fourth: 0, children: 0, next: 0 } target || !CouldBeRecord(target) ||
                captures.Captured.Contains(target.symbol) || bindings.ContainsKey(target.symbol) ||
                declarations[target.symbol].Count() != 1 ||
                !captures.Declarations.TryGetValue(declaration, out var binding) || binding.Scope != id ||
                binding.IsVar || binding.IsParameter) return null;
            return binding;
        }

        int ListField(int id) => N(id) is { kind: NodeKind.Assert, left: not 0 } assertion &&
            NonNullAssertion(id) ? assertion.left : id;

        bool NonNullAssertion(int id) =>
            is_text(get_token(N(id).token, c).text, "non-null assertion", c);
        bool IsNumericIndex(int id) => id != 0 && N(id).type != 0 && get_type(N(id).type, c).kind == TypeKind.Number;
        bool IsRecordArray(int id) => c.RecordArrayPropertyHints.Contains(ListField(id)) ||
            N(id).type != 0 && get_type(N(id).type, c) is { kind: TypeKind.Array, element: not 0 } array &&
            get_type(array.element, c).kind is (TypeKind.Shape or TypeKind.Any or TypeKind.RecordUnion) ||
            HasClassListField(ListField(id));

        bool HasClassListField(int id)
        {
            var access = N(id);
            int name = RecordReadName(access, c);
            if (name == 0 || access.type == 0 || get_type(access.type, c).kind != TypeKind.Any ||
                incoming[access.left] != 1) return false;
            int receiver = access.left;
            if (N(receiver) is { kind: NodeKind.Name } local)
            {
                if (!bindings.TryGetValue(local.symbol, out var binding) ||
                    binding.Lexical is not { IsVar: false, IsParameter: false, Source: { constant: true, left: not 0 } source } ||
                    captures.Captured.Contains(local.symbol) || declarations[local.symbol].Count() != 1) return false;
                int declaration = declarations[local.symbol].Single().Key;
                if (ReturnOwner(declaration) != ReturnOwner(receiver) ||
                    !captures.BindingPrecedes(declaration, receiver, incoming, c)) return false;
                receiver = source.left;
            }
            return incoming[receiver] == 1 && elementOrigins.TryGetValue(receiver, out var origin) &&
                origin.List is {} list && classRecordListLayouts.TryGetValue(list.Literal, out var layout) &&
                layout.Fields.Any(field => field.Name == name && field.RowLayout != null);
        }

        void AddInput(RecordBinding binding, int id, int budget = 64, bool rebindsLocal = false)
        {
            if (id == 0 || budget == 0 || incoming[id] != 1 || !consumed.Add(id))
            {
                binding.Unsupported = true;
                return;
            }
            var node = N(id);
            if (RecordAsAssertion(node, c))
            {
                binding.ReceiverAssertions.Add(id);
                AddInput(binding, node.left, budget - 1, rebindsLocal);
            }
            else if (Origin(id) is { } input)
            {
                Connect(binding, input);
                bool otherInput = node.kind != NodeKind.Name &&
                    !(resultCalls.ContainsKey(id) && directRecordResults.Contains(input));
                binding.HasOtherValueInput |= otherInput;
                if (elementOrigins.ContainsKey(id) && !tupleRecordProjections.ContainsKey(id) &&
                    (input.RecursiveListElements || binding.Lexical is { IsParameter: false } ||
                        directRecordParameters.Contains(binding) || directRecordResults.Contains(binding)))
                {
                    binding.MayReceiveMissingRecord |= node.kind != NodeKind.Index ||
                        !HasBoundedFixedRecordIndex(input.List, node, c);
                    listAliasInputs.Add(id);
                    if (!indexedSpreadInputs.TryGetValue(binding, out var sources))
                        indexedSpreadInputs.Add(binding, sources = []);
                    sources.Add(input);
                }
                else
                {
                    binding.ValueInputs.Add(input);
                    if (otherInput) untrackedSpreadInputs.Add(binding);
                }
            }
            else if (AddRecordSpread(binding, id) || AddMappedListHolder(binding, id)) return;
            else if (captures.RecordCopyCalls.TryGetValue(id, out var copy))
            {
                var fields = new Dictionary<int, Field>();
                foreach (int argument in copy.Inputs)
                {
                    if (copy.IsRecordInput(argument) || N(argument).children == 0) continue;
                    var source = LiteralFields(argument, c, leafStorage: value => LiteralFieldStorage(value),
                        packedPrimitive: value => captures.IsPackedPrimitive(value, c));
                    if (source == null || source.Any(field => field.Storage is SelfRecordField or SelfListField or NestedRecordField))
                    {
                        binding.Unsupported = true;
                        return;
                    }
                    foreach (var field in source) fields[field.Name] = field;
                }
                binding.Literals.Add(id, fields.Values.ToArray());
            }
            else if ((directRecordParameters.Contains(binding) ||
                binding.Lexical is { IsParameter: false, Scope: > 0 }) &&
                AddLinkedInput(binding, id))
            {
                binding.HasOtherValueInput = true;
                untrackedSpreadInputs.Add(binding);
            }
            else if (LiteralFields(id, c, leafStorage: value =>
                binding.Lexical is { IsParameter: false, Scope: > 0, Source.constant: true } local &&
                local.Source.left == id && N(value) is { kind: NodeKind.Object, left: 0, right: 0, third: 0,
                    fourth: 0, children: 0, constant: false }
                    ? emptyObjectInitializer : NestedSelfFieldReceiver(binding, value) != null
                        ? SelfRecordField : LiteralFieldStorage(value, binding), allowDeletionHint: true,
                packedPrimitive: value => captures.IsPackedPrimitive(value, c),
                describeField: (_, property) => CallbackLiteralField(N(property).name, N(property).left)) is { } fields &&
                !RecordLiterals.ContainsKey(id))
            {
                foreach (var field in fields.Where(field => field.Storage == SelfRecordField))
                {
                    int initializer = field.Initializer;
                    var nestedReceiver = NestedSelfFieldReceiver(binding, initializer);
                    var receiver = nestedReceiver ?? Origin(initializer) ?? SelfFieldReceiver(initializer);
                    // A rebinding can read the old value of the local.
                    if (incoming[initializer] != 1 || receiver == null || consumed.Contains(initializer) ||
                        receiver == binding && !rebindsLocal)
                    {
                        binding.Unsupported = true;
                        return;
                    }
                    if (N(initializer).kind == NodeKind.Name) consumed.Add(initializer);
                    else if (!RegisterLinkedRead(initializer, initializer, receiver))
                    {
                        binding.Unsupported = true;
                        return;
                    }
                    if (nestedReceiver != null) recordReads.Add(initializer);
                    else Connect(binding, receiver);
                }
                foreach (var field in fields.Where(field => field.Storage == NestedRecordField))
                {
                    var key = (binding, field.Name);
                    if (!nestedRecords.TryGetValue(key, out var child))
                        nestedRecords.Add(key, child = new(nestedRecord: true));
                    AddInput(child, field.Initializer, budget - 1);
                }
                foreach (var field in fields.Where(field => field.Storage == NestedListField))
                {
                    var (source, previousOwner) = listFieldInitializers[field.Initializer];
                    if (previousOwner != null && previousOwner != binding)
                    {
                        binding.Unsupported = true;
                        return;
                    }
                    if (previousOwner == null) listFieldInitializers[field.Initializer] = (source, binding);
                    int elementType = N(field.Initializer).type != 0 &&
                        get_type(N(field.Initializer).type, c) is { kind: TypeKind.Array, element: not 0 } fieldArray
                            ? fieldArray.element : 0;
                    bool distinctRows = elementType != 0 && elementType != N(id).type;
                    if (distinctRows) distinctNestedListInitializers.Add(field.Initializer);
                    if (distinctNestedListInitializers.Contains(field.Initializer))
                    {
                        distinctNestedListFields.Add((binding, field.Name));
                        recursiveLiterals[field.Initializer] = source;
                    }
                    else recursiveLiterals.TryAdd(field.Initializer, source);
                    nestedListOwners.TryAdd(field.Initializer, binding);
                    var key = (binding, field.Name);
                    if (!nestedElements.TryGetValue(key, out var child))
                        nestedElements.Add(key, child = new(recursiveListElements: true, recordType: elementType));
                    initializedFields.TryAdd(key, child);
                    Connect(child, source);
                }
                foreach (var field in fields.Where(field => field.Storage == SelfListField))
                {
                    if (nestedNames.Contains(field.Name) && N(field.Initializer).children == 0)
                    {
                        emptyListFields.Add((binding, field));
                        continue;
                    }
                    var key = (binding, field.Name);
                    var elements = nestedElements.GetValueOrDefault(key) ?? possibleInitializedFields.GetValueOrDefault(key);
                    if (elements != null)
                    {
                        if (!AddListLiteral(binding, field, elements, budget)) return;
                    }
                    else if (nestedNames.Contains(field.Name))
                        pendingListFields.Enqueue((binding, field, budget));
                    else if (!AddListLiteral(binding, field, null, budget)) return;
                }
                binding.Literals.Add(id, fields);
                binding.HasDeletionHint |= node.right != 0;
            }
            else if (!RecordLiterals.ContainsKey(id) && node is
                { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, children: 0, constant: false })
                binding.Literals.Add(id, []);
            else if (node.kind == NodeKind.Conditional)
            {
                AddInput(binding, node.right, budget - 1, rebindsLocal);
                AddInput(binding, node.third, budget - 1, rebindsLocal);
            }
            else if (node is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(node.token, c).text, "||", c) && N(node.left).kind == NodeKind.Name &&
                N(node.right).kind == NodeKind.Object && Origin(node.left) is { Optional: { } optional } source &&
                incoming[node.left] == 1 && consumed.Add(node.left))
            {
                // The left record can be missing, but either result of the default expression is a record.
                optional.GuardReferences.Add(node.left);
                Connect(binding, source);
                binding.HasOtherValueInput = true;
                untrackedSpreadInputs.Add(binding);
                AddInput(binding, node.right, budget - 1);
            }
            else if (node is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(node.token, c).text, "||", c))
            {
                var left = N(node.left);
                if (left is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    is_text(get_token(left.token, c).text, "&&", c) &&
                    incoming[node.left] == 1 && captures.Parents.at(node.left) == id && consumed.Add(node.left))
                {
                    binding.GuardedChoices.Add(id);
                    AddInput(binding, left.right, budget - 1);
                }
                else AddInput(binding, node.left, budget - 1);
                AddInput(binding, node.right, budget - 1);
            }
            else if (node.kind == NodeKind.Null && directRecordResults.Contains(binding))
            {
                binding.HasMissingInput = true;
                binding.HasNullInput = true;
                binding.MayReceiveMissingRecord = true;
                binding.Missing.Add(id);
            }
            else if (IsMissing(node))
            {
                binding.HasMissingInput = true;
                // A closed result, erased parameter or mutable local can carry undefined as a
                // null CLR reference, with receiver checks on subsequent uses.
                bool tracked = (IsMutableRecordLocal(binding) || directRecordResults.Contains(binding) ||
                    directRecordParameters.Contains(binding) && !Shape(binding.Lexical.Storage)) &&
                    MlirCapturePlan.IsExplicitUndefined(id, c);
                binding.MayReceiveMissingRecord |= tracked;
                binding.HasUntrackedMissingInput |= !tracked;
                binding.Missing.Add(id);
            }
            else
                binding.Unsupported = true;
        }

        bool AddRecordSpread(RecordBinding owner, int id)
        {
            var literal = N(id);
            if (literal is not { kind: NodeKind.Object, constant: false, left: 0, right: 0, third: 0,
                    fourth: 0, children: not 0 } ||
                N(literal.children) is not { kind: NodeKind.Spread, left: not 0, right: 0,
                    third: 0, fourth: 0, children: 0 } spread ||
                !is_text(get_token(spread.token, c).text, "...", c) ||
                incoming[literal.children] != 1 || incoming[spread.left] != 1 ||
                N(spread.left) is not { kind: NodeKind.Name or NodeKind.Property }) return false;
            // Mapped list holders have their own proof and retain their existing path.
            for (int property = spread.next; property != 0; property = N(property).next)
                if (N(property) is { kind: NodeKind.Property, left: not 0 } member &&
                    mappedListFields.ContainsKey(member.left)) return false;
            var read = N(spread.left);
            RecordBinding source;
            if (read.kind == NodeKind.Name)
            {
                source = Origin(spread.left);
                if (source?.Lexical is not { Scope: > 0 } ||
                    declarations[read.symbol].Count() != 1 || source == owner ||
                    !consumed.Add(spread.left)) return false;
            }
            else
            {
                if (RecordReadName(read, c) == 0 || incoming[read.left] != 1 ||
                    N(read.left).kind != NodeKind.Name ||
                    Origin(read.left) is not {} parent ||
                    !RegisterLinkedRead(spread.left, spread.left, parent)) return false;
                var key = (parent, RecordReadName(read, c));
                source = nestedRecords.GetValueOrDefault(key);
                if (source == null)
                    nestedRecords.Add(key, source = new(nestedRecord: true));
                pendingRecordReads.Add((parent, spread.left, source));
            }
            recordSpreads.Add(id, new(owner, source, spread.left));
            return true;
        }

        bool AddMappedListHolder(RecordBinding owner, int id)
        {
            var literal = N(id);
            if (literal is not { kind: NodeKind.Object, constant: false, left: 0, right: 0, third: 0, fourth: 0, children: not 0 } ||
                N(literal.children) is not { kind: NodeKind.Spread, left: not 0, right: 0, third: 0, fourth: 0, children: 0, next: not 0 } spread ||
                !is_text(get_token(spread.token, c).text, "...", c) || incoming[literal.children] != 1 ||
                N(spread.left) is not { kind: NodeKind.Name } read || incoming[spread.left] != 1 ||
                Origin(spread.left) is not { Lexical: { Scope: > 0 } lexical, Optional: null } source ||
                declarations[read.symbol].Count() != 1 ||
                (!lexical.IsParameter && !ReadAfterDeclaration(declarations[read.symbol].Single().Key, spread.left)) ||
                !consumed.Add(spread.left)) return false;

            int mapProperty = 0;
            var overrides = new List<MappedListOverride>();
            var names = new HashSet<int>();
            for (int propertyId = spread.next; propertyId != 0; propertyId = N(propertyId).next)
            {
                var property = N(propertyId);
                if (property is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0,
                        third: 0, fourth: 0, children: 0, constant: false } ||
                    InheritedObjectProperty(property.name, c) || !names.Add(property.name)) return false;
                if (mappedListFields.ContainsKey(property.left))
                {
                    if (mapProperty != 0) return false;
                    mapProperty = propertyId;
                    continue;
                }
                // Only replace declared scalar fields. This keeps this path to plain
                // data writes and prevents nested values or arbitrary getters from
                // changing the meaning of the spread.
                int declared = lexical.Storage.type != 0 ? field(lexical.Storage.type, property.name, c) : 0;
                if (declared == 0 || N(property.left).type == 0) return false;
                var declaredType = get_type(get_field(declared, c).type, c);
                var valueType = get_type(N(property.left).type, c);
                if (valueType.kind != declaredType.kind ||
                    declaredType.kind is not (TypeKind.Number or TypeKind.Boolean or TypeKind.String) ||
                    get_type(N(property.left).type, c).kind == TypeKind.Any) return false;
                overrides.Add(new(property.name, property.left));
            }
            if (mapProperty == 0 || incoming[mapProperty] != 1) return false;
            var propertyNode = N(mapProperty);
            if (!mappedListFields.TryGetValue(propertyNode.left, out var elements)) return false;

            // The fresh holder shares the source's layout, never its value.
            Connect(owner, source);
            var key = (owner, propertyNode.name);
            if (nestedElements.TryGetValue(key, out var child)) Connect(child, elements);
            else nestedElements.Add(key, elements);
            nestedNames.Add(propertyNode.name);
            mappedListHolders.Add(id, new(owner, source, spread.left, propertyNode.name, propertyNode.left,
                overrides.ToArray()));
            return true;
        }

        bool AddListLiteral(RecordBinding owner, Field field, RecordBinding elements, int budget)
        {
            if (!recursiveLiterals.TryAdd(field.Initializer, elements ?? owner))
            {
                owner.Unsupported = true;
                return false;
            }
            if (elements == null) elements = RecursiveElements(owner);
            else listLiteralFields.Add(field.Initializer, (owner, field.Name));
            foreach (int item in Nodes(N(field.Initializer).children))
                AddInput(elements, item, budget - 1);
            return true;
        }

        RecordBinding FindFieldThroughAliases(RecordBinding owner, int name,
            Dictionary<(RecordBinding Owner, int Name), RecordBinding> fields)
        {
            foreach (var alias in RecordAliases(owner))
                if (fields.TryGetValue((alias, name), out var child)) return child;
            return null;
        }

        static IEnumerable<RecordBinding> RecordAliases(RecordBinding owner)
        {
            var owners = new List<RecordBinding> { owner };
            var visited = new HashSet<RecordBinding> { owner };
            for (int i = 0; i < owners.Count; i++)
            {
                var binding = owners[i];
                yield return binding;
                foreach (var alias in binding.Connected)
                    if (visited.Add(alias)) owners.Add(alias);
            }
        }

        int LinkedPropertyRead(int input, bool allowIndexedReceiver = false)
        {
            if (input == 0) return 0;
            int read = input;
            var access = N(read);
            if (access is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(access.token, c).text, "non-null assertion", c))
            {
                read = access.left;
                access = N(read);
            }
            if (RecordReadName(access, c) == 0) return 0;
            var receiver = N(access.left);
            return receiver.kind == NodeKind.Name || allowIndexedReceiver && receiver.kind == NodeKind.Index ? read : 0;
        }

        bool AddLinkedInput(RecordBinding destination, int input)
        {
            int read = LinkedPropertyRead(input, allowIndexedReceiver: true);
            if (read == 0) return false;
            var access = N(read);
            int source = access.left;
            bool indexed = N(source).kind == NodeKind.Index;
            bool nested = NestedRecordNames().Contains(RecordReadName(access, c));
            var receiver = indexed ? elementOrigins.GetValueOrDefault(source) : Origin(source);
            if (receiver == null || indexed && !nested || !RegisterLinkedRead(read, input, receiver)) return false;
            if (indexed) listAliasInputs.Add(source);
            if (nested)
                pendingRecordReads.Add((receiver, read, destination));
            else Connect(destination, receiver);
            destination.MayReceiveMissingRecord = true;
            return true;
        }

        bool RegisterLinkedRead(int read, int input, RecordBinding receiver)
        {
            int source = N(read).left;
            if (incoming[read] != 1 || incoming[source] != 1 ||
                consumed.Contains(source) || read != input && consumed.Contains(read)) return false;
            consumed.Add(read);
            consumed.Add(source);
            receiver.Reads.Add(read);
            linkedInputs.Add(read, input);
            return true;
        }

        RecordBinding SelfFieldReceiver(int id)
        {
            if (N(id) is not { kind: NodeKind.Property } access || !CouldBeRecord(access) ||
                LinkedPropertyRead(id) != id) return null;
            int member = captures.Parents.at(id);
            return member != 0 && access.name == N(member).name ? Origin(access.left) : null;
        }

        RecordBinding NestedSelfFieldReceiver(RecordBinding destination, int id)
        {
            if (!destination.NestedRecord || LinkedPropertyRead(id) != id) return null;
            var access = N(id);
            var receiver = Origin(access.left);
            return receiver != null &&
                FindFieldThroughAliases(receiver, RecordReadName(access, c), nestedRecords) == destination
                ? receiver : null;
        }

        static bool IsMissing(Node node) => node.kind == NodeKind.Undefined &&
            node.right == 0 && node.third == 0 && node.fourth == 0 && node.children == 0;

        string LiteralFieldStorage(int id, RecordBinding ownerBinding = null) =>
            incoming[id] == 1 && MlirCapturePlan.IsMissingOwnedArrayValue(id, c)
                ? missingField
                : (captures.IsStringOrByteView(id, c) ? MlirCapturePlan.StringOrByteViewStorage : null) ??
                  (byteRecordFieldInitializers.Contains(id) ? MlirCapturePlan.ByteRecordStorage : null) ??
                  captures.OwnedArrayValueStorage(id, c) ??
                  (N(id) is { kind: NodeKind.Name } input && captures.ProvisionalLocalStringArrays.Contains(input.symbol)
                      ? MlirCapturePlan.StringArrayStorage : null) ??
                  (MlirCapturePlan.HasStringArrayElements(N(id), c) &&
                      (captures.IsTypedStringArrayExpression(id, c, requirePresent: true) ||
                       StringArrayFieldLiteral(id) != 0) ? MlirCapturePlan.StringArrayStorage : null) ??
                  TypedRecordStringStorage(id) ??
                  PrimitiveParameterFieldStorage(id) ??
                  RecordListFieldStorage(id, ownerBinding) ??
                  (listFieldInitializers.ContainsKey(id) ? NestedListField : null) ??
                  (DistinctRecordField(id) ? NestedRecordField : null) ??
                  (N(id).kind == NodeKind.Name && Origin(id) is {} source &&
                      (source.Lexical is { IsParameter: false } || directRecordParameters.Contains(source)) ||
                      SelfFieldReceiver(id) != null
                      ? SelfRecordField : null);

        Field CallbackLiteralField(int name, int initializer)
        {
            if (name == 0 || initializer == 0)
                return null;
            if (MlirCapturePlan.IsExplicitUndefined(initializer, c))
            {
                int missingProperty = captures.Parents.at(initializer);
                int missingLiteral = missingProperty == 0 ? 0 : captures.Parents.at(missingProperty);
                int missingDeclaredField = missingLiteral != 0 && N(missingLiteral) is { kind: NodeKind.Object, type: not 0 } missingObject
                    ? CompilerFunctions.field(missingObject.type, name, c) : 0;
                return missingDeclaredField != 0 && get_field(missingDeclaredField, c) is { optional: true, callbackSignature: not 0 }
                    ? new(name, initializer, missingField) : null;
            }
            int property = captures.Parents.at(initializer);
            int literal = property == 0 ? 0 : captures.Parents.at(property);
            int declaredField = literal != 0 && N(literal) is { kind: NodeKind.Object, type: not 0 } objectLiteral
                ? CompilerFunctions.field(objectLiteral.type, name, c) : 0;
            int signatureType = declaredField == 0 ? 0 : get_field(declaredField, c).callbackSignature;
            if (signatureType != 0 && N(initializer).kind == NodeKind.Null)
                return new(name, initializer, "!tsnet.clr_delegate") { CallbackSignatureType = signatureType };
            var target = CallbackTarget(initializer, signatureType);
            if (target.symbol == 0) return null;
            provisionalCallbackTargets.Add(target.symbol);
            return new(name, initializer, "!tsnet.clr_delegate", CallbackSignature: target)
                { CallbackSignatureType = signatureType };
        }

        bool CallbackReturnsVoid(Node target) => get_type(target.type, c).kind == TypeKind.Void ||
            get_type(target.type, c).kind == TypeKind.Any &&
            !MlirPlainClasses.ValueReturningFunctions(c, captures).Contains(get_symbol(target.symbol, c).function);

        Node CallbackTarget(int initializer, int signatureType)
        {
            if (initializer == 0) return default;
            bool named = N(initializer) is { kind: NodeKind.Name, symbol: not 0 } reference &&
                captures.RootFunctions.TryGetValue(reference.symbol, out _);
            var target = named ? captures.RootFunctions[N(initializer).symbol]
                : MlirPlainClasses.InlineCallback(initializer, c, names, functionValues, incoming);
            if (target.symbol == 0 || target.type == 0 ||
                target.right != 0 || target.third != 0 && (!named ||
                    !is_text(get_token(N(target.third).token, c).text, "function prototype", c)) ||
                target.fourth != 0 || target.internal_continuation ||
                named && (incoming[initializer] != 1 || captures.WrittenFunctions.Contains(target.symbol) ||
                    functionValues.Contains(target.symbol)) ||
                captures.TypedClosures.ContainsKey(target.symbol) ||
                captures.LoopClosureSnapshots.ContainsKey(target.symbol) ||
                captures.VisitorStateCallbacks.Contains(target.symbol)) return default;
            int function = get_symbol(target.symbol, c).function;
            if (named ? function == 0 || N(function).symbol != target.symbol : function != N(initializer).left)
                return default;
            var returnKind = get_type(target.type, c).kind;
            if (signatureType != 0)
            {
                var signature = get_type(signatureType, c);
                if (signature.kind != TypeKind.CallbackSignature) return default;
                var declaredReturn = (signature.flags & 1) != 0 ? TypeKind.Void : get_type(signature.element, c).kind;
                bool hasValueReturn = MlirPlainClasses.ValueReturningFunctions(c, captures).Contains(function);
                bool compatibleReturn = declaredReturn == TypeKind.Void
                    ? returnKind is TypeKind.Void or TypeKind.Number or TypeKind.Boolean or TypeKind.String ||
                        returnKind == TypeKind.Any && !hasValueReturn
                    : returnKind == declaredReturn;
                if (!compatibleReturn) return default;
                var targetParameters = MlirPlainClasses.CallbackNodes(c, target.children).ToArray();
                int declaredParameter = signature.fields;
                for (int index = 0; index < targetParameters.Length; index++)
                {
                    if (declaredParameter == 0 || N(targetParameters[index]).type == 0 ||
                        get_type(N(targetParameters[index]).type, c).kind != get_type(get_field(declaredParameter, c).type, c).kind)
                        return default;
                    declaredParameter = get_field(declaredParameter, c).next;
                }
                if (declaredParameter != 0) return default;
            }
            else if (returnKind != TypeKind.Void &&
                (returnKind != TypeKind.Any || MlirPlainClasses.ValueReturningFunctions(c, captures).Contains(function))) return default;
            // The callback layout is provisional. The later closure pass must
            // prove every outer capture and call site before this delegate field
            // can be emitted; rejecting captures here would hide the callback
            // from that analysis and force the whole record through a frame.
            foreach (int parameter in MlirPlainClasses.CallbackNodes(c, target.children))
            {
                var formal = N(parameter);
                if (formal.constant || formal.third != 0 || !OrdinaryForwardingParameter(formal) ||
                    formal.type == 0 || get_type(formal.type, c).kind is TypeKind.Unknown or TypeKind.Void)
                    return default;
            }
            return target;
        }

        string RecordListFieldStorage(int id, RecordBinding ownerBinding)
        {
            var value = N(id);
            if (value is not { kind: NodeKind.Array, type: not 0 } || ListLiterals.ContainsKey(id) && value.children != 0 ||
                N(captures.Parents.at(id)) is not { kind: NodeKind.Property, name: not 0, left: var initializer } property ||
                initializer != id || N(captures.Parents.at(captures.Parents.at(id))) is not { kind: NodeKind.Object, type: not 0 } owner)
                return null;

            int ownerType = ownerBinding?.Lexical?.Storage.type ?? owner.type;
            int arrayType = value.type;
            if (value.children == 0 && ownerType != 0 &&
                field(ownerType, property.name, c) is int declaredField && declaredField != 0 &&
                get_type(get_field(declaredField, c).type, c) is { kind: TypeKind.Array, element: not 0 } declaredArray &&
                get_type(arrayType, c) is { kind: TypeKind.Array, element: not 0 } initializerArray &&
                get_type(initializerArray.element, c).kind is not (TypeKind.Shape or TypeKind.RecordUnion) &&
                get_type(declaredArray.element, c).kind is TypeKind.Shape or TypeKind.RecordUnion)
                arrayType = get_field(declaredField, c).type;
            var array = get_type(arrayType, c);
            if (array is not { kind: TypeKind.Array, element: not 0 } ||
                !Nodes(value.children).All(item => N(item).kind is NodeKind.Object or NodeKind.Name)) return null;

            int recordType = ownerType;
            bool recursiveOwnerType = ownerBinding == null
                ? array.element == owner.type
                : ownerBinding.Lexical is { Storage.type: not 0 } &&
                    get_type(recordType, c).kind is TypeKind.Shape or TypeKind.RecordUnion &&
                    (array.element == recordType || value.children == 0 && get_type(array.element, c).kind == TypeKind.Any) &&
                    RecursiveSelfListOwner(ownerBinding, property.name) &&
                    !ownerBinding.Unsupported && !ownerBinding.HasOtherValueInput;
            if (recursiveFieldNames.Contains(property.name) && recursiveOwnerType)
                return SelfListField;
            if (get_type(array.element, c).kind is not (TypeKind.Shape or TypeKind.RecordUnion)) return null;

            if (listFieldInitializers.TryGetValue(id, out var current) && current.Owner != null) return null;
            bool sourceHasSameElementType = current.Source?.List is { } list &&
                N(list.Literal).type != 0 && get_type(N(list.Literal).type, c) is
                    { kind: TypeKind.Array, element: not 0 } sourceArray && sourceArray.element == array.element;
            if (!sourceHasSameElementType)
            {
                // The parent list's field initializer may have been attached to its
                // rows. Give this array a row binding with its own concrete layout.
                var rows = new RecordBinding(recursiveListElements: true, recordType: array.element);
                listFieldInitializers[id] = (rows, null);
                foreach (int item in Nodes(value.children)) AddInput(rows, item);
            }
            distinctNestedListInitializers.Add(id);
            return NestedListField;
        }

        bool RecursiveSelfListOwner(RecordBinding candidate, int name)
        {
            var connected = RecordAliases(candidate).ToHashSet();
            return recursiveUses.Values.Any(use => N(use.Field).name == name &&
                connected.Contains(use.Owner) && connected.Contains(use.Elements));
        }

        bool DistinctRecordField(int id)
        {
            var value = N(id);
            int property = captures.Parents.at(id);
            if (property == 0 || incoming[id] != 1 || !IsDistinctRecordInitializer(property, value)) return false;
            int name = N(property).name;
            var source = Origin(id);
            if (projectedRecordNames.Contains(name))
                return value.kind == NodeKind.Object || source != null;

            // A fresh local object with disjoint fields is a separate layout
            // even when every caller reads only other fields of the holder.
            if (value.kind != NodeKind.Name || source?.Lexical is not
                { Scope: > 0, IsParameter: false, IsVar: false, Source: { constant: true, left: not 0 } local } ||
                N(local.left) is not { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0,
                    children: not 0, constant: false } literal) return false;
            var holder = N(captures.Parents.at(property));
            var holderFields = Nodes(holder.children).Select(N).Where(field => field.kind == NodeKind.Property)
                .Select(field => field.name).ToHashSet();
            return Nodes(literal.children).Select(N).All(field => field is
                { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } &&
                !holderFields.Contains(field.name));
        }

        int StringArrayFieldLiteral(int id)
        {
            var node = N(id);
            if (node.kind == NodeKind.Assert)
            {
                if (node is not { left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                    !is_text(get_token(node.token, c).text, "as", c) || incoming[node.left] != 1) return 0;
                id = node.left;
            }
            if (N(id) is not { kind: NodeKind.Array, left: 0, right: 0,
                    third: 0, fourth: 0, constant: false } array) return 0;
            return Nodes(array.children).All(item => incoming[item] == 1 &&
                (N(item).kind == NodeKind.Undefined || N(item).kind != NodeKind.Spread &&
                    OptionalStringStorage(item, c) != null)) ? id : 0;
        }

        string PrimitiveParameterFieldStorage(int id)
        {
            var node = N(id);
            if (node is not { kind: NodeKind.Name, type: not 0 } ||
                get_type(node.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                captures.Captured.Contains(node.symbol) || declarations[node.symbol].Count() != 1) return null;
            var (declaration, binding) = declarations[node.symbol].Single();
            int owner = ReturnOwner(id);
            if (!binding.IsParameter || !OrdinaryForwardingParameter(binding.Source) || owner == 0 ||
                owner != ReturnOwner(declaration) ||
                N(owner) is not { kind: NodeKind.Function, fourth: 0, internal_continuation: false } ||
                !names[node.symbol].All(read => incoming[read] == 1 && ReadOnlyUse(read, c, captures.Parents)))
                return null;
            string guarded = TypeOfGuardedRead(id, node.symbol, c, captures.Parents, incoming) switch
            {
                TypeKind.Number => "!tsnet.number",
                TypeKind.String => "!tsnet.string",
                TypeKind.Boolean => "!tsnet.optional_boolean",
                _ => null
            };
            if (guarded != null) return guarded;
            return captures.InlineVisitorCreation(owner, ReturnOwner(captures.Parents.at(owner)), c, incoming) != 0
                ? primitiveField : null;
        }

        var argumentInputs = new List<(RecordBinding Binding, int Syntax)>();
        var directCalls = FindRootCallSites(c, captures, names, functionValues, incoming, supportsRecordPatterns: true)
            .Concat(captures.ProvisionalVisitorHelpers.Values.Select(helper => helper.Arrow.Sites))
            .Where(site => !captures.IsUncalledPrivateArrow(site.Function, c)).ToArray();
        ILookup<int, RootCallSites> finiteKeyCallSites = null;
        var finiteKeyArguments = new Dictionary<int, int[]>();
        int[] FiniteKeyArguments(int symbol)
        {
            if (!finiteKeyArguments.TryGetValue(symbol, out var arguments))
                finiteKeyArguments.Add(symbol, arguments = FindArguments());
            return arguments;

            int[] FindArguments()
            {
                if (captures.Captured.Contains(symbol) || declarations[symbol].Count() != 1) return null;
                var (id, binding) = declarations[symbol].Single();
                if (!binding.IsParameter || binding.Source.constant || !OrdinaryForwardingParameter(binding.Source) ||
                    !names[symbol].All(read => incoming[read] == 1 && ReadOnlyUse(read, c, captures.Parents))) return null;
                int owner = N(ReturnOwner(id)).symbol;
                if (!captures.RootFunctions.ContainsKey(owner)) return null;
                finiteKeyCallSites ??= directCalls.ToLookup(site => site.Function.symbol);
                if (finiteKeyCallSites[owner].Count() != 1) return null;
                var sites = finiteKeyCallSites[owner].Single();
                int position = 0;
                foreach (int parameter in Nodes(sites.Function.children))
                {
                    if (parameter == id) return sites.Arguments.Select(actuals => actuals[position]).ToArray();
                    position++;
                }
                return null;
            }
        }

        int[] ComputedReadKeys(int id)
        {
            var access = N(id);
            return access is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
                RecordReadName(access, c) == 0 && ReadOnlyUse(id, c, captures.Parents)
                ? FiniteRecordKeys(id, c, captures.Parents, incoming, declarations, FiniteKeyArguments)
                : null;
        }

        Field[] NumericSelections(int[] keys, Func<int, Field> getField)
        {
            var fields = new Field[keys.Length];
            for (int index = 0; index < keys.Length; index++)
            {
                int name = keys[index];
                var field = getField(name);
                if (field is not { Storage: "!tsnet.number" or "f64", OwnKeyFlag: 0, Optional: false } ||
                    InheritedObjectProperty(name, c)) return null;
                fields[index] = field;
            }
            return fields;
        }
        if (fieldMaps.Count != 0 || fieldFilters.Count != 0)
        {
            var sites = directCalls.GroupBy(group => group.Function.symbol)
                .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());
            foreach (var (call, result) in fieldMaps.Concat(fieldFilters))
            {
                if (!AuditFieldListResultUses(call, result, sites))
                {
                    var token = get_token(N(call).token, c);
                    throw new MlirTypedRejectionException(
                        $"Dynamic code is disabled. A record list result has an unsupported use at {token.line}:{token.column}.");
                }
                foreach (int index in result.Indices) AddElementOrigin(index, result.Output);
            }
        }

        bool AuditFieldListResultUses(int call, RecordFieldListResult result, Dictionary<int, RootCallSites> sites)
        {
            var pending = new Queue<int>();
            var visited = new HashSet<int>();
            pending.Enqueue(call);
            while (pending.TryDequeue(out int value))
            {
                if (!visited.Add(value)) continue;
                int id = captures.Parents.at(value);
                var use = N(id);
                if (id == 0 || incoming[value] != 1 || incoming[id] > 1 || use.left != value) return false;
                switch (use.kind)
                {
                    case NodeKind.Expression:
                        break;
                    case NodeKind.Property when use.right == 0 && is_text(use.name, "length", c) &&
                            ReadOnlyUse(id, c, captures.Parents):
                        result.Lengths.Add(id);
                        break;
                    case NodeKind.Property when result.Filter == null && N(captures.Parents.at(id)).kind == NodeKind.Object:
                        if (!mappedListFields.TryAdd(value, result.Output)) return false;
                        break;
                    case NodeKind.Property when result.Filter != null:
                    {
                        int invocation = captures.Parents.at(id);
                        var predicateCall = N(invocation);
                        bool some = is_text(use.name, "some", c);
                        var predicatePlan = PlanRecordPredicate(invocation, value, some, c, captures, incoming);
                        if (MlirCapturePlan.MethodReceiver(predicateCall, some ? "some" : "every", c) != value ||
                            predicateCall.left != id ||
                            predicatePlan is not {} predicate ||
                            !result.Predicates.TryAdd(invocation, predicate)) return false;
                        break;
                    }
                    case NodeKind.Index when IsNumericIndex(use.right) && ReadOnlyUse(id, c, captures.Parents):
                        result.Indices.Add(id);
                        break;
                    case NodeKind.Variable when use.constant && captures.Declarations.TryGetValue(id, out var binding):
                    {
                        bool module = binding.Scope == 0;
                        if (binding.IsVar || binding.IsParameter || declarations[use.symbol].Count() != 1 ||
                            Lists.ContainsKey(use.symbol) || captures.TypedArrayBindings.ContainsKey(use.symbol) ||
                            !result.Bindings.TryAdd(use.symbol, module) || (module ? !flatModule.Contains(id) :
                                captures.Captured.Contains(use.symbol) ||
                                    !names[use.symbol].All(read => ReturnOwner(read) == ReturnOwner(id) &&
                                        captures.BindingPrecedes(id, read, incoming, c)))) return false;
                        foreach (int read in names[use.symbol]) pending.Enqueue(read);
                        break;
                    }
                    case NodeKind.Return:
                    {
                        int symbol = N(ReturnOwner(id)).symbol;
                        if (!sites.TryGetValue(symbol, out var root) ||
                            RecordReturns(root.Function) is not [var exit] || exit != value ||
                            !result.Returns.Add(symbol)) return false;
                        foreach (int invocation in root.Calls) pending.Enqueue(invocation);
                        break;
                    }
                    default: return false;
                }
            }
            return true;

        }
        RegisterTupleRecordInputs();
        var recordCalls = directCalls.AsEnumerable();
        if (FixedFunctionFieldReferences.Count != 0)
            recordCalls = recordCalls.Concat(FindRootCallSites(c, captures, names, functionValues, incoming,
                includeFixedFunctionFields: true).Where(site => FixedFunctionFieldReferences.ContainsKey(site.Function.symbol)));
        bool HasScalarDefault(Node parameter) => OrdinaryDefaultParameter(parameter) && parameter.type != 0 &&
            get_type(parameter.type, c).kind is TypeKind.Boolean or TypeKind.Number;
        bool SupportsDefaults(Node function)
        {
            var parameters = Nodes(function.children).Select(N);
            return parameters.Any(parameter => bindings.GetValueOrDefault(parameter.symbol)?.HasDefault == true) ||
                parameters.Any(HasScalarDefault) && parameters.All(parameter => parameter.left == 0 || HasScalarDefault(parameter));
        }
        if (bindings.Values.Any(binding => binding.HasDefault) ||
            captures.RootFunctions.Values.Any(SupportsDefaults))
            recordCalls = recordCalls.Concat(FindRootCallSites(c, captures, names, functionValues, incoming,
                    canOmit: OrdinaryDefaultParameter, supportsDefault: OrdinaryDefaultParameter, supportsRecordPatterns: true)
                .Where(site => SupportsDefaults(site.Function)))
                .DistinctBy(site => site.Function.symbol);
        var otherRecordSites = recordCalls.Concat(ClosedClassCallSites(c, captures, names, incoming, supportsRecordPatterns: true))
            .Concat(ClosedConstructorCallSites(c, parameter =>
            ConstructorRecordParameters.Contains(N(parameter).symbol)))
            .Where(site => !captures.IsUncalledPrivateArrow(site.Function, c) &&
                !captures.RecordCopyFunctions.Contains(site.Function.symbol)).ToArray();
        var otherRecordFunctions = otherRecordSites.Select(site => site.Function.symbol).ToHashSet();
        var localRecordSites = captures.LocalRecordCallCandidates.Where(site =>
        {
            int symbol = site.Function.symbol;
            return !otherRecordFunctions.Contains(symbol) && !Methods.Contains(symbol) && !ErasedFunctions.Contains(symbol) &&
                !captures.TypedCallbackTargets.Contains(symbol) && !provisionalCallbackTargets.Contains(symbol) &&
                !captures.RecordCopyFunctions.Contains(symbol);
        }).ToArray();
        foreach (var callSites in otherRecordSites.Concat(localRecordSites))
        {
            var (function, _, sites) = callSites;
            RegisterRecordResult(callSites);
            var parameters = Nodes(function.children).Select(N).ToArray();
            for (int i = 0; i < parameters.Length; i++)
            {
                int parameter = parameters[i].symbol;
                if (!bindings.TryGetValue(parameter, out var binding) || !binding.Lexical.IsParameter) continue;
                suppliedParameters.Add(parameter);
                if (binding.Optional == null) directRecordParameters.Add(binding);
                if (binding.HasDefault) argumentInputs.Add((binding, binding.Lexical.Source.left));
                int[] borrowed = PayloadConstructorArguments.Count == 0 ? [] :
                    sites.Select(arguments => arguments[i]).Where(PayloadConstructorArguments.ContainsKey).ToArray();
                if (borrowed.Length != 0)
                {
                    var layout = PayloadConstructorArguments[borrowed[0]];
                    if (binding.Optional == null || binding.HasDefault || captures.Captured.Contains(parameter) ||
                        !sites.All(arguments => MlirCapturePlan.IsMissingOwnedArrayArgument(arguments[i], c) ||
                            PayloadConstructorArguments.GetValueOrDefault(arguments[i]) == layout))
                    {
                        binding.Unsupported = true;
                        continue;
                    }
                    borrowedConstructorLayouts.Add(binding, (layout, borrowed));
                }
                foreach (var arguments in sites)
                {
                    int input = arguments[i];
                    if (binding.HasDefault && RecordDefaultArgumentMissing(input, c)) continue;
                    if (binding.Optional is {} optional && MlirCapturePlan.IsMissingOwnedArrayArgument(input, c))
                        optional.MayBeMissing = true;
                    else
                    {
                        if (binding.Optional != null) binding.Optional.HasSuppliedValue = true;
                        if (borrowed.Length == 0)
                        {
                            argumentInputs.Add((binding, input));
                            if (binding.HasDefault && incoming[input] == 1 && N(input) is { kind: NodeKind.Name } forwarded &&
                                bindings.GetValueOrDefault(forwarded.symbol)?.Optional is { Body: not 0 } source &&
                                InParameterBody(input, source.Body))
                                source.DefaultedArguments.Add(input);
                        }
                    }
                }
            }
        }
        void RegisterRecordResult(RootCallSites sites)
        {
            var function = sites.Function;
            int symbol = function.symbol;
            if (Constructors.Contains(symbol) || !CouldBeRecord(function) || captures.RegExpReturns.Contains(symbol) ||
                captures.OwnedArrayReturns.ContainsKey(symbol) || captures.ByteRecordReturns.Contains(symbol) ||
                captures.ClosedScalarReturns.ContainsKey(symbol) || RecordResults.ContainsKey(symbol) ||
                rowResults.Contains(symbol)) return;
            var expressions = RecordReturnExpressions(function, c, captures, functionReturns, incoming, out bool implicitUndefined);
            if (expressions.Length == 0) return;
            var result = new RecordBinding(result: symbol, allReturnsPresent: expressions.Length > 1,
                recordType: get_type(function.type, c).kind == TypeKind.Shape ? function.type : 0)
            {
                HasImplicitUndefinedReturn = implicitUndefined,
                HasMissingInput = implicitUndefined,
                MayReceiveMissingRecord = implicitUndefined
            };
            results.Add(symbol, result);
            directRecordResults.Add(result);
            foreach (int expression in expressions) returned.Add((result, expression));
            foreach (int call in sites.Calls)
            {
                resultCalls.Add(call, result);
                int parent = captures.Parents.at(call);
                if (parent != 0 && N(parent) is { kind: NodeKind.Destructure, constant: true, left: var source } &&
                    source == call)
                {
                    result.Patterns.Add(parent);
                    consumed.Add(call);
                }
            }
        }

        var callbacks = FindCallbacks(c, captures, names, functionValues, incoming, flatModule, directCalls);
        var callbackRecords = new Dictionary<CallbackGroup, RecordBinding[]>();
        foreach (var group in callbacks)
        {
            var parameters = group.Targets.Select(target => Nodes(target.children).Select(N).ToArray()).ToArray();
            if (parameters.SelectMany(list => list).Any(parameter => OptionalRecordCandidate(parameter, c) ||
                Shape(parameter) && !bindings.ContainsKey(parameter.symbol)))
                continue;
            var actuals = group.Calls.Select(call => Nodes(N(call).children).ToArray()).ToArray();
            var records = new List<RecordBinding>();
            if (!group.ReturnsVoid && CouldBeRecord(group.Targets[0]))
            {
                var returns = group.Targets.Select(function => SoleReturn(function, c)).ToArray();
                if (returns.Contains(0)) continue;
                var representative = new RecordBinding(result: group.Targets[0].symbol);
                for (int i = 0; i < group.Targets.Length; i++)
                {
                    int symbol = group.Targets[i].symbol;
                    var result = i == 0 ? representative : new RecordBinding(result: symbol);
                    results.Add(symbol, result);
                    returned.Add((result, returns[i]));
                    records.Add(result);
                    Connect(representative, result);
                }
                foreach (int call in group.Calls) resultCalls.Add(call, representative);
            }
            for (int i = 0; i < parameters[0].Length; i++)
            {
                if (!Shape(parameters[0][i])) continue;
                var representative = bindings[parameters[0][i].symbol];
                foreach (var list in parameters)
                {
                    int symbol = list[i].symbol;
                    var binding = bindings[symbol];
                    suppliedParameters.Add(symbol);
                    records.Add(binding);
                    Connect(representative, binding);
                }
                foreach (var arguments in actuals) argumentInputs.Add((representative, arguments[i]));
            }
            callbackRecords.Add(group, records.ToArray());
        }

        foreach (var (result, expression) in returned) AddInput(result, expression);
        foreach (var (operation, use) in recursiveUses)
            if (N(operation).kind == NodeKind.Call && !use.ArrayTest && !recursiveSearches.Contains(operation) &&
                !fieldMaps.ContainsKey(operation) && !fieldFilters.ContainsKey(operation) && !fieldPredicates.ContainsKey(operation))
                foreach (int item in Nodes(N(operation).children))
                    AddInput(use.Elements, item);
        ILookup<RecordBinding, int> factoryReturns = null;
        var listItemPresence = new Dictionary<int, bool>();
        var guardedPushes = new List<(RecordBinding List, RecordBinding Item, int Argument)>();
        foreach (var origin in listOrigins)
            foreach (int item in origin.List.DeferredItems)
            {
                if (origin.List.NullableItem == item)
                {
                    // The list has an element even if the incoming record is undefined.
                    // The layout must agree with the parameter, but the list itself is present.
                    if (Origin(item) is {} input && directRecordParameters.Contains(input) && consumed.Add(item))
                    {
                        Connect(origin, input);
                        indexedSpreadInputs.Add(origin, [input]);
                    }
                    else origin.Unsupported = true;
                }
                else if (N(item).kind == NodeKind.Index && elementOrigins.TryGetValue(item, out var source) &&
                    consumed.Add(item))
                {
                    // An indexed read can be undefined and still occupy an array slot.
                    // Share the row layout without making the destination list nullable.
                    Connect(origin, source);
                    listAliasInputs.Add(item);
                    if (!indexedSpreadInputs.TryGetValue(origin, out var sources))
                        indexedSpreadInputs.Add(origin, sources = []);
                    sources.Add(source);
                }
                else if (origin.List.Sparse && Origin(item) is {} sparseValue)
                {
                    // A missing record can clear a slot. It does not make the
                    // dictionary that contains the slot nullable.
                    if (incoming[item] != 1 || !consumed.Add(item)) origin.Unsupported = true;
                    else Connect(origin, sparseValue);
                }
                else if (PresentListItem(item)) AddInput(origin, item);
                else if (N(item).kind == NodeKind.Name && Origin(item) is { Lexical: { } lexical } argument &&
                    !captures.Captured.Contains(lexical.Storage.symbol) && incoming[item] == 1 &&
                    origin.List.Pushes.Contains(captures.Parents.at(item)))
                    guardedPushes.Add((origin, argument, item));
                else origin.Unsupported = true;
            }
        foreach (var binding in bindings.Values)
            if (!binding.Lexical.IsParameter && !iterationBindings.Contains(binding.Lexical.Storage.symbol) &&
                !tupleRecordAliases.ContainsKey(binding.Lexical.Storage.symbol))
                AddInput(binding, binding.Lexical.Source.left);
        var registeredEmptyOptions = new HashSet<int>();
        foreach (var (binding, syntax) in argumentInputs)
        {
            // Callback-first calls to a constructor share the source of the empty record.
            if (ConstructorEmptyOptions.Contains(syntax) && !registeredEmptyOptions.Add(syntax)) continue;
            AddInput(binding, syntax);
        }

        HashSet<int> functionsUsingArguments = null;
        foreach (var (symbol, binding) in bindings)
        {
            if (binding.Lexical.Source.constant) continue;
            foreach (int reference in names[symbol])
            {
                if (captures.SingletonListParameters.GetValueOrDefault(symbol).Target == reference ||
                    captures.InDeadBranch(reference, c, incoming)) continue;
                int id = captures.Parents.at(reference);
                var write = N(id);
                if (write.left != reference || !MlirCapturePlan.PlainAssignment(write, c)) continue;
                if (binding.Lexical.IsParameter)
                {
                    if (binding.Optional != null) continue; // The optional-parameter flow pass handles these stores.
                    int owner = ReturnOwner(declarations[symbol].Single().Key);
                    functionsUsingArguments ??= ids.Where(id => N(id).kind == NodeKind.Arguments)
                        .Select(ReturnOwner).ToHashSet();
                    if (owner == 0 || Constructors.Contains(N(owner).symbol) ||
                        !directRecordParameters.Contains(binding) || captures.Captured.Contains(symbol) ||
                        !OrdinaryForwardingParameter(binding.Lexical.Source) || functionsUsingArguments.Contains(owner))
                    {
                        binding.Unsupported = true;
                        break;
                    }
                }
                bool condition = IsMutableRecordLocal(binding) && !captures.Captured.Contains(symbol) &&
                    IsIfAssignment(id, c, captures.Parents, incoming);
                if (incoming[reference] != 1 || incoming[id] != 1 ||
                    !condition && !captures.DiscardedAssignment(id, c, incoming) || !consumed.Add(reference))
                {
                    binding.Unsupported = true;
                    break;
                }
                AddInput(binding, write.right, rebindsLocal: mutableLocals.ContainsKey(symbol));
                binding.Rebindings.Add(id);
            }
        }

        foreach (var (symbol, binding) in bindings)
            if (binding.Optional is {} optional)
                foreach (int reference in names[symbol])
                    if (CollectOptionalRecordUse(binding, optional, reference)) consumed.Add(reference);

        var guardedProducerInputs = new HashSet<RecordBinding>();
        foreach (var (list, item, argument) in guardedPushes)
        {
            if (!ProvePresentRecordRead(item, argument) || !consumed.Add(argument))
            {
                list.Unsupported = true;
                continue;
            }
            // The guard proves that this particular element is present.
            // Share the layout without propagating the cursor's nullability.
            Connect(list, item);
            var pending = new Stack<RecordBinding>();
            pending.Push(item);
            while (pending.TryPop(out var source))
                if (guardedProducerInputs.Add(source))
                    foreach (var input in source.ValueInputs) pending.Push(input);
        }

        bool foundProjections;
        do
        {
            foundProjections = false;
            foreach (var (owner, read, destination) in pendingRecordReads)
            {
                if (recordReads.Contains(read)) continue;
                var child = FindFieldThroughAliases(owner, RecordReadName(N(read), c), nestedRecords);
                if (child == null) continue;
                recordReads.Add(read);
                Connect(destination, child);
                foundProjections = true;
            }
            if (foundProjections) continue;
            foreach (var (owner, read, destination) in pendingRecordReads)
            {
                if (recordReads.Contains(read) || !InferMissingNestedField(owner, read, destination)) continue;
                recordReads.Add(read);
                foundProjections = true;
            }
        }
        while (foundProjections);
        foreach (var (owner, read, destination) in pendingRecordReads)
        {
            if (recordReads.Contains(read)) continue;
            int source = N(read).left;
            bool indexed = N(source).kind == NodeKind.Index;
            if (!indexed &&
                (destination.Lexical is not { IsParameter: false } local || Shape(local.Storage)))
            {
                Connect(destination, owner);
                continue;
            }
            destination.Unsupported = true;
            owner.Reads.Remove(read);
            if (linkedInputs.Remove(read, out int input)) consumed.Remove(input);
            consumed.Remove(read);
            consumed.Remove(source);
            if (indexed) listAliasInputs.Remove(source);
        }

        bool InferMissingNestedField(RecordBinding owner, int read, RecordBinding destination)
        {
            int name = RecordReadName(N(read), c);
            if (FindFieldThroughAliases(owner, name, nestedRecords) != null) return false;
            var child = RecordAliases(destination).FirstOrDefault(alias => alias.NestedRecord);
            if (child == null) return false;
            var owners = RecordAliases(owner).ToArray();
            if (owners.Contains(child)) return false;
            var literals = owners.SelectMany(alias => alias.Literals.Values).ToArray();
            if (literals.Length == 0 || literals.Any(fields => fields.Any(field => field.Name == name &&
                (field.Storage != missingField || !MlirCapturePlan.IsExplicitUndefined(field.Initializer, c)))))
                return false;

            // A producer in the projection's layout supplies the CLR field type.
            // Its owner can still receive a different value through a later write.
            nestedRecords.Add((owner, name), child);
            return true;
        }

        if (nestedRecords.Count != 0)
            foreach (int id in ids)
            {
                var write = N(id);
                if (!MlirCapturePlan.PlainAssignment(write, c) || incoming[id] != 1 ||
                    N(write.left) is not { kind: NodeKind.Property, left: not 0 } field ||
                    RecordReadName(field, c) == 0 || incoming[write.left] != 1 || incoming[field.left] != 1 ||
                    Origin(field.left) is not {} receiver || captures.InDeadBranch(id, c, incoming) ||
                    FindFieldThroughAliases(receiver, field.name, nestedRecords) is not {} child) continue;

                nestedRecordWrites.Add(id, child);
                if (!MlirCapturePlan.IsExplicitUndefined(write.right, c))
                    AddInput(child, write.right);
            }

        // A literal can reach a nested field through an alias or parameter.
        // Finish these inputs before checking all reads of their elements.
        int deferred = 0;
        while (pendingListFields.TryDequeue(out var pending))
        {
            var child = FindFieldThroughAliases(pending.Owner, pending.Field.Name, nestedElements) ??
                FindFieldThroughAliases(pending.Owner, pending.Field.Name, possibleInitializedFields);
            if (child == null && deferred < pendingListFields.Count)
            {
                pendingListFields.Enqueue(pending);
                deferred++;
            }
            else
            {
                AddListLiteral(pending.Owner, pending.Field, child, pending.Budget);
                deferred = 0;
            }
        }

        foreach (var (symbol, binding) in bindings)
        {
            if (binding.Lexical.IsParameter && !recordPredicateParameters.Contains(symbol) &&
                (!suppliedParameters.Contains(symbol) ||
                captures.Captured.Contains(symbol) && !Shape(binding.Lexical.Storage) && !directRecordParameters.Contains(binding)))
                binding.Unsupported = true;
            foreach (int reference in names[symbol]) AddUse(binding, reference);
        }
        foreach (var (call, result) in resultCalls) AddUse(result, call);
        foreach (int read in ExposedClosureRecordReads.Keys)
            if (Origin(read) is {} source) AddUse(source, read);
        foreach (var (index, list) in elementOrigins) AddUse(list, index);
        foreach (var (projection, record) in tupleRecordProjections) AddUse(record, projection);

        bool PresentListItem(int id, int budget = 64)
        {
            if (budget == 0 || incoming[id] != 1) return false;
            if (!listItemPresence.TryAdd(id, false)) return listItemPresence[id];
            var item = N(id);
            bool present;
            switch (item.kind)
            {
                case NodeKind.Object:
                    present = true;
                    break;
                case NodeKind.Name:
                    present = Origin(id)?.Lexical is
                        { IsParameter: false, Source: { constant: true, left: not 0 } source } &&
                        PresentListItem(source.left, budget - 1);
                    break;
                case NodeKind.Call when captures.RecordCopyCalls.ContainsKey(id):
                    present = true;
                    break;
                case NodeKind.Call when resultCalls.TryGetValue(id, out var result) && directRecordResults.Contains(result):
                    factoryReturns ??= returned.ToLookup(site => site.Binding, site => site.Expression);
                    present = !result.HasImplicitUndefinedReturn && factoryReturns.Contains(result) &&
                        factoryReturns[result].All(exit => PresentListItem(exit, budget - 1));
                    break;
                case NodeKind.Conditional:
                    present = PresentListItem(item.right, budget - 1) && PresentListItem(item.third, budget - 1);
                    break;
                case NodeKind.Assert when RecordAsAssertion(item, c):
                    present = PresentListItem(item.left, budget - 1);
                    break;
                default:
                    present = false;
                    break;
            }
            listItemPresence[id] = present;
            return present;
        }

        bool UnauditedListIndex(int id) => consumed.Contains(id) && !listAliasInputs.Contains(id);

        bool ProvePresentRecordRead(RecordBinding binding, int read)
        {
            if (binding.Lexical is not {} lexical || captures.Captured.Contains(lexical.Storage.symbol)) return false;
            int symbol = lexical.Storage.symbol;
            int declaration = declarations[symbol].Single().Key;
            int owner = ReturnOwner(declaration);
            return owner != 0 && captures.ReadsHaveValue(lexical.IsParameter ? 0 : declaration, false,
                [read], [], c, incoming, parameterBody: lexical.IsParameter ? N(owner).left : 0,
                presenceOnTrue: condition => condition != 0 &&
                    (binding.Rebindings.Contains(MlirCapturePlan.LastConjunct(condition, c, incoming)) ||
                    N(condition) is { kind: NodeKind.Name } name && name.symbol == symbol) ? true : null,
                clears: binding.Optional?.Rebindings ?? binding.Rebindings);
        }

        bool CollectOptionalRecordUse(RecordBinding binding, OptionalRecordParameter optional, int reference)
        {
            int parent = captures.Parents.at(reference);
            var use = N(parent);
            if (incoming[reference] != 1 || incoming[parent] != 1 || use.left != reference) return false;
            if (MlirCapturePlan.PlainAssignment(use, c))
            {
                optional.Rebindings.Add(parent);
                AddInput(binding, use.right);
                return true;
            }

            if (captures.OptionalOwnedArrayProjections.ContainsKey(parent))
            {
                optional.GuardReferences.Add(reference);
                optional.PresenceTests.Add(reference, true);
                return true;
            }

            if (use is { kind: NodeKind.Binary, right: not 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(use.token, c).text, "&&", c) &&
                N(captures.Parents.at(parent)).left == parent &&
                (N(captures.Parents.at(parent)).kind is NodeKind.If or NodeKind.Conditional ||
                 captures.GuardedOwnedArrayInitializers.ContainsKey(captures.Parents.at(parent))))
            {
                optional.GuardReferences.Add(reference);
                optional.PresenceTests.Add(reference, true);
                optional.PresenceTests.Add(parent, true);
                return true;
            }

            var (condition, presentOnTrue) = RecordPresenceTest(reference, c, captures.Parents);
            if (condition == 0) return false;
            optional.GuardReferences.Add(reference);
            optional.PresenceTests.Add(condition, presentOnTrue);
            return true;
        }

        bool ProveOptionalRecordPresence(RecordBinding binding)
        {
            if (binding.Optional is not {} optional) return true;
            var reads = names[binding.Lexical.Source.symbol].Where(reference =>
                !optional.GuardReferences.Contains(reference) && !optional.DefaultedArguments.Contains(reference) &&
                !(optional.Rebindings.Contains(captures.Parents.at(reference)) &&
                  N(captures.Parents.at(reference)).left == reference)).ToHashSet();
            return optional.Body != 0 && captures.ReadsHaveValue(0, !optional.MayBeMissing,
                reads, optional.Rebindings, c, incoming, parameterBody: optional.Body,
                presenceOnTrue: condition => optional.PresenceTests.TryGetValue(condition, out bool present) ? present : null);
        }

        bool InParameterBody(int read, int body)
        {
            for (int parent = captures.Parents.at(read); parent != 0 && N(parent).kind != NodeKind.Function;
                parent = captures.Parents.at(parent))
                if (parent == body) return true;
            return false;
        }

        void AddUse(RecordBinding binding, int reference)
        {
            if (consumed.Contains(reference) || recordCopyInputs.Contains(reference) ||
                binding.List is {} list && ClassListRowStores.TryGetValue(reference, out int sourceList) &&
                    sourceList == list.Literal ||
                N(reference) is { kind: NodeKind.Name } normalization && captures.SingletonListParameters.ContainsKey(normalization.symbol) ||
                captures.FoldedShapeGuardReads.Contains(reference) || captures.InDeadBranch(reference, c, incoming)) return;
            int id = captures.Parents.at(reference);
            var access = id != 0 ? N(id) : default;
            if (captures.AbsentOptionReads.Contains(id)) return;
            if (id == 0 || incoming[reference] != 1 || incoming[id] > 1)
            {
                binding.Unsupported = true;
                return;
            }
            if (access.kind == NodeKind.Expression && access.left == reference) return;
            if (access.left == reference && incoming[id] == 1 && OptionalRecordScalarMember(access, c, incoming) != 0)
            {
                binding.OptionalScalarReads.Add(id);
                return;
            }
            if (access.left == reference && incoming[id] == 1 &&
                OptionalRecordListLengthMember(access, c, incoming) != 0)
            {
                binding.OptionalListLengthReads.Add(id);
                return;
            }
            if (binding.Lexical != null && access.kind == NodeKind.Array && tupleInputs.Contains(reference))
            {
                binding.StoredInTuple = true;
                tupleRecords.Add(reference, binding);
                return;
            }
            bool nonNull = access is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                access.left == reference && incoming[id] == 1 && is_text(get_token(access.token, c).text, "non-null assertion", c);
            if (access.kind == NodeKind.Assert && (nonNull || RecordReceiverNameNode(id, incoming, c) == reference))
            {
                int member = captures.Parents.at(id);
                var read = N(member);
                if (incoming[member] == 1 && read.left == id && RecordReadName(read, c) != 0)
                {
                    bool readOnly = ReadOnlyUse(member, c, captures.Parents);
                    if (readOnly || nonNull && AddFieldAssignment(member, read))
                    {
                        if (readOnly) binding.Reads.Add(member);
                        binding.ReceiverAssertions.Add(id);
                        return;
                    }
                }
            }
            if ((binding.Lexical is { IsParameter: false } || directRecordParameters.Contains(binding) ||
                directRecordResults.Contains(binding)) && IsTruthRead(reference)) return;
            if (binding.Optional == null &&
                access is { kind: NodeKind.Binary, right: not 0, third: 0, fourth: 0, children: 0 } &&
                access.left == reference && is_text(get_token(access.token, c).text, "&&", c) &&
                (get_type(N(access.right).type, c).kind == TypeKind.Boolean ||
                 RecordReadName(N(access.right), c) != 0 &&
                 N(N(access.right).left) is { kind: NodeKind.Name } receiver && receiver.symbol == N(reference).symbol))
            {
                binding.ScalarShortCircuits.Add(id);
                return;
            }
            if (access.left == reference && AddFieldAssignment(id, access)) return;
            if (access is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
                access.left == reference)
            {
                int parent = captures.Parents.at(id);
                var write = N(parent);
                if (parent != 0 && incoming[parent] == 1 && write.left == id &&
                    MlirCapturePlan.PlainAssignment(write, c) && OptionalScalarStorage(N(write.right)) == "!tsnet.number" &&
                    FiniteRecordKeys(id, c, captures.Parents, incoming, declarations) is {} keys)
                {
                    binding.ComputedAssignments.Add(parent, keys);
                    return;
                }
            }
            if (access.left == reference && RecordReadName(access, c) != 0)
            {
                int parent = captures.Parents.at(id);
                if (parent != 0 && incoming[parent] == 1 && N(parent) is
                    { kind: NodeKind.Unary, right: 0, third: 0, fourth: 0, children: 0 } deletion &&
                    deletion.left == id && is_text(get_token(deletion.token, c).text, "delete", c))
                {
                    binding.Deletes.Add(parent);
                    return;
                }
                if (!ReadOnlyUse(id, c, captures.Parents))
                {
                    if (!ReadOnlyUse(id, c, captures.Parents, stopAtOuterProperty: true))
                    {
                        binding.Unsupported = true;
                        return;
                    }
                    linkedReceivers.Add(id);
                }
                binding.Reads.Add(id);
                return;
            }
            if (access.left == reference && ComputedReadKeys(id) is {} readKeys)
            {
                binding.ComputedReads.Add(id, readKeys);
                return;
            }
            if (canDestructureArrays && CanDestructureRecord(id, reference, access, c, captures))
            {
                binding.Patterns.Add(id);
                return;
            }
            if (access.kind == NodeKind.Binary && (access.left == reference || access.right == reference) &&
                access.left != 0 && access.right != 0 && access.third == 0 && access.fourth == 0)
            {
                int op = get_token(access.token, c).text;
                int other = access.left == reference ? access.right : access.left;
                if (incoming[other] == 1 && (is_text(op, "===", c) || is_text(op, "!==", c)))
                {
                    if (IsMissing(N(other))) binding.Missing.Add(other);
                    else if (Origin(other) is { } counterpart) Connect(binding, counterpart);
                    else { binding.Unsupported = true; return; }
                    binding.Comparisons.Add(id);
                    return;
                }
            }
            binding.Unsupported = true;

            bool AddFieldAssignment(int member, Node field)
            {
                if (field is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 }) return false;
                int parent = captures.Parents.at(member);
                var write = N(parent);
                if (parent == 0 || incoming[parent] != 1 || write.left != member ||
                    !MlirCapturePlan.PlainAssignment(write, c) && !NumericRecordFieldUpdate(write)) return false;
                binding.Assignments.Add(parent);
                return true;
            }
        }

        bool ScalarAssignmentFits(Node write, Dictionary<int, Field> fields)
        {
            if (!fields.TryGetValue(N(write.left).name, out var field)) return false;
            if (NumericRecordFieldUpdate(write))
                return field.Storage is "f64" or "!tsnet.number";
            if (field.Storage == "!tsnet.clr_delegate")
                return field.CallbackSignatureType != 0 && (N(write.right).kind == NodeKind.Null ||
                    N(write.right).kind == NodeKind.FunctionValue &&
                    CallbackTarget(write.right, field.CallbackSignatureType).symbol != 0);
            if (field.Storage is "!tsnet.string" or "!tsnet.optional_string" &&
                captures.RegExpReplacementsNeedingStringFields.ContainsKey(write.right)) return true;
            var value = N(write.right);
            return field.Storage switch
            {
                "!tsnet.string" => DefinedStringLiteral(write.right, c),
                "!tsnet.optional_string" => CanWriteOptionalString(write.right),
                "!tsnet.number" or "!tsnet.optional_boolean" => MlirCapturePlan.IsExplicitUndefined(write.right, c) ||
                    value.kind != NodeKind.Assert && OptionalScalarStorage(value) == field.Storage,
                primitiveField => PrimitiveVisitorFieldWrite(write) || IsMissing(value) || value.kind == NodeKind.Null ||
                    OptionalScalarStorage(value) != null || OptionalStringStorage(write.right, c) != null,
                _ => false
            };
        }

        bool NumericRecordFieldUpdate(Node write)
        {
            if (write is not { left: not 0, third: 0, fourth: 0, children: 0 }) return false;
            int op = get_token(write.token, c).text;
            return write.kind switch
            {
                NodeKind.Update => write.right == 0 && (is_text(op, "++", c) || is_text(op, "--", c)),
                NodeKind.Assign => write.right != 0 && OptionalScalarStorage(N(write.right)) == "!tsnet.number" &&
                    NumericFieldAssignments.Any(assignment => is_text(op, assignment, c)),
                _ => false
            };
        }

        string TypedRecordStringStorage(int id) => captures.IsRegExpStringRead(id)
            || ClassMethodCalls.Contains(id) && Calls.TryGetValue(id, out int target) &&
                captures.ClosedScalarReturns.GetValueOrDefault(target) == "!tsnet.string"
            ? "!tsnet.optional_string" : OptionalStringStorage(id, c);

        bool CanWriteOptionalString(int id) => MlirCapturePlan.IsExplicitUndefined(id, c) ||
            N(id).kind is not (NodeKind.Assert or NodeKind.Null) && TypedRecordStringStorage(id) != null;

        bool InitializerOverwritten(RecordBinding binding, int name)
        {
            int symbol = binding.Lexical.Storage.symbol;
            var writes = binding.Assignments.Where(id => MlirCapturePlan.PlainAssignment(N(id), c)).ToHashSet();
            var stores = writes.Where(id => N(N(id).left).name == name).Select(id => captures.Parents.at(id))
                .Where(statement => N(statement) is { kind: NodeKind.Expression } expression &&
                    writes.Contains(expression.left) && incoming[statement] == 1 &&
                    captures.Parents.at(statement) == N(ReturnOwner(statement)).left).ToArray();
            // A direct property store doesn't expose the receiver. All other uses
            // must come after a store in that same execution of the function.
            return stores.Length != 0 && names[symbol].All(read =>
            {
                int member = captures.Parents.at(read);
                int parent = captures.Parents.at(member);
                return N(member).left == read && writes.Contains(parent) && N(parent).left == member ||
                    stores.Any(store => ReturnOwner(store) == ReturnOwner(read) &&
                        captures.BindingPrecedes(store, read, incoming, c));
            });
        }

        bool PrimitiveVisitorFieldWrite(Node write)
        {
            if (!MlirCapturePlan.PlainAssignment(write, c)) return false;
            var member = N(write.left);
            var value = N(write.right);
            if (member.type == 0 || get_type(member.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                value.kind != NodeKind.Name || declarations[value.symbol].Count() != 1) return false;
            var (declaration, binding) = declarations[value.symbol].Single();
            int owner = ReturnOwner(declaration);
            return binding.IsParameter && OrdinaryForwardingParameter(binding.Source) &&
                visitorHelpersByBody.ContainsKey(owner) && owner == ReturnOwner(write.right);
        }

        bool InPresentBranch(int deletion, RecordBinding binding)
        {
            if (binding.Lexical is not { IsParameter: false, Source.constant: true }) return false;
            int symbol = binding.Lexical.Storage.symbol;
            for (int child = deletion, parent = captures.Parents.at(child);
                parent != 0 && N(parent).kind != NodeKind.Function; child = parent, parent = captures.Parents.at(child))
            {
                var branch = N(parent);
                if (branch is { kind: NodeKind.If, left: not 0 } && branch.right == child &&
                    incoming[parent] == 1 && incoming[branch.left] == 1 &&
                    N(branch.left) is { kind: NodeKind.Name } test && test.symbol == symbol) return true;
            }
            return false;
        }

        bool IsTruthRead(int id) => MlirPlainClasses.IsTruthRead(id, c, captures.Parents);

        int BitwiseArrayOperand(int id)
        {
            int logical = captures.Parents.at(id);
            if (logical == 0 || incoming[id] != 1 || incoming[logical] != 1) return 0;
            var and = N(logical);
            if (and is not { kind: NodeKind.Binary, right: not 0, third: 0, fourth: 0, children: 0 } ||
                and.left != id || !is_text(get_token(and.token, c).text, "&&", c) ||
                N(and.right).type == 0 || get_type(N(and.right).type, c).kind != TypeKind.Number) return 0;
            var consumer = N(captures.Parents.at(logical));
            if (consumer is not { kind: NodeKind.Binary, third: 0, fourth: 0, children: 0 } ||
                consumer.left != logical && consumer.right != logical) return 0;
            int op = get_token(consumer.token, c).text;
            return is_text(op, "&", c) || is_text(op, "|", c) || is_text(op, "^", c) ||
                is_text(op, "<<", c) || is_text(op, ">>", c) || is_text(op, ">>>", c) ? logical : 0;
        }

        var directRecursiveListReads = recursiveUses.Values.Select(use => use.Field).ToHashSet();
        bool CollectLinkedUses(int[] reads, Dictionary<int, Field> fields, List<int> linkedReads, List<int> linkedWrites,
            HashSet<int> selfFieldsWithoutNull, LinkedRecordUses uses)
        {
            var pending = new Queue<(int Read, Field Field, Field[] ReceiverLayout)>(
                reads.Select(id => (id, fields[RecordReadName(N(id), c)], (Field[])null)));
            while (pending.TryDequeue(out var entry))
            {
                var (id, field, receiverLayout) = entry;
                if (recursiveListReceiverLinks.Contains(id) || field.Storage == SelfListField &&
                    directRecursiveListReads.Contains(id)) continue;
                if (field.Storage is not (SelfRecordField or NestedRecordField))
                {
                    if (linkedReceivers.Contains(id)) return false;
                    continue;
                }
                var childLayout = field.Storage == NestedRecordField ? field.Nested : receiverLayout;
                int receiver = id;
                int member = captures.Parents.at(receiver);
                while (incoming[member] == 1 && N(member) is { kind: NodeKind.Assert } assertion && assertion.left == receiver &&
                       is_text(get_token(assertion.token, c).text, "non-null assertion", c))
                {
                    uses.Assertions.Add(member);
                    receiver = member;
                    member = captures.Parents.at(receiver);
                }
                if (IsTruthRead(receiver)) continue;
                if (linkedInputs.GetValueOrDefault(id) == receiver) continue;

                if (incoming[member] != 1) return false;
                var access = N(member);
                if (childLayout == null && field.Storage == SelfRecordField &&
                    selfFieldsWithoutNull.Contains(field.Name) &&
                    access is { kind: NodeKind.Binary, left: not 0, right: not 0,
                        third: 0, fourth: 0, children: 0 } &&
                    (access.left == receiver || access.right == receiver) &&
                    (is_text(get_token(access.token, c).text, "===", c) ||
                     is_text(get_token(access.token, c).text, "!==", c)))
                {
                    int other = access.left == receiver ? access.right : access.left;
                    if (incoming[other] == 1 && N(other).left == 0 && IsMissing(N(other)))
                    {
                        uses.MissingComparisons.Add((member, other));
                        continue;
                    }
                }
                if (childLayout != null && access is { kind: NodeKind.Binary, left: not 0, right: not 0,
                    third: 0, fourth: 0, children: 0 } && (access.left == receiver || access.right == receiver) &&
                    (is_text(get_token(access.token, c).text, "===", c) || is_text(get_token(access.token, c).text, "!==", c)))
                {
                    uses.ComparisonOperands.Add(receiver, childLayout);
                    continue;
                }
                int name = RecordReadName(access, c);
                if (access.left == receiver && name == 0 && ComputedReadKeys(member) is {} keys)
                {
                    Field Find(int key) => childLayout == null ? fields.GetValueOrDefault(key) :
                        Array.Find(childLayout, candidate => candidate.Name == key);
                    if (Reads.ContainsKey(member) || NumericSelections(keys, Find) is not {} selected)
                        return false;
                    uses.Selections.Add(member, (selected, childLayout == null));
                    continue;
                }
                var target = childLayout == null ? fields.GetValueOrDefault(name) :
                    Array.Find(childLayout, item => item.Name == name);
                if (access.left != receiver || target == null || Reads.ContainsKey(member)) return false;

                int parent = captures.Parents.at(member);
                var write = N(parent);
                if (access.kind == NodeKind.Property && write.left == member && MlirCapturePlan.PlainAssignment(write, c))
                {
                    if (childLayout != null || incoming[parent] != 1 || Writes.ContainsKey(parent) ||
                        !ScalarAssignmentFits(write, fields)) return false;
                    linkedWrites.Add(parent);
                }
                else
                {
                    if (!ReadOnlyUse(member, c, captures.Parents) &&
                        (target.Storage is not (SelfRecordField or NestedRecordField) ||
                         !ReadOnlyUse(member, c, captures.Parents, stopAtOuterProperty: true))) return false;
                    if (childLayout == null) linkedReads.Add(member);
                    else uses.Reads.Add(member, target);
                    pending.Enqueue((member, target, childLayout));
                }
            }
            return true;
        }

        string OptionalScalarStorage(Node value) => value.type == 0 ? null : get_type(value.type, c).kind switch
        {
            TypeKind.Number => "!tsnet.number",
            TypeKind.Boolean => "!tsnet.optional_boolean",
            _ => null
        };

        bool ComparedWithNumber(int id)
        {
            var comparison = N(captures.Parents.at(id));
            int other = comparison.left == id ? comparison.right : comparison.right == id ? comparison.left : 0;
            if (comparison.kind != NodeKind.Binary || other == 0 || OptionalScalarStorage(N(other)) != "!tsnet.number")
                return false;
            int token = get_token(comparison.token, c).text;
            return is_text(token, "==", c) || is_text(token, "!=", c) ||
                is_text(token, "===", c) || is_text(token, "!==", c);
        }

        bool HasNumericNullishFallback(int id)
        {
            int test = captures.Parents.at(id);
            var comparison = N(test);
            if (incoming[test] != 1 || comparison.kind != NodeKind.Binary) return false;
            int other = comparison.left == id ? comparison.right : comparison.right == id ? comparison.left : 0;
            if (other == 0 || N(other).kind != NodeKind.Null && !MlirCapturePlan.IsExplicitUndefined(other, c)) return false;
            int token = get_token(comparison.token, c).text;
            bool equal = is_text(token, "==", c);
            if (!equal && !is_text(token, "!=", c)) return false;
            var choice = N(captures.Parents.at(test));
            if (choice.kind != NodeKind.Conditional || choice.left != test ||
                OptionalScalarStorage(N(equal ? choice.right : choice.third)) != "!tsnet.number") return false;
            var read = N(id);
            var otherRead = N(equal ? choice.third : choice.right);
            return read.kind == NodeKind.Property && otherRead.kind == NodeKind.Property && read.name == otherRead.name &&
                N(read.left) is { kind: NodeKind.Name } receiver &&
                N(otherRead.left) is { kind: NodeKind.Name } otherReceiver && receiver.symbol == otherReceiver.symbol;
        }

        bool HasStringFallback(int id, HashSet<int> shortCircuits)
        {
            int parent = captures.Parents.at(id);
            if (shortCircuits.Contains(parent) && N(parent).right == id)
            {
                id = parent;
                parent = captures.Parents.at(id);
            }
            var fallback = N(parent);
            return incoming[parent] == 1 && fallback is { right: not 0, third: 0, fourth: 0, children: 0 } &&
                fallback.left == id && (fallback.kind == NodeKind.Nullish ||
                    fallback.kind == NodeKind.Binary && is_text(get_token(fallback.token, c).text, "||", c)) &&
                DefinedStringLiteral(fallback.right, c);
        }

        Dictionary<int, Field> SelectOptionalArrayFields(IEnumerable<int> uses)
        {
            var fields = new Dictionary<int, Field>();
            foreach (int id in uses)
            {
                if (!captures.OwnedArrayRecordFields.TryGetValue(id, out string storage)) continue;
                var node = N(id);
                int name = node.kind == NodeKind.Assign ? N(node.left).name : node.name;
                if (name == 0 || InheritedObjectProperty(name, c)) return null;
                if (!fields.TryAdd(name, new(name, 0, storage)) && fields[name].Storage != storage) return null;
            }
            return fields;
        }

        var valid = new Dictionary<RecordBinding, RecordBinding>();
        var layouts = new Dictionary<RecordBinding, Field[]>();
        DenseStringArrayProof stringDensity = null;
        ILookup<RecordBinding, RecordBinding> layoutComponents = null;
        var densePredicateLayouts = new Dictionary<(RecordBinding Root, bool AllowMaps), bool>();
        var requiredDenseMaps = new HashSet<int>();
        var projectedLiterals = new Dictionary<int, Field[]>();
        var patterns = new Dictionary<RecordBinding, Dictionary<int, RecordPatternField[]>>();
        var arrayTruthReads = new HashSet<int>();
        var nullableBindings = new HashSet<RecordBinding>();
        var writtenPayloadSlots = new HashSet<int>();
        if (borrowedConstructorLayouts.Count != 0)
        {
            writtenPayloadSlots.UnionWith(PayloadArrayAccesses.Where(access => Writes.ContainsKey(access.Key))
                .Select(access => access.Value.PayloadSlot));
            bool added;
            do
            {
                added = false;
                foreach (var (left, right) in EquivalentPayloadArraySlots)
                {
                    if (writtenPayloadSlots.Contains(left)) added |= writtenPayloadSlots.Add(right);
                    if (writtenPayloadSlots.Contains(right)) added |= writtenPayloadSlots.Add(left);
                }
            }
            while (added);
        }
        bool HasMissingInputOtherThanTrackedReturn(RecordBinding binding) => binding.HasMissingInput &&
            (!directRecordResults.Contains(binding) || binding.HasUntrackedMissingInput);

        bool MissingOnlyFromGuardedProducer(RecordBinding binding)
        {
            if (!guardedProducerInputs.Contains(binding) || !directRecordResults.Contains(binding) ||
                !binding.MayReceiveMissingRecord || binding.HasNullInput || binding.HasUntrackedMissingInput)
                return false;
            factoryReturns ??= returned.ToLookup(site => site.Binding, site => site.Expression);
            return binding.Missing.All(exit => MlirCapturePlan.IsExplicitUndefined(exit, c) && factoryReturns[binding].Contains(exit));
        }
        bool HasTrackedLocalUndefined(RecordBinding binding) => IsMutableRecordLocal(binding) &&
            binding.HasMissingInput && !binding.HasUntrackedMissingInput;
        bool NullReceiversAreGuarded(RecordBinding binding)
        {
            var accesses = binding.Reads.Concat(binding.Assignments)
                .Concat(binding.ComputedReads.Keys).Concat(binding.ComputedAssignments.Keys).ToHashSet();
            if (accesses.Count == 0) return true;
            if (binding.Lexical is not { IsParameter: false, Scope: > 0 } lexical) return false;
            var tests = new Dictionary<int, bool>();
            foreach (int reference in names[lexical.Storage.symbol])
            {
                var (test, presentOnTrue) = RecordPresenceTest(reference, c, captures.Parents);
                if (test != 0 && incoming[test] == 1) tests.TryAdd(test, presentOnTrue);
            }
            int declaration = declarations[lexical.Storage.symbol].Single().Key;
            return captures.ReadsHaveValue(declaration, false, accesses, [], c, incoming,
                presenceOnTrue: test => binding.Rebindings.Contains(MlirCapturePlan.LastConjunct(test, c, incoming)) ? true :
                    tests.TryGetValue(test, out bool present) ? present : null,
                clears: binding.Rebindings);
        }
        var copySources = recordCopyInputs.ToDictionary(input => input, input => Origin(input));
        var spreadSources = recordSpreads.Values.ToDictionary(spread => spread.SourceExpression, spread => spread.Source);
        var copiedInputs = copySources.Where(entry => entry.Value != null).ToLookup(entry => entry.Value, entry => entry.Key);
        var tupleOverlays = captures.RecordCopyCalls.Values.Where(copy => copy.TupleOverrides)
            .Select(copy => copy.TupleInput).ToHashSet();
        var spreadInputs = recordSpreads.Values.Select(spread => spread.SourceExpression).ToHashSet();
        var baseInputs = captures.RecordCopyCalls.Values.Where(copy => copy.BaseInput != 0)
            .Select(copy => copy.BaseInput).Concat(spreadInputs).ToHashSet();
        var copySourceFields = new Dictionary<int, (Field[] Fields, bool ExactOwnKeys)>();
        var ownKeyFlagNames = new Dictionary<string, int>();
        var provenBaseFields = new Dictionary<int, (Field[] Fields, bool ExactOwnKeys)>();
        var orderedSpreadInputs = new HashSet<int>();
        var sharedBaseInputs = new HashSet<int>();
        if (baseInputs.Count != 0)
        {
            var uncheckedInputs = callbackRecords.Values.SelectMany(records => records)
                .Concat(borrowedConstructorLayouts.Keys).ToHashSet();
            foreach (int input in baseInputs)
                if ((copySources.GetValueOrDefault(input) ?? spreadSources.GetValueOrDefault(input) ?? Origin(input)) is {} binding &&
                    ProveBaseFields(binding, out bool stableOrder) is {} proof)
                {
                    provenBaseFields.Add(input, proof);
                    if (stableOrder) orderedSpreadInputs.Add(input);
                    if (proof.Fields.Length == 0) copySourceFields.Add(input, proof);
                }

            (Field[] Fields, bool ExactOwnKeys)? ProveBaseFields(RecordBinding root, out bool stableOrder)
            {
                stableOrder = false;
                var active = new HashSet<RecordBinding>();
                var visited = new HashSet<RecordBinding>();
                var rows = new List<Field[]>();
                if (!Collect(root, 64) || rows.Count == 0) return null;
                var firstNames = rows[0].Select(field => field.Name).ToArray();
                stableOrder = rows.All(row => row.Select(field => field.Name).SequenceEqual(firstNames));
                var fields = new List<Field>();
                bool exact = true;
                foreach (var group in rows.SelectMany(row => row).GroupBy(field => field.Name))
                {
                    var first = group.First();
                    bool required = group.Count() == rows.Count;
                    exact &= required;
                    string storage = first.Storage;
                    foreach (var field in group) storage = JoinCopyStorage(storage, field.Storage);
                    if (!required && storage != primitiveField) storage = OptionalCopyStorage(storage);
                    if (storage == null) return null;
                    fields.Add(first with { Storage = storage, Initializer = 0 });
                }
                return (fields.ToArray(), exact);

                bool Collect(RecordBinding binding, int budget)
                {
                    if (visited.Contains(binding)) return true;
                    if (budget == 0 || binding.Lexical is not { Scope: > 0, Source.kind: NodeKind.Variable } &&
                        !binding.NestedRecord ||
                        binding.Unsupported || binding.HasOtherValueInput || binding.HasMissingInput ||
                        binding.MayReceiveMissingRecord || binding.HasDefault || uncheckedInputs.Contains(binding) ||
                        binding.Assignments.Count != 0 || binding.Deletes.Count != 0 || binding.HasDeletionHint)
                        return false;
                    if (binding.Lexical is {} lexical)
                    {
                        int symbol = lexical.Source.symbol;
                        if (tupleRecordAliases.ContainsKey(symbol) || iterationBindings.Contains(symbol) ||
                            captures.Captured.Contains(symbol)) return false;
                        if (lexical.IsParameter)
                        {
                            int owner = ReturnOwner(declarations[symbol].Single().Key);
                            if (ConstructorRecordParameters.Contains(symbol) || Constructors.Contains(N(owner).symbol) ||
                                !ProveOptionalRecordPresence(binding)) return false;
                        }
                    }
                    // The shared layout may also hold the result of
                    // this copy. Follow only values that reach the base itself.
                    var inputs = binding.ValueInputs.Where(source => source != binding).ToArray();
                    if (!active.Add(binding) || inputs.Length == 0 && binding.Literals.Count == 0 ||
                        !binding.Literals.All(literal => N(literal.Key) is { kind: NodeKind.Object, left: 0,
                            right: 0, third: 0, fourth: 0, constant: false } &&
                            literal.Value.Select(field => field.Name).Distinct().Count() == literal.Value.Length &&
                            literal.Value.All(field => !InheritedObjectProperty(field.Name, c) && CopyScalar(field.Storage))) ||
                        !inputs.All(input => Collect(input, budget - 1))) return false;
                    rows.AddRange(binding.Literals.Values);
                    active.Remove(binding);
                    visited.Add(binding);
                    return true;
                }
            }
        }
        var copiedFields = new Dictionary<int, Field[]>();
        ConnectSourceListWrites();
        ResolveNestedFieldLayouts();
        foreach (var (literal, spread) in recordSpreads)
        {
            if (!provenBaseFields.TryGetValue(spread.SourceExpression, out var proof) ||
                !proof.ExactOwnKeys || !orderedSpreadInputs.Contains(spread.SourceExpression) ||
                proof.Fields.Any(field => NumericOwnKey(field.Name)))
            {
                spread.Owner.Unsupported = true;
                continue;
            }
            var initializers = new Dictionary<int, LiteralInitializer[]>();
            var fields = LiteralFields(literal, c,
                leafStorage: value => LiteralFieldStorage(value, spread.Owner),
                recordReference: (source, _) => source == spread.SourceExpression ? proof.Fields : null,
                initializers: initializers,
                packedPrimitive: value => captures.IsPackedPrimitive(value, c));
            if (fields == null || !initializers.TryGetValue(literal, out var steps) ||
                fields.Any(field => !CopyScalar(field.Storage) || field.MethodSymbol != 0 ||
                    field.Optional || field.OwnKeyFlag != 0))
            {
                spread.Owner.Unsupported = true;
                continue;
            }
            spread.Owner.Literals.Add(literal, fields);
            RecordInitializers.Add(literal, steps);
        }
        bool NumericOwnKey(int name)
        {
            int length = text_size(name, c);
            if (length == 0 || length > 10 || length > 1 && text_byte(name, 0, c) == '0') return false;
            ulong value = 0;
            for (int offset = 0; offset < length; offset++)
            {
                int digit = text_byte(name, offset, c) - '0';
                if (digit is < 0 or > 9) return false;
                value = value * 10 + (uint)digit;
            }
            return value < uint.MaxValue;
        }
        var linkedUses = new Dictionary<RecordBinding, LinkedRecordUses>();
        var pendingAbsentCallbackCalls = new Dictionary<RecordBinding, int[]>();
        var pendingNullableCallbackCalls = new Dictionary<RecordBinding, int[]>();
        bool? exposesObjectPrototype = null;
        foreach (var component in LayoutOrder())
        {
            var root = component[0];
            if (component.Any(binding => binding.Unsupported)) continue;
            bool storedInTuple = component.Any(binding => binding.StoredInTuple);
            if (storedInTuple && component.Any(binding => binding.HasMissingInput || binding.MayReceiveMissingRecord))
                continue;
            if (component.Any(binding => binding.List is { DeferredItems.Count: > 0 }) &&
                component.Any(binding => binding.HasNullInput ||
                    HasMissingInputOtherThanTrackedReturn(binding) && !HasTrackedLocalUndefined(binding) ||
                    binding.List is { } source && source.Indices.Any(UnauditedListIndex))) continue;
            var nullable = component.Where(binding => binding.MayReceiveMissingRecord).ToHashSet();
            // Optional formals may forward undefined to a defaulted formal.
            // Presence analysis audits those exact call arguments separately.
            if (component.Any(binding => binding.HasDefault) &&
                (nullable.Count != 0 || component.Any(binding => binding.HasMissingInput)))
                continue;
            if (nullable.Count != 0)
            {
                var aliases = component.SelectMany(binding => binding.ValueInputs.Select(input => (Input: input, Alias: binding)))
                    .ToLookup(entry => entry.Input, entry => entry.Alias);
                var pendingAliases = new Queue<RecordBinding>(nullable);
                while (pendingAliases.TryDequeue(out var input))
                    foreach (var alias in aliases[input])
                        if (nullable.Add(alias)) pendingAliases.Enqueue(alias);
                if (nullable.Any(binding => !directRecordResults.Contains(binding) && (binding.Lexical == null ||
                    binding.Lexical.IsParameter && !directRecordParameters.Contains(binding) ||
                    !binding.Lexical.IsParameter && binding.Lexical.Scope > 0 && names[binding.Lexical.Storage.symbol].Any(read =>
                        !ReadAfterDeclaration(declarations[binding.Lexical.Storage.symbol].Single().Key, read))))) continue;
            }
            bool hasNullInput = component.Any(binding => binding.HasNullInput);
            if (hasNullInput && component.Any(binding => binding.HasImplicitUndefinedReturn)) continue;
            // A shared missing reference is safe only when every consumer treats null and undefined alike.
            if (hasNullInput &&
                (component.Any(binding =>
                    !directRecordResults.Contains(binding) &&
                    (binding.Lexical is not { IsParameter: false, Scope: > 0 } local ||
                        captures.Captured.Contains(local.Storage.symbol)) ||
                    binding.Comparisons.Count != 0 || binding.ScalarShortCircuits.Count != 0 ||
                    binding.Deletes.Count != 0 || binding.Patterns.Count != 0 ||
                    binding.StoredInTuple ||
                    binding.ReceiverAssertions.Count != 0 || copiedInputs[binding].Any()) ||
                 !nullable.All(NullReceiversAreGuarded))) continue;
            if (component.Any(binding => binding.AllReturnsPresent) &&
                component.Any(binding => HasMissingInputOtherThanTrackedReturn(binding) && !HasTrackedLocalUndefined(binding) ||
                    binding.Optional?.MayBeMissing == true))
                continue;
            // Every source of undefined must reach the receiver checks through ValueInputs.
            if (component.Any(binding => binding.HasUntrackedMissingInput) &&
                component.Any(binding => binding.Optional == null &&
                    binding.Lexical is { IsParameter: true } parameter && !Shape(parameter.Storage))) continue;
            if (component.Any(binding => binding.Optional != null) &&
                (component.Any(binding => binding.List != null || binding.Missing.Count != 0) ||
                 !component.All(ProveOptionalRecordPresence))) continue;

            var literals = component.SelectMany(binding => binding.Literals).ToArray();
            if (literals.SelectMany(literal => literal.Value)
                .Where(field => field.CallbackSignatureType != 0 && field.CallbackSignature.symbol != 0)
                .GroupBy(field => field.Name)
                .Any(group => group.Select(field => (field.CallbackSignatureType, field.CallbackSignature.type)).Distinct().Count() > 1))
                continue;
            var reads = component.SelectMany(binding => binding.Reads).ToArray();
            var optionalScalarReads = component.SelectMany(binding => binding.OptionalScalarReads).ToArray();
            var optionalListLengthReads = component.SelectMany(binding => binding.OptionalListLengthReads).ToArray();
            var assignments = component.SelectMany(binding => binding.Assignments).ToArray();
            if (assignments.Any(id => NumericRecordFieldUpdate(N(id))) &&
                literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key) ||
                    N(literal.Key).kind != NodeKind.Object)) continue;
            var sourceInputs = component.SelectMany(binding => copiedInputs[binding]).ToArray();
            if (sourceInputs.Length != 0 &&
                (literals.Length == 0 || nullable.Count != 0 || assignments.Length != 0 ||
                 literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key) ||
                     !captures.RecordCopyCalls.ContainsKey(literal.Key) && N(literal.Key) is not
                         { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false }) ||
                 component.Any(binding => binding.HasUntrackedMissingInput || binding.Deletes.Count != 0 ||
                     binding.HasDeletionHint))) continue;

            Dictionary<int, Field[]> copies = null;
            bool hasCopyLayout = true;
            bool copiedKeysExact = true;
            for (int index = 0; index < literals.Length; index++)
            {
                var (literal, fieldsFromLiteral) = literals[index];
                if (!captures.RecordCopyCalls.TryGetValue(literal, out var copy) || copy.TupleInput == 0) continue;
                if (!copySourceFields.TryGetValue(copy.TupleInput, out var fromTuple))
                {
                    hasCopyLayout = false;
                    break;
                }
                copiedKeysExact &= fromTuple.ExactOwnKeys;
                // Only the last source contributes a value for overlapping keys.
                // Ordered initialization still evaluates overwritten expressions.
                var fieldsToCopy = copy.TupleOverrides ? fromTuple.Fields :
                    fromTuple.Fields.Where(field => fieldsFromLiteral.All(other => other.Name != field.Name)).ToArray();
                bool Overwrites(Field other) => fieldsToCopy.Any(field => field.Name == other.Name && field.OwnKeyFlag == 0);
                if (copy.TupleOverrides)
                    fieldsFromLiteral = fieldsFromLiteral.Where(field => !Overwrites(field)).ToArray();
                Field[] baseFields = [];
                if (copy.BaseInput != 0)
                {
                    if (!copySourceFields.TryGetValue(copy.BaseInput, out var fromBase) &&
                        (!sharedBaseInputs.Contains(copy.BaseInput) || !provenBaseFields.TryGetValue(copy.BaseInput, out fromBase)))
                    {
                        hasCopyLayout = false;
                        break;
                    }
                    copiedKeysExact &= fromBase.ExactOwnKeys;
                    baseFields = fromBase.Fields.Where(field => !Overwrites(field)).ToArray();
                    (copies ??= []).Add(copy.BaseInput, baseFields);
                }
                (copies ??= []).Add(copy.TupleInput, fieldsToCopy);
                var merged = baseFields.Concat(fieldsToCopy)
                    .Select(field => field with { Initializer = 0, OwnKeyFlag = 0 }).Concat(fieldsFromLiteral);
                var mergedFields = new Dictionary<int, Field>();
                foreach (var field in merged)
                {
                    if (mergedFields.TryAdd(field.Name, field)) continue;
                    var previous = mergedFields[field.Name];
                    string storage = JoinCopyStorage(previous.Storage, field.Storage);
                    if (storage == null) { hasCopyLayout = false; break; }
                    mergedFields[field.Name] = field with { Storage = storage };
                }
                if (!hasCopyLayout) break;
                literals[index] = KeyValuePair.Create(literal, mergedFields.Values.ToArray());
            }
            if (!hasCopyLayout) continue;
            if (sourceInputs.Length != 0 &&
                literals.SelectMany(literal => literal.Value).Any(field => InheritedObjectProperty(field.Name, c) ||
                    !CopyScalar(field.Storage) &&
                    !(field.Storage == missingField && MlirCapturePlan.IsExplicitUndefined(field.Initializer, c)))) continue;
            if (borrowedConstructorLayouts.TryGetValue(root, out var borrowed))
            {
                // The caller already owns this object. The receiving constructor
                // may read it through the same fields after proving presence.
                if (storedInTuple || component.Count != 1 || assignments.Length != 0 || root.Literals.Count != 0 ||
                    root.Patterns.Count != 0 || root.Optional.Rebindings.Count != 0 ||
                    root.Comparisons.Count != 0 || optionalScalarReads.Length != 0 || optionalListLengthReads.Length != 0 ||
                    reads.Any(read => !CanReadBorrowedField(read, borrowed.Layout))) continue;
                layouts.Add(root, borrowed.Layout);
                valid.Add(root, root);
                foreach (int read in reads)
                    if (IsTruthRead(read)) arrayTruthReads.Add(read);
                continue;
            }
            bool ProjectedRead(int read) => captures.OptionalOwnedArrayProjections.ContainsKey(captures.Parents.at(read));
            var projectedFields = reads.Where(ProjectedRead).Select(read => N(read).name).ToHashSet();
            if (literals.Length == 0 && (component.Count != 1 ||
                root.Optional is not { MayBeMissing: true, HasSuppliedValue: false } omitted ||
                omitted.Rebindings.Count != 0 || projectedFields.Count == 0 || !reads.All(ProjectedRead))) continue;
            var requiredByteReads = reads.Where(captures.RequiredByteListFields.ContainsKey).ToArray();
            var requiredByteFields = requiredByteReads.Select(read => N(read).name).ToHashSet();
            if (requiredByteFields.Count != 0 &&
                (requiredByteReads.Any(read => !elementOrigins.TryGetValue(captures.RequiredByteListFields[read], out var list) ||
                    !component.Contains(list) || !listAliasInputs.Contains(captures.RequiredByteListFields[read])) ||
                 literals.Length == 0 || literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key) ||
                    requiredByteFields.Any(name => !literal.Value.Any(field => field.Name == name &&
                        captures.PresentByteListInitializers.Contains(field.Initializer)))) ||
                 assignments.Any(id => requiredByteFields.Contains(N(N(id).left).name)) ||
                 component.Any(binding => binding.Deletes.Any(id =>
                    requiredByteFields.Contains(RecordReadName(N(N(id).left), c)))))) continue;
            var arrayFields = SelectOptionalArrayFields(reads.Concat(assignments)
                .Where(id => !captures.RequiredByteListFields.ContainsKey(id)));
            if (arrayFields == null || arrayFields.Count != 0 &&
                component.Any(binding => binding.List != null || binding.Missing.Count != 0 || binding.Patterns.Count != 0)) continue;
            var optionalFields = new Dictionary<int, Field>(arrayFields);
            if (nestedRecordFields.TryGetValue(root, out var recordChildren))
            {
                if (component.Any(binding => binding.Patterns.Count != 0 || binding.Deletes.Count != 0 ||
                    copiedInputs[binding].Any()) ||
                    sourceInputs.Length != 0 || copies != null ||
                    literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key)) ||
                    recordChildren.Any(child => InheritedObjectProperty(child.Key, c) ||
                        !valid.TryGetValue(child.Value, out var childRoot) || !layouts.ContainsKey(childRoot) ||
                        literals.Any(literal => literal.Value.Any(field => field.Name == child.Key &&
                            field.Storage != NestedRecordField && !(field.Storage == missingField &&
                                MlirCapturePlan.IsExplicitUndefined(field.Initializer, c)))) ||
                        assignments.Any(write => N(N(write).left).name == child.Key &&
                            (!nestedRecordWrites.TryGetValue(write, out var target) ||
                             valid.GetValueOrDefault(target) != childRoot)) ||
                        !optionalFields.TryAdd(child.Key, new(child.Key, 0, NestedRecordField, layouts[childRoot]))))
                    continue;
            }
            if (nestedFields.TryGetValue(root, out var children))
            {
                if (literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key)) ||
                    children.Any(child => InheritedObjectProperty(child.Key, c) || requiredByteFields.Contains(child.Key) ||
                    !valid.ContainsKey(child.Value) || !layouts.ContainsKey(valid[child.Value]) ||
                    literals.Any(literal => literal.Value.Any(field => field.Name == child.Key &&
                        !MatchesListInitializer(field, valid[child.Value]))) ||
                    optionalFields.ContainsKey(child.Key)))
                    continue;
                foreach (var child in children)
                    optionalFields.Add(child.Key, new(child.Key, 0, NestedListField, RowLayout: layouts[valid[child.Value]]));
            }
            foreach (int name in requiredByteFields)
                optionalFields.Add(name, new(name, 0, MlirCapturePlan.ByteViewStorage));
            var byteRecordFields = reads.Where(captures.ByteRecordFields.ContainsKey)
                .Select(read => captures.ByteRecordFields[read]).GroupBy(field => field.Name);
            bool validByteRecordFields = true;
            foreach (var group in byteRecordFields)
            {
                int name = group.Key;
                bool omittedInTuple = group.Any(field => field.TuplePattern != 0);
                var holders = group.SelectMany(field => field.Holders).ToHashSet();
                var values = group.SelectMany(field => field.Values).ToHashSet();
                if (!group.All(field => component.Any(binding => binding.Lexical?.Storage.symbol == field.Receiver) &&
                        (field.TuplePattern == 0 || tupleRecordAliases.GetValueOrDefault(field.Receiver) == field.TuplePattern)) ||
                    group.SelectMany(field => field.Indices).Any(index => !listAliasInputs.Contains(index) ||
                        !elementOrigins.TryGetValue(index, out var list) || !component.Contains(list)) ||
                    (group.Any(field => field.TuplePattern == 0) && !holders.SetEquals(literals.Select(literal => literal.Key))) ||
                    literals.Length == 0 ||
                    literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key) ||
                        literal.Value.Any(field => field.Name == name && (omittedInTuple || !values.Contains(field.Initializer)) &&
                            !MlirCapturePlan.IsExplicitUndefined(field.Initializer, c))) ||
                    assignments.Any(id => N(N(id).left).name == name) ||
                    component.Any(binding => binding.Deletes.Any(id => RecordReadName(N(N(id).left), c) == name)) ||
                    !optionalFields.TryAdd(name, new(name, 0, MlirCapturePlan.ByteRecordStorage)))
                {
                    validByteRecordFields = false;
                    break;
                }
            }
            if (!validByteRecordFields) continue;
            var selfFields = literals.SelectMany(literal => literal.Value).Where(field => field.Storage == SelfRecordField)
                .Select(field => field.Name).ToHashSet();
            var selfListFields = literals.SelectMany(literal => literal.Value).Where(field => field.Storage == SelfListField)
                .Select(field => field.Name).Where(name => children?.ContainsKey(name) != true).ToHashSet();
            bool recursive = selfFields.Count != 0 || selfListFields.Count != 0;
            if (!recursive && component.Any(binding => binding.HasDeletionHint)) continue;
            if (recursive && copies != null) continue;
            if (recursive && (selfFields.Overlaps(selfListFields) ||
                selfFields.Concat(selfListFields).Any(name => InheritedObjectProperty(name, c) || optionalFields.ContainsKey(name)) ||
                component.Any(binding => (binding.List == null && !binding.RecursiveListElements && !binding.NestedRecord &&
                    binding.Lexical is not { IsParameter: false } &&
                    !directRecordParameters.Contains(binding) && !directRecordResults.Contains(binding)) ||
                    HasMissingInputOtherThanTrackedReturn(binding) && !HasTrackedLocalUndefined(binding) ||
                    binding.List is { } list && list.Indices.Any(UnauditedListIndex) ||
                    binding.Patterns.Count != 0))) continue;
            bool droppedFields = false;
            // These closed records have no operation that can distinguish an unused own undefined field.
            if (!storedInTuple && !recursive && sourceInputs.Length == 0 &&
                literals.Any(literal => literal.Value.Any(field => field.Storage == missingField)) &&
                !literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key)) &&
                component.All(binding => binding.List == null && binding.Patterns.Count == 0))
            {
                var observed = reads.Select(id => RecordReadName(N(id), c))
                    .Concat(optionalScalarReads.Select(id => N(N(id).children).name))
                    .Concat(optionalListLengthReads.Select(id => N(N(id).children).name))
                    .Concat(assignments.Select(id => N(N(id).left).name))
                    .Concat(component.SelectMany(binding => binding.Deletes).Select(id => RecordReadName(N(N(id).left), c)))
                    .ToHashSet();
                var unused = literals.SelectMany(literal => literal.Value).GroupBy(field => field.Name)
                    .Where(fields => !observed.Contains(fields.Key) && fields.All(field => field.Storage == missingField &&
                        MlirCapturePlan.IsExplicitUndefined(field.Initializer, c)))
                    .Select(fields => fields.Key).ToHashSet();
                if (unused.Count != 0)
                {
                    droppedFields = true;
                    literals = literals.Select(literal => KeyValuePair.Create(literal.Key,
                        literal.Value.Where(field => !unused.Contains(field.Name)).ToArray())).ToArray();
                }
            }
            foreach (int name in selfFields) optionalFields.Add(name, new(name, 0, SelfRecordField));
            foreach (int name in selfListFields) optionalFields.Add(name, new(name, 0, SelfListField));
            var primitiveFields = literals.SelectMany(literal => literal.Value)
                .Where(field => field.Storage == primitiveField).Select(field => field.Name).ToHashSet();
            if (copies != null || sourceInputs.Length != 0)
                foreach (var group in literals.SelectMany(literal => literal.Value).Where(field => field.Storage != missingField)
                    .GroupBy(field => field.Name))
                    if (group.All(field => CopyScalar(field.Storage)) &&
                        group.Select(field => OptionalCopyStorage(field.Storage)).Distinct().Count() > 1)
                        primitiveFields.Add(group.Key);
            primitiveFields.UnionWith(assignments.Where(id => PrimitiveVisitorFieldWrite(N(id)))
                .Select(id => N(N(id).left).name));
            if (primitiveFields.Any(name => InheritedObjectProperty(name, c) || optionalFields.ContainsKey(name))) continue;
            if (component.Any(binding => binding.Literals.Values.SelectMany(fields => fields).Any(field =>
                field.Storage == emptyObjectInitializer && (storedInTuple || recursive || !primitiveFields.Contains(field.Name) ||
                    !InitializerOverwritten(binding, field.Name))))) continue;
            foreach (int name in primitiveFields) optionalFields.Add(name, new(name, 0, primitiveField));
            bool conflictingScalars = false;
            HashSet<int> optionalLiteralFields = null;
            bool hasDifferentLiteralRows = component.Any(binding => binding.List is { DifferentLiteralRows: true });
            bool typedNestedRowsDiffer = component.Any(binding => binding.RecursiveListElements) && literals.Length > 1 &&
                literals.Skip(1).Any(literal => !SameFieldLayout(literals[0].Value, literal.Value));
            var declaredRecordTypes = component.SelectMany(binding => new[]
                {
                    binding.RecordType,
                    binding.Lexical?.Storage.type ?? 0,
                    binding.Result == 0 ? 0 : N(get_symbol(binding.Result, c).function).type
                })
                .Where(type => type != 0 && get_type(type, c).kind == TypeKind.Shape)
                .Distinct().ToArray();
            var absentCallbackCalls = new List<int>();
            var nullableCallbackCalls = new List<int>();
            var nullableCallbackNames = new HashSet<int>();
            if (literals.Length != 0 && declaredRecordTypes.Length != 0 && sourceInputs.Length == 0 &&
                copies == null && assignments.Length == 0 &&
                component.All(binding => binding.Deletes.Count == 0 && binding.ComputedAssignments.Count == 0 &&
                    !binding.HasOtherValueInput && !binding.HasUntrackedMissingInput && !binding.HasNullInput &&
                    !binding.HasMissingInput && !binding.MayReceiveMissingRecord) &&
                literals.All(literal => !PrototypeCreations.ContainsKey(literal.Key) && N(literal.Key) is
                    { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false }) &&
                !(exposesObjectPrototype ??= MlirCapturePlan.MayExposeObjectPrototype(c)))
            {
                foreach (var group in reads.GroupBy(read => RecordReadName(N(read), c)))
                {
                    int name = group.Key;
                    if (name == 0 || optionalFields.ContainsKey(name) ||
                        InheritedObjectProperty(name, c) ||
                        declaredRecordTypes.Any(type =>
                        {
                            int member = field(type, name, c);
                            return member == 0 || !get_field(member, c).optional ||
                                get_field(member, c).callbackSignature == 0;
                        })) continue;
                    var supplied = literals.SelectMany(literal => literal.Value.Where(field => field.Name == name))
                        .ToArray();
                    var callable = supplied.Where(field => field.Storage == "!tsnet.clr_delegate").ToArray();
                    bool allAbsent = callable.Length == 0;
                    if (supplied.Any(field => field.Storage != "!tsnet.clr_delegate" &&
                            (field.Storage != missingField || !MlirCapturePlan.IsExplicitUndefined(field.Initializer, c))) ||
                        !allAbsent && (callable.Length >= literals.Length ||
                        callable[0] is not { CallbackSignature.symbol: not 0,
                            CallbackSignatureType: not 0 } firstCallback ||
                        callable.Any(field => field.CallbackSignature.symbol == 0 ||
                            field.CallbackSignatureType != firstCallback.CallbackSignatureType) ||
                        declaredRecordTypes.Any(type =>
                        {
                            int member = field(type, name, c);
                            return get_field(member, c).callbackSignature != firstCallback.CallbackSignatureType;
                        }))) continue;
                    var calls = new List<int>();
                    foreach (int read in group)
                    {
                        int call = captures.Parents.at(read);
                        if (incoming[call] != 1 || N(call) is not
                            { kind: NodeKind.OptionalChain, left: var callee, children: not 0,
                                constant: false, right: 0, third: 0, fourth: 0 } chain ||
                            callee != read || N(chain.children) is not
                            { kind: NodeKind.ChainCall, constant: true, next: 0 } ||
                            !IsDiscardedExpression(call, c, captures, incoming))
                        {
                            calls.Clear();
                            break;
                        }
                        calls.Add(call);
                    }
                    if (calls.Count != group.Count())
                        continue;
                    if (allAbsent)
                    {
                        optionalFields.Add(name, new(name, 0, "i1"));
                        absentCallbackCalls.AddRange(calls);
                    }
                    else
                    {
                        optionalFields.Add(name, callable[0] with { Initializer = 0 });
                        nullableCallbackNames.Add(name);
                        nullableCallbackCalls.AddRange(calls);
                    }
                }
            }
            // Different TypeScript views can share a CLR class when their declared
            // fields have the same storage, including edges back to the same tree.
            bool SharedRecursiveShape(int left, int right, HashSet<(int, int)> compared)
            {
                if (left == right) return true;
                var first = get_type(left, c);
                var second = get_type(right, c);
                if (first.kind != second.kind || first.defined != second.defined ||
                    first.name != second.name || first.flags != second.flags) return false;
                if (first.kind == TypeKind.Array)
                    return first.element != 0 && second.element != 0 &&
                        SharedRecursiveShape(first.element, second.element, compared);
                if (first.kind != TypeKind.Shape)
                    return first.kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String;
                if (!compared.Add((left, right))) return true;
                var members = new Dictionary<int, (int Type, bool Optional)>();
                for (int id = first.fields; id != 0; id = get_field(id, c).next)
                {
                    var member = get_field(id, c);
                    if (!members.TryAdd(member.name, (member.type, member.optional))) return false;
                }
                for (int id = second.fields; id != 0; id = get_field(id, c).next)
                {
                    var member = get_field(id, c);
                    if (!members.Remove(member.name, out var prior) || prior.Optional != member.optional ||
                        (get_type(member.type, c).kind is TypeKind.Any or TypeKind.Unknown
                            ? !declaredRecordTypes.Contains(left) || !declaredRecordTypes.Contains(right) ||
                              !(selfFields.Contains(member.name) || selfListFields.Contains(member.name) ||
                                primitiveFields.Contains(member.name)) ||
                              get_type(prior.Type, c).kind != get_type(member.type, c).kind
                            : !SharedRecursiveShape(prior.Type, member.type, compared))) return false;
                }
                return members.Count == 0;
            }
            bool compatibleDeclaredShapes = declaredRecordTypes.Length != 0 &&
                declaredRecordTypes.Skip(1).All(type =>
                    SharedRecursiveShape(declaredRecordTypes[0], type, []));
            bool typedRecursiveRows = recursive && compatibleDeclaredShapes &&
                literals.All(literal => N(literal.Key).kind == NodeKind.Object &&
                    literal.Value.All(field =>
                        !selfFields.Contains(field.Name) || field.Storage is SelfRecordField or missingField) &&
                    literal.Value.All(field =>
                        !selfListFields.Contains(field.Name) || field.Storage is SelfListField or missingField));
            if (hasDifferentLiteralRows || typedNestedRowsDiffer)
            {
                if (storedInTuple || recursive && !typedRecursiveRows || sourceInputs.Length != 0 || copies != null ||
                    component.Any(binding => binding.ComputedAssignments.Count != 0) ||
                    (exposesObjectPrototype ??= MlirCapturePlan.MayExposeObjectPrototype(c)) ||
                    literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key) ||
                        N(literal.Key) is not { kind: NodeKind.Object, left: 0, third: 0, fourth: 0, constant: false } ||
                        N(literal.Key).right != 0 && !HasLiteralDeletionHint(N(literal.Key), c)))
                    continue;
                // The nested-list check above already verified and installed the child slots.
                var rowFields = OptionalLiteralListFields(literals.Select(literal =>
                    literal.Value.Where(field => children?.ContainsKey(field.Name) != true &&
                        !selfFields.Contains(field.Name) && !selfListFields.Contains(field.Name) &&
                        !primitiveFields.Contains(field.Name) && !nullableCallbackNames.Contains(field.Name)).ToArray()).ToArray(), c);
                if (rowFields == null || rowFields.Keys.Any(optionalFields.ContainsKey)) continue;
                foreach (var (name, field) in rowFields) optionalFields.Add(name, field);
                optionalLiteralFields = [..rowFields.Keys];
            }
            // Infer missing pattern fields from the same closed literal inputs
            // that determine the record layout.
            if (literals.Length != 0 && sourceInputs.Length == 0 && copies == null && assignments.Length == 0 &&
                component.Any(binding => binding.Patterns.Count != 0) &&
                component.All(binding => binding.Deletes.Count == 0 && binding.ComputedAssignments.Count == 0) &&
                literals.All(literal => !PrototypeCreations.ContainsKey(literal.Key) &&
                    N(literal.Key) is { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false }))
            {
                var members = component.SelectMany(binding => binding.Patterns)
                    .Where(pattern => N(pattern).constant)
                    .SelectMany(pattern => Nodes(N(pattern).children))
                    .GroupBy(binding => RecordPatternKey(N(binding), c));
                foreach (var group in members)
                {
                    int name = group.Key;
                    if (name == 0 || optionalFields.ContainsKey(name) || InheritedObjectProperty(name, c)) continue;
                    var provided = literals.SelectMany(literal => literal.Value.Where(field => field.Name == name)).ToArray();
                    if (provided.Length == literals.Length && provided[0].Storage != missingField &&
                        provided.All(field => field.Storage == provided[0].Storage)) continue;
                    if (provided.Any(field => field.Storage == missingField && !MlirCapturePlan.IsExplicitUndefined(field.Initializer, c)))
                        continue;
                    var storages = provided.Where(field => field.Storage != missingField)
                        .Select(field => OptionalCopyStorage(field.Storage)).Distinct().ToArray();
                    if (storages.Length == 0)
                        storages = group.Select(binding => OptionalScalarStorage(N(binding))).Where(storage => storage != null)
                            .Distinct().ToArray();
                    if (storages is not [not null] || (exposesObjectPrototype ??= MlirCapturePlan.MayExposeObjectPrototype(c)))
                        continue;
                    optionalFields.Add(name, new(name, 0, storages[0]));
                    (optionalLiteralFields ??= []).Add(name);
                }
            }
            // Writes to ordinary list items are checked against the inferred field layout below.
            if (literals.Length != 0 && component.All(binding => binding.Patterns.Count == 0) &&
                (assignments.Length == 0 || component.All(binding => binding.List == null) ||
                    literals.All(literal => !PrototypeCreations.ContainsKey(literal.Key) &&
                        N(literal.Key) is { kind: NodeKind.Object, left: 0, third: 0, fourth: 0, constant: false } source &&
                        (source.right == 0 || recursive && HasLiteralDeletionHint(source, c)))))
            {
                var stringFields = literals.SelectMany(literal => literal.Value)
                    .Where(field => field.Storage is "!tsnet.string" or "!tsnet.optional_string")
                    .Select(field => field.Name).ToHashSet();
                // A field initialized in every row can use the optional string
                // slot even if some of its initializers are always defined.
                // Only recursive records and copies admit missing properties here.
                foreach (var group in literals.SelectMany(literal => literal.Value).GroupBy(field => field.Name))
                {
                    bool allRows = group.Count() == literals.Length;
                    if (primitiveFields.Contains(group.Key) || !stringFields.Contains(group.Key) || InheritedObjectProperty(group.Key, c) ||
                        group.Any(field => field.Storage != missingField &&
                            field.Storage is not ("!tsnet.string" or "!tsnet.optional_string")) ||
                        (!recursive && sourceInputs.Length == 0 && (!allRows ||
                            group.Any(field => field.Storage == missingField || field.Optional || field.OwnKeyFlag != 0))) ||
                        allRows && (group.All(field => field.Storage == "!tsnet.string") ||
                            group.All(field => field.Storage == "!tsnet.optional_string")))
                        continue;
                    optionalFields.TryAdd(group.Key, new(group.Key, 0, "!tsnet.optional_string"));
                }
                if (sourceInputs.Length != 0)
                    foreach (var group in literals.SelectMany(literal => literal.Value).GroupBy(field => field.Name))
                    {
                        string firstStorage = group.First().Storage;
                        if (group.Count() == literals.Length && firstStorage != missingField &&
                            group.All(field => field.Storage == firstStorage)) continue;
                        string storage = OptionalCopyStorage(group.FirstOrDefault(field => field.Storage != missingField)?.Storage);
                        if (storage is "!tsnet.number" or "!tsnet.optional_boolean" &&
                            group.All(field => CopyStorageFits(field.Storage, storage) || field.Storage == missingField))
                            optionalFields.TryAdd(group.Key, new(group.Key, 0, storage));
                    }
                var numberFields = literals.SelectMany(literal => literal.Value)
                    .Where(field => field.Storage is "f64" or "!tsnet.number").Select(field => field.Name).ToHashSet();
                var shortCircuits = component.SelectMany(binding => binding.ScalarShortCircuits).ToHashSet();
                foreach (int id in reads.Concat(assignments))
                {
                    var use = N(id);
                    bool write = use.kind == NodeKind.Assign;
                    if (write && !MlirCapturePlan.PlainAssignment(use, c)) continue;
                    int name = write ? N(use.left).name : RecordReadName(use, c);
                    if (primitiveFields.Contains(name)) continue;
                    string storage = OptionalScalarStorage(write ? N(use.right) : use);
                    bool stringWrite = write && CanWriteOptionalString(use.right) &&
                        (stringFields.Contains(name) || !MlirCapturePlan.IsExplicitUndefined(use.right, c));
                    bool mayWriteMissingString = stringWrite && !DefinedStringLiteral(use.right, c);
                    if (stringWrite) storage = "!tsnet.optional_string";
                    if (!write && (storage == null && stringFields.Contains(name) ||
                        use.type != 0 && get_type(use.type, c).kind == TypeKind.String))
                        storage = "!tsnet.optional_string";
                    if (!write && storage == null && HasStringFallback(id, shortCircuits) &&
                        assignments.All(assignment => N(N(assignment).left).name != name) &&
                        literals.All(literal => literal.Value.All(field => field.Name != name)))
                        storage = "!tsnet.optional_string";
                    // The comparison supplies a representation for a missing field.
                    // Every supplied value still has to match the selected layout.
                    if (!write && storage == null && (numberFields.Contains(name) || ComparedWithNumber(id) || HasNumericNullishFallback(id)))
                        storage = "!tsnet.number";
                    if (storage == null || name == 0 || arrayFields.ContainsKey(name) || InheritedObjectProperty(name, c) ||
                        !mayWriteMissingString &&
                        literals.All(literal => literal.Value.Any(field => field.Name == name && field.Storage != missingField))) continue;
                    if (!optionalFields.TryAdd(name, new(name, 0, storage)) && optionalFields[name].Storage != storage)
                    {
                        conflictingScalars = true;
                        break;
                    }
                }
            }
            if (conflictingScalars || literals.Any(literal => literal.Value.Any(field => field.Storage == missingField &&
                (!optionalFields.ContainsKey(field.Name) || !arrayFields.ContainsKey(field.Name) &&
                    !primitiveFields.Contains(field.Name) && N(field.Initializer).kind == NodeKind.Null)))) continue;
            var guardedFields = reads.Where(captures.GuardedRecordArrayTests.Contains).Select(read => N(read).name).ToHashSet();
            if (assignments.Any(id => projectedFields.Contains(N(N(id).left).name) || guardedFields.Contains(N(N(id).left).name)) ||
                projectedFields.Count != 0 && literals.Any(literal => literal.Value.Any(field => projectedFields.Contains(field.Name) &&
                    field.Storage == missingField && N(field.Initializer).kind == NodeKind.Null))) continue;
            var first = literals.Length == 0 ? Array.Empty<Field>() : literals[0].Value;
            var layout = optionalFields.Count == 0 ? first :
                first.Where(field => !optionalFields.ContainsKey(field.Name)).Concat(optionalFields.Values).ToArray();
            if (layout.Length == 0 && sourceInputs.Length == 0 || recursive && layout.Any(field =>
                field.Storage is not (SelfRecordField or SelfListField or "!tsnet.number" or "!tsnet.optional_boolean" or
                    "!tsnet.string" or "!tsnet.optional_string" or primitiveField)))
                continue;
            var fields = layout.ToDictionary(field => field.Name);
            if (optionalScalarReads.Length != 0 && (sourceInputs.Length != 0 ||
                optionalScalarReads.Any(id => !OwnRecordScalar(fields.GetValueOrDefault(N(N(id).children).name))))) continue;
            if (optionalListLengthReads.Length != 0 && (sourceInputs.Length != 0 ||
                optionalListLengthReads.Any(id => !fields.TryGetValue(N(N(id).children).name, out var field) ||
                    field.Storage != SelfListField && (field.Storage != NestedListField || field.RowLayout == null)))) continue;
            if (component.Any(binding => binding.Deletes.Any(id => !CanDeleteField(id, binding))))
                continue;

            bool CanDeleteField(int id, RecordBinding binding)
            {
                var member = N(N(id).left);
                if (!fields.TryGetValue(RecordReadName(member, c), out var field) ||
                    field.Storage is not (SelfRecordField or SelfListField) ||
                    RecursiveFieldDeletes.ContainsKey(id)) return false;
                var receiver = N(member.left);
                if (receiver.kind == NodeKind.Index && !HasBoundedFixedRecordIndex(binding.List, receiver, c))
                    return false;
                return !nullable.Contains(binding) || InPresentBranch(id, binding) ||
                    ProvePresentRecordRead(binding, member.left);
            }
            if (component.SelectMany(binding => binding.ScalarShortCircuits).Any(id =>
                get_type(N(N(id).right).type, c).kind != TypeKind.Boolean &&
                (!reads.Contains(N(id).right) || !fields.TryGetValue(RecordReadName(N(N(id).right), c), out var field) ||
                field.Storage is not ("f64" or "!tsnet.number" or "i1" or "!tsnet.optional_boolean" or
                    "!tsnet.string" or "!tsnet.optional_string")))) continue;
            if (component.Where(binding => binding.List != null).SelectMany(binding => binding.List.Sorts.Values)
                .Any(sort => sort.Reads.Any(read => !fields.TryGetValue(N(read).name, out var field) || field.Storage != "!tsnet.number"))) continue;
            int requiredCount = layout.Length - optionalFields.Count;
            if (literals.Any(literal => literal.Value.Count(field => !optionalFields.ContainsKey(field.Name)) != requiredCount ||
                literal.Value.Any(field => field.Storage is not (missingField or emptyObjectInitializer) &&
                    (!fields.TryGetValue(field.Name, out var expected) ||
                      field.Storage != expected.Storage &&
                     !((field.Initializer == 0 || optionalLiteralFields?.Contains(field.Name) == true) &&
                         CopyStorageFits(field.Storage, expected.Storage)) &&
                     !(field.Storage == SelfListField && expected.RowLayout != null) &&
                     (field.Storage != "!tsnet.string" || expected.Storage != "!tsnet.optional_string") &&
                     (expected.Storage != primitiveField || !CopyScalar(field.Storage)) &&
                     (!arrayFields.ContainsKey(field.Name) && !requiredByteFields.Contains(field.Name) ||
                         MlirCapturePlan.ViewStorageForArray(field.Storage) != expected.Storage)))))
                continue;
            if (reads.Any(id => !fields.TryGetValue(RecordReadName(N(id), c), out var field) || Reads.ContainsKey(id) ||
                (linkedInputs.ContainsKey(id) || recursiveListReceiverLinks.Contains(id)) &&
                    field.Storage != (recordReads.Contains(id) ? NestedRecordField : SelfRecordField) ||
                (recursiveFieldReads.Contains(id) ? field.Storage != SelfListField && field.RowLayout == null :
                    field.Storage == SelfListField && !IsTruthRead(id)) ||
                arrayFields.ContainsKey(RecordReadName(N(id), c)) && !captures.OwnedArrayRecordFields.ContainsKey(id) &&
                    !IsTruthRead(id) && BitwiseArrayOperand(id) == 0))
                continue;
            bool hasTrackedLocalUndefined = component.Any(HasTrackedLocalUndefined);
            bool UnsupportedMissingWrite(RecordBinding binding) => recursive
                ? HasMissingInputOtherThanTrackedReturn(binding) && !HasTrackedLocalUndefined(binding)
                : !hasNullInput && binding.Missing.Count != 0 && (!hasTrackedLocalUndefined ||
                    binding.HasMissingInput && (!IsMutableRecordLocal(binding) || binding.HasUntrackedMissingInput));
            // Class-owned lists always store references to the record being updated.
            if (assignments.Length != 0 &&
                (component.Any(binding => binding.Assignments.Count != 0 && binding.List is {} list &&
                     !classRecordListLayouts.ContainsKey(list.Literal) ||
                     UnsupportedMissingWrite(binding)) ||
                 assignments.Any(id => Writes.ContainsKey(id) || !nestedListWrites.Contains(id) &&
                     !(nestedRecordWrites.ContainsKey(id) &&
                       fields.GetValueOrDefault(N(N(id).left).name)?.Storage == NestedRecordField) &&
                     !captures.OwnedArrayRecordFields.ContainsKey(id) &&
                     !ScalarAssignmentFits(N(id), fields)))) continue;
            if (component.Any(binding => binding.ComputedAssignments.Count != 0 &&
                (UnsupportedMissingWrite(binding) || binding.ComputedAssignments.Values.SelectMany(keys => keys).Any(name =>
                    !fields.TryGetValue(name, out var field) || field.Storage is not ("!tsnet.number" or "f64") ||
                    field.Optional || field.OwnKeyFlag != 0 || optionalFields.ContainsKey(name) ||
                    InheritedObjectProperty(name, c))))) continue;
            if (component.Any(binding => binding.ComputedReads.Values.Any(keys =>
                NumericSelections(keys, name => fields.GetValueOrDefault(name)) == null))) continue;
            if (component.Any(binding => binding.Patterns.Count != 0))
            {
                bool listPatterns = component.Any(binding => binding.List != null);
                var missing = component.Where(binding => binding.Missing.Count != 0 || binding.HasImplicitUndefinedReturn).ToArray();
                // Only the present value flows from a guarded push into the list.
                if (missing.Length != 0 && (!listPatterns ||
                    missing.Any(binding => !MissingOnlyFromGuardedProducer(binding)) ||
                    nullable.Any(binding => binding.Patterns.Count != 0))) continue;
                if (listPatterns && component.Any(binding =>
                    binding.List != null && (binding.List.Sparse || binding.List.NullableItem != 0 ||
                        indexedSpreadInputs.ContainsKey(binding)) ||
                    binding.Patterns.Any(pattern => binding.Lexical is not { IsParameter: true } parameter ||
                        parameter.Source.right != pattern))) continue;
                if (!listPatterns && component.Any(binding => binding.Lexical?.IsParameter == true &&
                    binding.Patterns.Contains(binding.Lexical.Source.right) && nullable.Contains(binding))) continue;
                var selectedPatterns = new Dictionary<int, RecordPatternField[]>();
                foreach (int pattern in component.SelectMany(binding => binding.Patterns))
                {
                    if (MatchRecordPattern(pattern, fields, c, captures, names, declarations, incoming) is not {} fieldsToBind)
                    {
                        selectedPatterns = null;
                        break;
                    }
                    selectedPatterns.Add(pattern, fieldsToBind);
                }
                if (selectedPatterns == null) continue;
                patterns.Add(root, selectedPatterns);
            }

            LinkedRecordUses links = null;
            if (selfFields.Count != 0 || recordChildren != null)
            {
                var linkedReads = new List<int>();
                var linkedWrites = new List<int>();
                // A CLR missing reference can stand for undefined only when null cannot
                // enter this closed recursive field through a literal or another input.
                var selfFieldsWithoutNull = new HashSet<int>();
                if (!hasNullInput && sourceInputs.Length == 0 && copies == null &&
                    component.All(binding => !binding.HasOtherValueInput && binding.ComputedAssignments.Count == 0))
                    foreach (int name in selfFields)
                        if (!assignments.Any(id => N(N(id).left).name == name) &&
                            component.All(binding => binding.Literals.Values.All(literalFields =>
                                literalFields.Where(field => field.Name == name).All(field =>
                                    field.Storage == SelfRecordField &&
                                        component.Contains(Origin(field.Initializer) ?? SelfFieldReceiver(field.Initializer)) ||
                                    field.Storage == missingField &&
                                        (field.Initializer == 0 || N(field.Initializer).kind != NodeKind.Null)))))
                            selfFieldsWithoutNull.Add(name);
                links = new([], [], [], [], []);
                if (!CollectLinkedUses(reads, fields, linkedReads, linkedWrites, selfFieldsWithoutNull, links)) continue;
                root.Reads.AddRange(linkedReads);
                root.Assignments.AddRange(linkedWrites);
            }
            else if (reads.Any(linkedReceivers.Contains)) continue;

            // Destructuring and prototype construction keep their separately
            // selected field storage. Class fields also keep the element
            // storage already selected for their list signatures.
            if (literals.Length != 0 && !patterns.ContainsKey(root) &&
                !component.Any(binding => binding.List?.CopyMaps is { Count: > 0 }) &&
                !component.Any(binding => binding.List is {} list && classRecordListLayouts.ContainsKey(list.Literal)) &&
                !literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key)))
            {
                var writes = component.SelectMany(binding => binding.Assignments)
                    .Select(N).Select(write => (Name: N(write.left).name, Value: write.right))
                    .Concat(component.SelectMany(binding => binding.ComputedAssignments)
                        .SelectMany(write => write.Value.Select(name => (Name: name, Value: N(write.Key).right))))
                    .ToLookup(write => write.Name, write => write.Value);
                foreach (var field in layout.Where(field => field.Storage == "!tsnet.number" &&
                    !optionalFields.ContainsKey(field.Name) &&
                    literals.All(literal => literal.Value.Any(value =>
                        value.Name == field.Name && hasDefinedNumber(value.Initializer))) &&
                    writes[field.Name].All(hasDefinedNumber)).ToArray())
                {
                    var candidate = layout.Select(current => current.Name == field.Name
                        ? current with { Storage = "f64" }
                        : current).ToArray();
                    if (RecordMapsPreserveLayout(root, candidate, component)) layout = candidate;
                }
            }
            if (copies != null && copies.Values.SelectMany(fields => fields).Any(source =>
                layout.All(field => field.Name != source.Name || !CopyStorageFits(source.Storage, field.Storage)))) continue;
            if (sourceInputs.Where(sharedBaseInputs.Contains).SelectMany(input => provenBaseFields[input].Fields).Any(source =>
                layout.All(field => field.Name != source.Name || !CopyStorageFits(source.Storage, field.Storage)))) continue;
            if (sourceInputs.Length != 0)
            {
                // Probe-only fields such as an always-absent option are not
                // own properties of any source literal.
                var own = literals.SelectMany(literal => literal.Value).Select(field => field.Name).ToHashSet();
                var fieldsToCopy = layout.Where(field => own.Contains(field.Name)).ToArray();
                bool exactOwnKeys = copiedKeysExact && fieldsToCopy.Length == own.Count &&
                    literals.All(literal => literal.Value.Select(field => field.Name).ToHashSet().SetEquals(own));
                // Only audited scalar literal sources get presence flags. A copy result can
                // still provide the left-hand defaults, with no need to observe its key set.
                bool canTrackOwnKeys = !exactOwnKeys && copies == null && fieldsToCopy.Length == own.Count &&
                    sourceInputs.Any(tupleOverlays.Contains);
                if (canTrackOwnKeys)
                {
                    var reservedNames = layout.Select(field => field.Name).ToArray();
                    fieldsToCopy = fieldsToCopy.Select(field => literals.All(literal =>
                        literal.Value.Any(item => item.Name == field.Name)) ? field :
                        field with { OwnKeyFlag = NewOwnKeyFlag(field.Name, reservedNames) }).ToArray();
                    var flagged = fieldsToCopy.Where(field => field.OwnKeyFlag != 0).ToDictionary(field => field.Name);
                    layout = layout.Select(field => flagged.GetValueOrDefault(field.Name, field)).ToArray();
                }
                foreach (int input in sourceInputs)
                    if (sharedBaseInputs.Contains(input))
                    {
                        var proof = provenBaseFields[input];
                        copySourceFields.Add(input, (proof.Fields.Select(source => layout.First(field => field.Name == source.Name)).ToArray(),
                            proof.ExactOwnKeys));
                    }
                    else if (!copySourceFields.ContainsKey(input) && (!tupleOverlays.Contains(input) || exactOwnKeys || canTrackOwnKeys))
                        copySourceFields.Add(input, (fieldsToCopy, exactOwnKeys));
            }
            if (copies != null)
                foreach (var (argument, fieldsFromSource) in copies)
                    copiedFields.Add(argument, sharedBaseInputs.Contains(argument)
                        ? fieldsFromSource.Select(source => layout.First(field => field.Name == source.Name)).ToArray()
                        : fieldsFromSource);
            layout = SelectDenseStringListFields(layout);
            layout = layout.Select(field => field.Storage == MlirCapturePlan.StringArrayStorage
                ? field with { RawStringArraySlot = new RawStringArrayStorageChoice() } : field).ToArray();
            layouts.Add(root, layout);
            Field[] SelectDenseStringListFields(Field[] fields)
            {
                if (sourceInputs.Length != 0 || copies != null ||
                    !fields.Any(field => field.Storage == MlirCapturePlan.StringArrayStorage) ||
                    literals.Length == 0 || component.Any(binding => binding.HasDeletionHint ||
                        binding.ComputedAssignments.Count != 0 || binding.ComputedReads.Count != 0 ||
                        copiedInputs[binding].Any()) ||
                    literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key) ||
                        captures.RecordCopyCalls.ContainsKey(literal.Key))) return fields;
                var replacements = new Dictionary<int, Field>();
                foreach (var field in fields.Where(field => field.Storage == MlirCapturePlan.StringArrayStorage &&
                    !field.Optional && field.OwnKeyFlag == 0 && field.ArraySlot == 0 && field.MethodSymbol == 0))
                {
                    var literalFields = literals.Select(literal => literal.Value.Where(item => item.Name == field.Name).ToArray())
                        .ToArray();
                    if (literalFields.Any(items => items.Length != 1)) continue;
                    var initializers = literalFields.Select(items => items[0]).ToArray();
                    if (initializers.Any(item => !FreshEmptyStringArray(item.Initializer)) ||
                        component.Any(binding => binding.Assignments.Any(id => N(N(id).left).name == field.Name) ||
                            binding.Deletes.Any(id => RecordReadName(N(N(id).left), c) == field.Name)) ||
                        fieldPredicates.Values.Concat(predicateCandidates.Values)
                            .Concat(literalLists.SelectMany(list => list.Predicates?.Values ?? Enumerable.Empty<RecordPredicate>()))
                            .Any(PredicateUsesField)) continue;

                    // Predicate plans may receive this record through a structural type
                    // before their source binding is connected to this layout.
                    bool PredicateUsesField(RecordPredicate predicate) =>
                        predicate.Children.Any(child =>
                            RecordReadName(N(child.Source), c) == field.Name ||
                            child.Records != null && PredicateUsesField(child.Records));

                    bool FreshEmptyStringArray(int initializer)
                    {
                        int array = initializer == 0 ? 0 : StringArrayFieldLiteral(initializer);
                        return array != 0 && N(array).children == 0;
                    }

                    var pushes = new List<int>();
                    var lengths = new List<int>();
                    var indices = new List<int>();
                    var fieldReads = component.SelectMany(binding => binding.Reads)
                        .Where(read => RecordReadName(N(read), c) == field.Name).ToArray();
                    if (fieldReads.Length == 0) continue;
                    bool validUses = true;
                    foreach (int read in fieldReads)
                    {
                        int useId = captures.Parents.at(read);
                        if (incoming[read] != 1 || useId == 0 || incoming[useId] != 1 || N(useId).left != read)
                        {
                            validUses = false;
                            break;
                        }
                        var use = N(useId);
                        if (use is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } &&
                            is_text(use.name, "length", c) && ReadOnlyUse(useId, c, captures.Parents))
                        {
                            lengths.Add(useId);
                            continue;
                        }
                        if (use is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } &&
                            is_text(use.name, "push", c))
                        {
                            int callId = captures.Parents.at(useId);
                            if (callId != 0 && incoming[callId] == 1 &&
                                N(callId) is { kind: NodeKind.Call, left: var callee, right: 0, third: 0, fourth: 0 } call &&
                                callee == useId && Nodes(call.children).All(argument =>
                                    N(argument).kind != NodeKind.Spread && N(argument).type != 0 &&
                                    get_type(N(argument).type, c).kind == TypeKind.String))
                            {
                                pushes.Add(callId);
                                continue;
                            }
                        }
                        if (use is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
                            N(use.right).type != 0 && get_type(N(use.right).type, c).kind == TypeKind.Number &&
                            ReadOnlyUse(useId, c, captures.Parents))
                        {
                            indices.Add(useId);
                            continue;
                        }
                        validUses = false;
                        break;
                    }
                    if (!validUses) continue;
                    replacements.Add(field.Name, field with { Storage = DenseStringListStorage });
                    DenseStringListPushes.UnionWith(pushes);
                    DenseStringListLengths.UnionWith(lengths);
                    DenseStringListIndices.UnionWith(indices);
                }
                return replacements.Count == 0 ? fields :
                    fields.Select(field => replacements.GetValueOrDefault(field.Name, field)).ToArray();
            }
            if (absentCallbackCalls.Count != 0)
                pendingAbsentCallbackCalls.Add(root, absentCallbackCalls.ToArray());
            if (nullableCallbackCalls.Count != 0)
                pendingNullableCallbackCalls.Add(root, nullableCallbackCalls.ToArray());
            if (links != null) linkedUses.Add(root, links);
            if (droppedFields)
                foreach (var (id, literalFields) in literals) projectedLiterals.Add(id, literalFields);
            nullableBindings.UnionWith(nullable);
            foreach (int id in reads)
                if (arrayFields.ContainsKey(RecordReadName(N(id), c)) && IsTruthRead(id)) arrayTruthReads.Add(id);
            foreach (var binding in component) valid.Add(binding, root);
        }

        static bool CopyStorageFits(string source, string destination) =>
            source == destination || destination != null && OptionalCopyStorage(source) == destination ||
            destination == primitiveField && CopyScalar(source);

        static bool CopyScalar(string storage) => storage == primitiveField || OptionalCopyStorage(storage) != null;

        static string JoinCopyStorage(string first, string second)
        {
            if (first == null || second == null) return null;
            if (CopyStorageFits(first, second)) return second;
            if (CopyStorageFits(second, first)) return first;
            return CopyScalar(first) && CopyScalar(second) ? primitiveField : null;
        }

        bool MatchesListInitializer(Field field, RecordBinding elements)
        {
            int initializer = field.Initializer;
            if (field.Storage == NestedListField)
                return listFieldInitializers.TryGetValue(initializer, out var input) &&
                    valid.GetValueOrDefault(input.Source) == elements;
            return field.Storage == SelfListField && (N(initializer).children == 0 ||
                nestedListOwners.ContainsKey(initializer) &&
                valid.GetValueOrDefault(recursiveLiterals[initializer]) == elements);
        }

        void ConnectSourceListWrites()
        {
            var stores = listOrigins.Where(origin => origin.List.Flow is { FieldStores.Count: > 0 }).ToArray();
            if (stores.Length == 0) return;
            var owners = CollectLayoutComponents().Components.SelectMany(component => component)
                .SelectMany(owner => owner.Assignments.Select(id => (Id: id, Owner: owner)))
                .ToLookup(pair => pair.Id, pair => pair.Owner);
            foreach (var source in stores)
            {
                foreach (int id in source.List.Flow.FieldStores)
                {
                    var destination = owners[id].Take(2).ToArray();
                    if (destination.Length != 1 ||
                        FindFieldThroughAliases(destination[0], N(N(id).left).name, nestedElements) is not {} child ||
                        !sourceListWrites.TryAdd(id, (source, destination[0])))
                    {
                        source.Unsupported = true;
                        continue;
                    }
                    Connect(source, child);
                    nestedListWrites.Add(id);
                }
            }
        }

        int NewOwnKeyFlag(int field, int[] reservedNames)
        {
            int index = 0;
            string name;
            do
            {
                name = "__tsnet_own_" + field.ToString(CultureInfo.InvariantCulture) +
                    "_" + (index++).ToString(CultureInfo.InvariantCulture);
            }
            while (reservedNames.Any(fieldName => is_text(fieldName, name, c)));
            if (ownKeyFlagNames.TryGetValue(name, out int existing)) return existing;
            var bytes = Encoding.UTF8.GetBytes(name);
            int start = c.source.length();
            c.source.append(bytes);
            int flag = source_text(start, bytes.Length, c);
            ownKeyFlagNames.Add(name, flag);
            return flag;
        }

        (List<List<RecordBinding>> Components, Dictionary<RecordBinding, int> Ids) CollectLayoutComponents()
        {
            var components = new List<List<RecordBinding>>();
            var componentIds = new Dictionary<RecordBinding, int>();
            foreach (var root in copySources.Values.Where(binding => binding != null)
                         .Concat(bindings.Values).Concat(results.Values).Concat(listOrigins).Concat(recursiveElements.Values)
                         .Concat(nestedElements.Values).Concat(nestedRecords.Values))
            {
                int index = components.Count;
                if (!componentIds.TryAdd(root, index)) continue;
                var component = new List<RecordBinding> { root };
                for (int i = 0; i < component.Count; i++)
                    foreach (var other in component[i].Connected)
                        if (componentIds.TryAdd(other, index)) component.Add(other);
                components.Add(component);
            }
            return (components, componentIds);
        }

        void ResolveNestedFieldLayouts()
        {
            if (nestedElements.Count == 0 && nestedRecords.Count == 0 && possibleInitializedFields.Count == 0) return;
            // Aliases of the same field must agree on its element layout. Merging those
            // layouts can also merge owners of other fields, so finish all merges first.
            while (true)
            {
                var (components, ids) = CollectLayoutComponents();
                var groups = nestedElements.GroupBy(entry => (Component: ids[entry.Key.Owner], entry.Key.Name)).ToArray();
                var recordGroups = nestedRecords.GroupBy(entry =>
                    (Component: ids[entry.Key.Owner], entry.Key.Name)).ToArray();
                bool merged = false;
                foreach (var group in groups.Concat(recordGroups))
                {
                    var inputs = group.Select(entry => entry.Value).DistinctBy(binding => ids[binding]).ToArray();
                    foreach (var input in inputs.Skip(1))
                    {
                        Connect(inputs[0], input);
                        merged = true;
                    }
                }
                if (merged) continue;
                if (possibleInitializedFields.Count != 0)
                {
                    foreach (var (key, candidate) in possibleInitializedFields.ToArray())
                    {
                        if (FindFieldThroughAliases(key.Owner, key.Name, initializedFields) is not {} elements) continue;
                        Connect(candidate, elements);
                        possibleInitializedFields.Remove(key);
                        merged = true;
                    }
                    if (merged) continue;
                    foreach (var (key, candidate) in possibleInitializedFields)
                    {
                        selfListProjections.Add(key);
                        Connect(candidate, RecursiveElements(key.Owner));
                    }
                    possibleInitializedFields.Clear();
                    continue;
                }
                foreach (var group in recordGroups.GroupBy(field => field.Key.Component))
                {
                    var fields = group.ToDictionary(field => field.Key.Name, field => field.First().Value);
                    foreach (var binding in components[group.Key]) nestedRecordFields.Add(binding, fields);
                }
                var returnedSelfLists = new HashSet<(int Component, int Name)>();
                foreach (var (initializer, (source, owner)) in listFieldInitializers)
                {
                    if (owner == null || ids[owner] != ids[source]) continue;
                    int property = captures.Parents.at(initializer);
                    int name = N(property).name;
                    int literal = captures.Parents.at(property);
                    if (!nestedElements.TryGetValue((owner, name), out var elements) || ids[elements] != ids[owner] ||
                        !owner.Literals.TryGetValue(literal, out var fields)) continue;
                    int index = Array.FindIndex(fields, field => field.Name == name &&
                        field.Initializer == initializer && field.Storage == NestedListField);
                    if (index < 0) continue;

                    // The list's elements share the enclosing row layout.
                    // Preserve the original list-producing expression for emission.
                    var recursiveFields = (Field[])fields.Clone();
                    recursiveFields[index] = fields[index] with { Storage = SelfListField };
                    owner.Literals[literal] = recursiveFields;
                    returnedSelfLists.Add((ids[owner], name));
                    returnedSelfListInitializers.Add(initializer);
                }
                var byComponent = groups.Where(group => !returnedSelfLists.Contains(group.Key))
                    .ToLookup(group => group.Key.Component);
                foreach (var group in byComponent)
                {
                    var fields = group.ToDictionary(field => field.Key.Name, field => field.First().Value);
                    foreach (var binding in components[group.Key])
                    {
                        nestedFields.Add(binding, fields);
                        if (fields.Keys.Any(name => selfListProjections.Contains((binding, name)) &&
                            !distinctNestedListFields.Contains((binding, name))))
                            binding.Unsupported = true;
                        foreach (int id in binding.Assignments)
                        {
                            var write = N(id);
                            int name = N(write.left).name;
                            if (!fields.TryGetValue(name, out var child) || incoming[write.right] != 1 ||
                                N(write.right) is not { kind: NodeKind.Array, left: 0, right: 0, third: 0,
                                    fourth: 0, children: 0, constant: false } ||
                                !captures.DiscardedAssignment(id, c, incoming)) continue;
                            recursiveLiterals.Add(write.right, child);
                            nestedListOwners.Add(write.right, binding);
                            nestedListWrites.Add(id);
                        }
                    }
                }
                foreach (var (owner, field) in emptyListFields)
                {
                    var child = nestedFields.GetValueOrDefault(owner)?.GetValueOrDefault(field.Name);
                    recursiveLiterals.Add(field.Initializer, child ?? RecursiveElements(owner));
                    if (child != null) nestedListOwners.Add(field.Initializer, owner);
                }
                foreach (var (literal, (owner, name)) in listLiteralFields)
                    if (nestedFields.GetValueOrDefault(owner)?.ContainsKey(name) == true)
                        nestedListOwners.Add(literal, owner);
                return;
            }
        }

        IEnumerable<List<RecordBinding>> LayoutOrder()
        {
            var (components, componentIds) = CollectLayoutComponents();
            if (copySources.Count == 0 && nestedFields.Count == 0 && nestedRecordFields.Count == 0)
            {
                foreach (var component in components) yield return component;
                yield break;
            }

            var dependents = Enumerable.Range(0, components.Count).Select(_ => new List<int>()).ToArray();
            var waiting = new int[components.Count];
            var ready = new PriorityQueue<int, int>();
            for (int index = 0; index < components.Count; index++)
            {
                var sources = new HashSet<int>();
                if (nestedFields.TryGetValue(components[index][0], out var children))
                    foreach (var child in children.Values)
                        if (sources.Add(componentIds[child])) dependents[componentIds[child]].Add(index);
                if (nestedRecordFields.TryGetValue(components[index][0], out var records))
                    foreach (var child in records.Values)
                        if (sources.Add(componentIds[child])) dependents[componentIds[child]].Add(index);
                foreach (int initializer in components[index].SelectMany(binding => binding.Literals.Keys))
                    if (captures.RecordCopyCalls.TryGetValue(initializer, out var copy))
                        foreach (int argument in copy.Inputs)
                            if (!copySourceFields.ContainsKey(argument) && copySources.TryGetValue(argument, out var input) && input != null &&
                                componentIds.TryGetValue(input, out int source))
                            {
                                if (source == index && provenBaseFields.ContainsKey(argument)) sharedBaseInputs.Add(argument);
                                else if (sources.Add(source)) dependents[source].Add(index);
                            }
                waiting[index] = sources.Count;
                if (waiting[index] == 0) ready.Enqueue(index, index);
            }

            // A dependency cycle has no finite source layout.
            while (ready.TryDequeue(out int index, out _))
            {
                yield return components[index];
                foreach (int dependent in dependents[index])
                    if (--waiting[dependent] == 0) ready.Enqueue(dependent, dependent);
            }
        }

        // These layouts can differ, but a call or holder needs all of its layouts.
        var owners = listOrigins.Where(binding => binding.List.Owner != null)
            .GroupBy(binding => binding.List.Owner).ToArray();
        var layoutGroups = callbackRecords.Values.Cast<IEnumerable<RecordBinding>>().Concat(owners)
            .Concat(nestedRecordFields.Select(entry => entry.Value.Values.Append(entry.Key))).ToArray();
        bool HasLayout(RecordBinding binding) => valid.TryGetValue(binding, out var root) && layouts.ContainsKey(root);
        bool changed;
        do
        {
            changed = false;
            foreach (var group in layoutGroups)
            {
                if (group.All(HasLayout)) continue;
                foreach (var record in group)
                    if (valid.TryGetValue(record, out var root)) changed |= layouts.Remove(root);
            }
            foreach (var (owner, children) in nestedFields)
                if (valid.TryGetValue(owner, out var root) && children.Values.Any(child => !HasLayout(child)))
                    changed |= layouts.Remove(root);
        }
        while (changed);

        foreach (var (root, calls) in pendingAbsentCallbackCalls)
            if (layouts.ContainsKey(root)) AbsentOptionalCallbackCalls.UnionWith(calls);
        foreach (var (root, calls) in pendingNullableCallbackCalls)
            if (layouts.ContainsKey(root)) NullableOptionalCallbackCalls.UnionWith(calls);

        var linkedComparisonOperands = new Dictionary<int, Field[]>();
        foreach (var (root, links) in linkedUses)
        {
            if (!HasLayout(root)) continue;
            RecordAssertions.UnionWith(links.Assertions);
            RecursiveRecordReads.UnionWith(links.Assertions);
            foreach (var (read, field) in links.Reads)
            {
                Reads.Add(read, field);
                if (field.Storage is SelfRecordField or NestedRecordField) RecursiveRecordReads.Add(read);
            }
            foreach (var (read, selection) in links.Selections)
            {
                // The enclosing layout may have promoted numeric fields since the linked use was validated.
                var selected = selection.Self
                    ? selection.Fields.Select(field => layouts[valid[root]].First(current => current.Name == field.Name)).ToArray()
                    : selection.Fields;
                PublishSelection(read, selected);
            }
            foreach (var (operand, layout) in links.ComparisonOperands)
                linkedComparisonOperands.Add(operand, layout);
            foreach (var (comparison, missing) in links.MissingComparisons)
            {
                var layout = layouts[valid[root]];
                if (!MissingRecords.TryAdd(missing, layout) && !SameFieldLayout(MissingRecords[missing], layout))
                    throw new InvalidOperationException("Conflicting recursive record comparison layouts");
                RecordComparisons.Add(comparison);
            }
        }
        foreach (var (operand, layout) in linkedComparisonOperands)
        {
            int id = captures.Parents.at(operand);
            var comparison = N(id);
            if (comparison.left == operand && linkedComparisonOperands.GetValueOrDefault(comparison.right) == layout)
                RecordComparisons.Add(id);
        }

        foreach (var (root, layout) in layouts)
            foreach (var field in DenseRecordStringFields(root, layout, requireDenseRows: true))
                DenseStringArrayFieldReads.UnionWith(field.Reads);

        IEnumerable<(int Name, int[] Reads)> DenseRecordStringFields(RecordBinding root, Field[] layout,
            bool requireDenseRows, bool allowMaps = false, IEnumerable<RecordBinding> componentOverride = null,
            bool publishReads = true)
        {
            if (!layout.Any(field => field.Storage == MlirCapturePlan.StringArrayStorage) ||
                layout.Any(field => field.RowLayout != null || field.Storage is SelfRecordField or SelfListField))
                yield break;
            // Candidate layout probes pass their component before it is added to valid.
            IEnumerable<RecordBinding> component;
            if (componentOverride != null) component = componentOverride;
            else
            {
                layoutComponents ??= valid.ToLookup(entry => entry.Value, entry => entry.Key);
                component = layoutComponents[root];
            }
            if (component.Any(binding => binding.List != null ||
                    binding.Patterns.Count != 0 || binding.StoredInTuple || binding.HasDeletionHint ||
                    copiedInputs[binding].Any()) ||
                requireDenseRows && component.Any(binding => binding.RecursiveListElements) && !DensePredicateLayout(root, allowMaps))
                yield break;
            var literals = component.SelectMany(binding => binding.Literals).ToArray();
            if (literals.Length == 0 || literals.Any(literal => PrototypeCreations.ContainsKey(literal.Key) ||
                captures.RecordCopyCalls.ContainsKey(literal.Key) || N(literal.Key).kind != NodeKind.Object))
                yield break;
            stringDensity ??= new DenseStringArrayProof(c, captures, names, declarations, incoming);
            foreach (var field in layout.Where(field => field.Storage == MlirCapturePlan.StringArrayStorage))
            {
                if (component.Any(binding => binding.Assignments.Concat(binding.Deletes)
                    .Any(write => RecordReadName(N(N(write).left), c) == field.Name))) continue;
                var reads = component.SelectMany(binding => binding.Reads)
                    .Where(read => RecordReadName(N(read), c) == field.Name).ToArray();
                if (reads.All(stringDensity.FieldReadPreservesDensity) &&
                    literals.All(literal => literal.Value.Any(initializer => initializer.Name == field.Name &&
                        stringDensity.IsDenseFieldInitializer(initializer.Initializer))))
                {
                    if (publishReads)
                        foreach (int read in reads) captures.RequireReadOnlyLocalStringArgument(read);
                    yield return (field.Name, reads);
                }
            }
        }

        bool RecordMapsPreserveLayout(RecordBinding root, Field[] candidate,
            IReadOnlyCollection<RecordBinding> component)
        {
            // Map plans are published after record layouts are finalized. Probe
            // each consumer now so a field is promoted only if every map can
            // be replanned with the same output layout.
            foreach (var (call, _) in fieldMaps)
            {
                if (!recursiveUses.TryGetValue(call, out var use) ||
                    (valid.TryGetValue(use.Elements, out var mapRoot) ? mapRoot != root : !component.Contains(use.Elements)))
                    continue;
                var denseFields = DenseRecordStringFields(root, candidate, requireDenseRows: false,
                        componentOverride: component, publishReads: false)
                    .Select(field => field.Name).ToHashSet();
                if (PlanRecordMap(call, c, captures, names, declarations, incoming, null, candidate, denseFields)
                        is not { } map || !SameFieldLayout(candidate, map.Fields))
                    return false;
            }
            return true;
        }

        if (copySources.Any(entry => !copySourceFields.ContainsKey(entry.Key) ||
            entry.Value == null || !HasLayout(entry.Value)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A copied tuple record needs a proven plain layout.");

        foreach (var (literal, spread) in recordSpreads)
        {
            if (!HasLayout(spread.Owner)) continue;
            if (!HasLayout(spread.Source))
                throw new MlirTypedRejectionException("Dynamic code is disabled. An object spread needs a proven record source.");
            var source = layouts[valid[spread.Source]];
            var destination = layouts[valid[spread.Owner]];
            var proven = provenBaseFields[spread.SourceExpression].Fields;
            if (source.Length != proven.Length || source.Any(field =>
                    !CopyScalar(field.Storage) || field.Optional || field.OwnKeyFlag != 0 ||
                    !proven.Any(candidate => candidate.Name == field.Name &&
                        CopyStorageFits(field.Storage, candidate.Storage))) ||
                source.Any(field => destination.All(target => target.Name != field.Name ||
                    !CopyStorageFits(field.Storage, target.Storage))))
                throw new MlirTypedRejectionException("Dynamic code is disabled. An object spread needs exact data fields.");
            RecordInitializers[literal] = RecordInitializers[literal].Select(step =>
                step.SpreadSource == 0
                    ? step.Field == null ? step : step with
                    {
                        Field = destination.Single(actual => actual.Name == step.Field.Name)
                    }
                    : step with
                {
                    SkipMissingSpread = N(step.SpreadSource).kind == NodeKind.Property,
                    SpreadFields = step.SpreadFields.Select(field => source.Single(actual => actual.Name == field.Name)).ToArray(),
                    FieldsToCopy = step.FieldsToCopy?.Select(field => source.Single(actual => actual.Name == field.Name)).ToArray()
                }).ToArray();
        }

        foreach (var (id, (source, owner)) in sourceListWrites)
        {
            if (!HasLayout(source)) continue;
            int name = N(N(id).left).name;
            if (!HasLayout(owner) ||
                layouts[valid[owner]].FirstOrDefault(field => field.Name == name) is not
                    { Storage: "!tsnet.clr_record_list", RowLayout: {} rows } ||
                !SameFieldLayout(rows, layouts[valid[source]]))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A list assignment needs a proven field layout.");
        }
        foreach (var (initializer, (source, owner)) in listFieldInitializers)
        {
            if (!HasLayout(source)) continue;
            int name = N(captures.Parents.at(initializer)).name;
            var field = owner != null && HasLayout(owner)
                ? layouts[valid[owner]].FirstOrDefault(field => field.Name == name) : null;
            if (field?.Storage == SelfListField ? valid[owner] != valid[source] :
                field?.RowLayout is not {} rows || !SameFieldLayout(rows, layouts[valid[source]]))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A list initializer needs a proven field layout.");
        }
        foreach (var (read, source, owner) in listFieldArguments)
        {
            if (!HasLayout(source)) continue;
            if (!HasLayout(owner) || layouts[valid[owner]].FirstOrDefault(field => field.Name == N(read).name) is not
                { RowLayout: {} rows, Optional: false, OwnKeyFlag: 0 } || !SameFieldLayout(rows, layouts[valid[source]]))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A list argument needs a present typed field.");
        }

        if (mappedListHolders.Count != mappedListFields.Count)
            throw new MlirTypedRejectionException("Dynamic code is disabled. A mapped list must initialize a typed record field.");
        ILookup<RecordBinding, MappedListHolder> holdersByOwner = null;
        var completeSpreadSources = new HashSet<(RecordBinding, Field[], int)>();
        foreach (var (id, holder) in mappedListHolders)
        {
            if (!HasLayout(holder.Owner))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A mapped list holder needs a proven record layout.");
            var root = valid[holder.Owner];
            var layout = layouts[root];
            var field = layout.SingleOrDefault(field => field.Name == holder.Field);
            bool missingSource = nullableBindings.Contains(holder.Source);
            int receiver = MlirCapturePlan.MethodReceiver(N(holder.Value), "map", c);
            bool sameSource = N(receiver) is
                { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } access &&
                access.name == holder.Field && N(access.left) is { kind: NodeKind.Name } name &&
                name.symbol == N(holder.Spread).symbol;
            if (field?.RowLayout == null || layout.Any(field => field.Optional || field.OwnKeyFlag != 0 ||
                    field.MethodSymbol != 0 || field.Storage is SelfRecordField or SelfListField) ||
                missingSource && !sameSource ||
                !CompleteSpreadSource(holder.Source, layout, holder.Field))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A mapped list holder needs a complete spread source.");
            AddRecordLiteral(id, layout);
            var overriddenFields = holder.Overrides.Select(item => item.Name).Append(holder.Field).ToHashSet();
            var initializers = new List<LiteralInitializer>
            {
                new(null, SpreadSource: holder.Spread,
                    SpreadFields: layout.Where(item => !overriddenFields.Contains(item.Name)).ToArray(),
                    SkipMissingSpread: missingSource)
            };
            for (int property = N(id).children; property != 0; property = N(property).next)
            {
                if (N(property).kind == NodeKind.Spread) continue;
                var syntax = N(property);
                if (syntax.name == holder.Field)
                {
                    initializers.Add(new(field with { Initializer = syntax.left }));
                    continue;
                }
                var explicitField = holder.Overrides.Single(item => item.Name == syntax.name &&
                    item.Initializer == syntax.left);
                var targetField = layout.Single(item => item.Name == explicitField.Name);
                initializers.Add(new(targetField with { Initializer = explicitField.Initializer }));
            }
            RecordInitializers.Add(id, initializers.ToArray());
        }

        bool CompleteSpreadSource(RecordBinding source, Field[] layout, int overwritten)
        {
            if (completeSpreadSources.Contains((source, layout, overwritten))) return true;
            holdersByOwner ??= mappedListHolders.Values.ToLookup(holder => holder.Owner);
            var pending = new Queue<RecordBinding>();
            var grounded = new Queue<RecordBinding>();
            var checkedSources = new HashSet<RecordBinding> { source };
            var dependents = new Dictionary<RecordBinding, List<RecordBinding>>();
            pending.Enqueue(source);
            while (pending.TryDequeue(out var record))
            {
                if (completeSpreadSources.Contains((record, layout, overwritten)))
                {
                    grounded.Enqueue(record);
                    continue;
                }
                if (!HasLayout(record) || record.HasNullInput || record.HasMissingInput ||
                    record.Optional != null || record.HasDeletionHint || record.Deletes.Count != 0 ||
                    untrackedSpreadInputs.Contains(record)) return false;
                foreach (var (literal, inputs) in record.Literals)
                {
                    // The ordinary record analysis may drop unobserved own undefined fields.
                    var fields = projectedLiterals.GetValueOrDefault(literal, inputs);
                    if (N(literal).kind != NodeKind.Object || PrototypeCreations.ContainsKey(literal) ||
                        layout.Any(field => field.Name != overwritten && field.Storage != "!tsnet.optional_string" &&
                            !fields.Any(item => item.Name == field.Name && item.Storage != missingField))) return false;
                }
                if (record.Literals.Count != 0) grounded.Enqueue(record);
                foreach (var input in record.ValueInputs.Concat(indexedSpreadInputs.GetValueOrDefault(record) ?? [])
                    .Concat(holdersByOwner[record].Select(holder => holder.Source)))
                {
                    if (checkedSources.Add(input)) pending.Enqueue(input);
                    if (!dependents.TryGetValue(input, out var users)) dependents.Add(input, users = []);
                    users.Add(record);
                }
            }
            // Assigning a copy back to its source variable forms a cycle. Every
            // producer still needs a path back to a validated literal record.
            var reached = new HashSet<RecordBinding>();
            while (grounded.TryDequeue(out var record))
                if (reached.Add(record) && dependents.TryGetValue(record, out var users))
                    foreach (var user in users) grounded.Enqueue(user);
            if (reached.Count != checkedSources.Count) return false;
            foreach (var record in reached) completeSpreadSources.Add((record, layout, overwritten));
            return true;
        }

        if (ClosureRecordSnapshots.Values.Any(symbol => !bindings.TryGetValue(symbol, out var binding) || !HasLayout(binding)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A returned object's record field needs a proven typed layout.");

        // The field slot is assigned before enclosing record layouts are built.
        // Selecting it here changes their CLR field type without rewriting
        // previously planned nested layouts or spread sources.
        var rawStringRecordMaps = new Dictionary<int, RecordMap>();
        foreach (var (call, result) in fieldMaps)
        {
            if (!recursiveUses.TryGetValue(call, out var use) || !valid.TryGetValue(use.Elements, out var root) ||
                !layouts.TryGetValue(root, out var layout)) continue;
            layoutComponents ??= valid.ToLookup(entry => entry.Value, entry => entry.Key);
            var component = layoutComponents[root].ToArray();
            if (fieldMaps.Count(entry => valid.GetValueOrDefault(entry.Value.Output) == root) != 1 ||
                component.Any(binding => binding.ComputedReads.Count != 0 || binding.ComputedAssignments.Count != 0 ||
                    binding.Patterns.Count != 0 || binding.StoredInTuple || binding.HasOtherValueInput ||
                    binding.Deletes.Count != 0 || binding.Assignments.Count != 0 ||
                    binding.ReceiverAssertions.Count != 0 || binding.ScalarShortCircuits.Count != 0 ||
                    copiedInputs[binding].Any()) ||
                recursiveUses.Any(entry => valid.GetValueOrDefault(entry.Value.Elements) == root &&
                    (fieldPredicates.ContainsKey(entry.Key) || fieldFilters.ContainsKey(entry.Key))))
                continue;
            var denseFields = DenseRecordStringFields(root, layout, requireDenseRows: false)
                .Select(field => field.Name).ToHashSet();
            if (denseFields.Count == 0 || PlanRecordMap(call, c, captures, names, declarations, incoming,
                    null, layout, denseFields) is not {} map || map.StringFieldMaps is not { Count: 1 } fieldMapsInMap ||
                map.Initializers == null || map.RecordReads == null || !SameFieldLayout(layout, map.Fields))
                continue;
            int nestedMap = fieldMapsInMap.Keys.Single();
            int fieldName = map.Fields.FirstOrDefault(field => field.Initializer == nestedMap)?.Name ?? 0;
            var slot = layout.FirstOrDefault(field => field.Name == fieldName)?.RawStringArraySlot;
            if (slot == null || !denseFields.Contains(fieldName) ||
                layout.First(field => field.Name == fieldName) is not
                    { PayloadSlot: 0, ArraySlot: 0, Optional: false, OwnKeyFlag: 0, Alternative: null } ||
                names[map.CellParameter].Any(reference => ReturnOwner(reference) != map.FunctionId) ||
                map.Initializers.LastOrDefault(step => step.Field?.Name == fieldName ||
                    step.SpreadFields?.Any(field => field.Name == fieldName) == true).Field?.Initializer != nestedMap ||
                !map.RecordReads.TryGetValue(fieldMapsInMap[nestedMap], out var sourceField) ||
                sourceField.Name != fieldName ||
                component.Any(binding => binding.Reads.Any(read => RecordReadName(N(read), c) == fieldName)))
                continue;
            var sources = component.SelectMany(binding => binding.Literals).ToArray();
            if (sources.Length == 0 || sources.Any(source =>
                    source.Value.Count(field => field.Name == fieldName) != 1 ||
                    source.Value.First(field => field.Name == fieldName) is not { Initializer: not 0 } field ||
                    StringArrayFieldLiteral(field.Initializer) != field.Initializer ||
                    Nodes(N(field.Initializer).children).Any(item => N(item).kind != NodeKind.String)))
                continue;
            if (recordSpreads.Any(entry => valid.GetValueOrDefault(entry.Value.Owner) == root &&
                    entry.Key != map.Element)) continue;

            Field Slot(Field field) => field.Name == fieldName &&
                field.Storage == MlirCapturePlan.StringArrayStorage
                    ? field with { RawStringArraySlot = slot } : field;
            Field[] SlotFields(Field[] fields) => fields?.Select(Slot).ToArray();
            LiteralInitializer SlotInitializer(LiteralInitializer step) => step with
            {
                Field = step.Field == null ? null : Slot(step.Field),
                SpreadFields = SlotFields(step.SpreadFields),
                FieldsToCopy = SlotFields(step.FieldsToCopy)
            };
            rawStringRecordMaps.Add(call, map with
            {
                Fields = SlotFields(map.Fields),
                Initializers = map.Initializers.Select(SlotInitializer).ToArray()
            });
            slot.Selected = true;
            foreach (var source in sources) captures.RawStringArrayLiterals.Add(source.Value
                .First(field => field.Name == fieldName).Initializer);
            captures.RawStringArrayMaps.Add(N(nestedMap).children);
        }

        foreach (var group in owners)
            if (group.All(HasLayout))
                PublishRecordListOwner(group.First().List.Symbol, group.Key,
                    group.ToDictionary(binding => binding.List.Literal, binding => layouts[valid[binding]]));

        foreach (var (binding, root) in valid)
        {
            if (!layouts.TryGetValue(root, out var layout)) continue;
            if (binding.List is { } list)
            {
                SelectRecordList(list, layout, captures, c);
                if (list.Predicates != null)
                    foreach (var (call, predicate) in list.Predicates)
                    {
                        if (list.NullableItem != 0) NullableRecordBindings.Add(predicate.Item);
                        PublishPredicateTree(call, predicate, root, layout);
                    }
            }
            else if (binding.Result != 0)
            {
                RecordResults.Add(binding.Result, layout);
                if (binding.HasImplicitUndefinedReturn) ImplicitUndefinedRecordResults.Add(binding.Result);
            }
            else if (binding.Lexical is { Scope: 0 })
            {
                int symbol = binding.Lexical.Storage.symbol;
                Instances.Add(symbol, layout);
                captures.Captured.Remove(symbol);
            }
            else if (binding.Lexical != null)
            {
                int symbol = binding.Lexical.Storage.symbol;
                LocalInstances.Add(symbol, layout);
                if (tupleRecordAliases.TryGetValue(symbol, out int tuplePattern))
                    AuditedTupleRecordBindings.Add(symbol, tuplePattern);
                if (captures.Captured.Contains(symbol))
                {
                    if (captures.ScheduledRecordCaptureCandidates.Contains(symbol))
                        captures.PendingScheduledRecordParameters.Add(symbol);
                    else captures.LocalRecordCaptures.Add(symbol);
                }
                if (visitorReaders.TryGetValue(symbol, out var readers)) ProvisionalVisitorRecordCaptures.Add(symbol, readers);
            }
            if (binding.Lexical != null && nullableBindings.Contains(binding))
                NullableRecordBindings.Add(binding.Lexical.Storage.symbol);
            if (binding.Optional != null) OptionalRecordParameters.Add(binding.Lexical.Source.symbol);
            if (binding.HasDefault) DefaultRecordParameters.Add(binding.Lexical.Source.symbol);
            RecordAssertions.UnionWith(binding.ReceiverAssertions);
            foreach (int read in binding.OptionalScalarReads)
                OptionalRecordScalarReads.Add(read, layout.First(field => field.Name == N(N(read).children).name));
            foreach (int read in binding.OptionalListLengthReads)
                OptionalRecordListLengthReads.Add(read, layout.First(field => field.Name == N(N(read).children).name));
            foreach (int read in binding.Reads)
            {
                var field = layout.First(field => field.Name == RecordReadName(N(read), c));
                Reads.Add(read, field);
                if (field.CallbackSignature.symbol != 0)
                {
                    int call = captures.Parents.at(read);
                    var target = field.CallbackSignature;
                    int arguments = 0;
                    bool optionalCall = false;
                    if (N(call) is { kind: NodeKind.Call, left: var callee } invocation && callee == read)
                        arguments = invocation.children;
                    else if (N(call) is { kind: NodeKind.OptionalChain, left: var chainCallee,
                            children: not 0, constant: false } chain && chainCallee == read &&
                        N(chain.children) is { kind: NodeKind.ChainCall, constant: true, next: 0 } chainInvocation)
                    {
                        optionalCall = true;
                        arguments = chainInvocation.children;
                    }
                    bool returnsVoid = CallbackReturnsVoid(target);
                    if (incoming[call] != 1 || (returnsVoid || field.CallbackSignatureType == 0) &&
                            !IsDiscardedExpression(call, c, captures, incoming) ||
                        Nodes(arguments).Any(argument => N(argument).kind == NodeKind.Spread) ||
                        Nodes(arguments).Count() != Nodes(target.children).Count() ||
                        binding.Deletes.Any(id => RecordReadName(N(N(id).left), c) == field.Name) ||
                        binding.Literals.Values.Any(fields => !fields.Any(value => value.Name == field.Name &&
                            (field.CallbackSignatureType != 0
                                ? value.CallbackSignatureType == field.CallbackSignatureType
                                : value.CallbackSignature.symbol == target.symbol)) &&
                            !NullableOptionalCallbackCalls.Contains(call)))
                        throw new MlirTypedRejectionException(
                            "Dynamic code is disabled. A typed callback field must be called directly with its declared arguments.");
                    if (optionalCall)
                        captures.TypedOptionalCallbackCalls.Add(call, (target, read, arguments));
                    if (captures.TypedCallbackCalls.TryGetValue(call, out var existing) && existing.symbol != target.symbol)
                        throw new MlirTypedRejectionException("Dynamic code is disabled. A callback field has conflicting call signatures.");
                    if (!optionalCall) captures.TypedCallbackCalls.TryAdd(call, target);
                    captures.TypedCallbackTargets.Add(target.symbol);
                    if (returnsVoid) captures.VoidCallbackTargets.Add(target.symbol);
                }
                else if (field.CallbackSignatureType != 0)
                {
                    int call = captures.Parents.at(read);
                    if (N(call) is { kind: NodeKind.Call, left: var callee } invocation && callee == read)
                    {
                        if (incoming[call] != 1 || !RecordCallbackSignatureMatchesCall(call, field.CallbackSignatureType, c))
                            throw new MlirTypedRejectionException(
                                "Dynamic code is disabled. A callback field call must match its declared signature.");
                        if (!captures.TypedCallbackSignatureCalls.TryAdd(call, field.CallbackSignatureType) &&
                            captures.TypedCallbackSignatureCalls[call] != field.CallbackSignatureType)
                            throw new MlirTypedRejectionException(
                                "Dynamic code is disabled. A callback call has conflicting declared signatures.");
                    }
                }
                if (field.Storage is SelfRecordField or NestedRecordField) RecursiveRecordReads.Add(read);
                if (field.Storage == SelfListField || field.RowLayout != null) RecursiveListFields.Add(read);
                if (field.Storage == primitiveField)
                {
                    int comparison = captures.Parents.at(read);
                    if (incoming[read] == 1 && incoming[comparison] == 1 && IsPrimitiveMissingComparison(N(comparison), read, c))
                        captures.PrimitiveMissingComparisons.Add(comparison);
                }
                if (arrayTruthReads.Contains(read)) RecordArrayTruthReads.Add(read);
                int operand = MlirCapturePlan.OwnedIntegerStorage(field.Storage) ? BitwiseArrayOperand(read) : 0;
                if (operand != 0)
                {
                    RecordArrayTruthReads.Add(read);
                    ArrayBitwiseShortCircuits.Add(operand);
                }
            }
            foreach (int id in binding.Assignments)
            {
                var write = N(id);
                var field = layout.First(field => field.Name == N(write.left).name);
                Writes.Add(id, field);
                if (field.Storage == "!tsnet.clr_delegate")
                {
                    if (N(write.right).kind == NodeKind.Null) continue;
                    var replacement = CallbackTarget(write.right, field.CallbackSignatureType);
                    if (replacement.symbol == 0)
                        throw new MlirTypedRejectionException("Dynamic code is disabled. A callback field needs a compatible delegate.");
                    captures.TypedCallbackTargets.Add(replacement.symbol);
                    if (CallbackReturnsVoid(replacement))
                        captures.VoidCallbackTargets.Add(replacement.symbol);
                }
                if (field.Storage == primitiveField) RequirePrimitiveRecordParameter(write.right);
                if (field.Storage == primitiveField && PrimitiveVisitorFieldWrite(write))
                    PrimitiveRecordInputs.Add(write.right);
            }
            foreach (var (id, keys) in binding.ComputedAssignments)
            {
                ComputedRecordWrites.Add(id, keys.Select(name => layout.First(field => field.Name == name)).ToArray());
                ComputedRecordFieldIndices.Add(N(id).left);
            }
            foreach (var (id, keys) in binding.ComputedReads)
                PublishSelection(id, keys.Select(name => layout.First(field => field.Name == name)).ToArray());
            foreach (int id in binding.Deletes)
                RecursiveFieldDeletes.Add(id, layout.First(field => field.Name == RecordReadName(N(N(id).left), c)));
            foreach (var (literal, sourceFields) in binding.Literals)
            {
                var sourceOrder = (projectedLiterals.GetValueOrDefault(literal) ?? sourceFields).Select(field =>
                {
                    if (field.Storage == emptyObjectInitializer) return null;
                    var target = layout.First(item => item.Name == field.Name);
                    if (target.Storage == DenseStringListStorage)
                        return target with { Initializer = field.Initializer };
                    if (target.Storage == MlirCapturePlan.StringArrayStorage && field.Initializer != 0)
                    {
                        if (N(field.Initializer) is { kind: NodeKind.Name } input &&
                            captures.ProvisionalLocalStringArrays.Contains(input.symbol))
                            captures.RequiredLocalStringArrays.Add(input.symbol);
                        int array = StringArrayFieldLiteral(field.Initializer);
                        if (array != 0)
                        {
                            captures.StringArrayLiterals.Add(array);
                            if (array != field.Initializer) captures.OwnedArrayAssertions.Add(field.Initializer);
                        }
                    }
                    if (field.Storage is SelfListField or NestedListField && target.RowLayout != null)
                        return target with { Initializer = field.Initializer };
                    if (field.Storage == NestedRecordField)
                        return target with { Initializer = field.Initializer };
                    string storage = target.Storage;
                    if (storage == primitiveField) RequirePrimitiveRecordParameter(field.Initializer);
                    if (field.Storage == primitiveField && !captures.IsPackedPrimitive(field.Initializer, c))
                        PrimitiveRecordInputs.Add(field.Initializer);
                    if (storage == primitiveField) return field with { Storage = storage };
                    if (target.RawStringArraySlot?.Selected == true)
                        return field with { RawStringArraySlot = target.RawStringArraySlot };
                    if (storage == "f64" || OptionalCopyStorage(field.Storage) == storage ||
                        MlirCapturePlan.ViewStorageForArray(field.Storage) == storage)
                        return field with { Storage = storage };
                    if (field.Storage != missingField) return field;
                    if (!MlirCapturePlan.OwnedIntegerStorage(storage) && !MlirCapturePlan.ArrayViewStorage(storage)) return null;
                    captures.MissingOwnedArrayLiterals.TryAdd(field.Initializer, storage);
                    return field with { Storage = storage };
                }).Where(field => field != null).ToArray();
                if (captures.RecordCopyCalls.TryGetValue(literal, out var copy))
                {
                    AddRecordLiteral(literal, layout);
                    var initializers = sourceOrder.Where(field => field.Initializer != 0).ToDictionary(field => field.Initializer);
                    var steps = new List<LiteralInitializer>();
                    foreach (int argument in copy.Inputs)
                    {
                        if (copy.IsRecordInput(argument))
                        {
                            var fieldsFromSource = copiedFields[argument];
                            steps.Add(fieldsFromSource.Length == 0 ? new(null, Discard: argument) :
                                new(null, SpreadSource: argument, SpreadFields: fieldsFromSource));
                            continue;
                        }
                        foreach (int property in Nodes(N(argument).children))
                        {
                            int value = N(property).left;
                            if (initializers.TryGetValue(value, out var field)) steps.Add(new(field));
                            else if (!MlirCapturePlan.IsExplicitUndefined(value, c)) steps.Add(new(null, Discard: value));
                        }
                    }
                    RecordInitializers.Add(literal, steps.ToArray());
                }
                else if (recordSpreads.TryGetValue(literal, out var spread))
                {
                    if (!RecordInitializers.ContainsKey(literal) ||
                        !SameFieldLayout(layout, layouts[valid[spread.Owner]]))
                        throw new MlirTypedRejectionException("Dynamic code is disabled. An object spread needs a consistent record layout.");
                    AddRecordLiteral(literal, layout);
                }
                else if (sourceOrder.Length == layout.Length && layout.All(field => field.OwnKeyFlag == 0))
                    AddRecordLiteral(literal, sourceOrder);
                else
                {
                    AddRecordLiteral(literal, layout);
                    var flags = layout.Where(field => field.OwnKeyFlag != 0 && sourceFields.Any(source => source.Name == field.Name))
                        .Select(field => new LiteralInitializer(null, SetOwnKeyFlag: field.OwnKeyFlag));
                    RecordInitializers.Add(literal, sourceOrder.Select(field => new LiteralInitializer(field)).Concat(flags).ToArray());
                }
            }
            foreach (int missing in binding.Missing) MissingRecords.TryAdd(missing, layout);
            RecordComparisons.UnionWith(binding.Comparisons);
            RecordScalarShortCircuits.UnionWith(binding.ScalarShortCircuits);
            foreach (int choice in binding.GuardedChoices) GuardedRecordChoices.Add(choice, layout);
        }

        foreach (var sites in localRecordSites)
            if (results.TryGetValue(sites.Function.symbol, out var result) && HasLayout(result) ||
                Nodes(sites.Function.children).Select(N).Any(parameter =>
                    bindings.TryGetValue(parameter.symbol, out var binding) && HasLayout(binding)))
                captures.RequireLocalRecordCalls(sites);

        void RequirePrimitiveRecordParameter(int value)
        {
            if (value == 0 || N(value) is not { kind: NodeKind.Name, type: not 0 } input ||
                get_type(input.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                declarations[input.symbol].Count() != 1) return;
            var (declaration, binding) = declarations[input.symbol].Single();
            if (!binding.IsParameter) return;
            int owner = ReturnOwner(declaration);
            if (owner == 0 || !RequiredPrimitiveRecordParameters.TryAdd(input.symbol, N(owner).symbol) &&
                RequiredPrimitiveRecordParameters[input.symbol] != N(owner).symbol)
                throw new MlirTypedRejectionException(
                    "Dynamic code is disabled. A primitive record field has an ambiguous callback producer.");
        }

        foreach (var (literal, binding) in recursiveLiterals)
            if (HasLayout(binding) && (!nestedListOwners.TryGetValue(literal, out var owner) || HasLayout(owner)))
                ListLiterals.Add(literal, layouts[valid[binding]]);
        foreach (var (call, binding) in resultCalls)
            if (HasLayout(binding) && nullableBindings.Contains(binding)) NullableRowResultCalls.Add(call);
        foreach (var (symbol, alias) in recursiveAliases)
        {
            if (!HasLayout(alias.Owner)) continue;
            var child = nestedFields.GetValueOrDefault(alias.Owner)?.GetValueOrDefault(N(alias.Field).name) ?? alias.Owner;
            if (!HasLayout(child)) continue;
            Lists.Add(symbol, layouts[valid[child]]);
            RecursiveListFields.UnionWith(alias.Reads);
        }
        foreach (var (operation, use) in recursiveUses)
        {
            if (!HasLayout(use.Elements) || !HasLayout(use.Owner)) continue;
            if (use.Assertion != 0)
            {
                RecordAssertions.Add(use.Assertion);
                RecursiveListFields.Add(use.Assertion);
            }
            switch (N(operation).kind)
            {
                case NodeKind.Call:
                    if (use.ArrayTest) RecordListArrayTests.Add(operation);
                    else if (recursiveSearches.Contains(operation)) RecordListSearches.Add(operation);
                    else if (fieldPredicates.TryGetValue(operation, out var predicate))
                    {
                        bool nestedField = nestedFields.GetValueOrDefault(use.Owner)?.ContainsKey(N(use.Field).name) == true;
                        bool denseList = DensePredicateLayout(valid[use.Elements], allowMaps: true);
                        if (!nestedField || !denseList)
                            throw new MlirTypedRejectionException("Dynamic code is disabled. A record predicate needs a dense list.");
                        var root = valid[use.Elements];
                        PublishPredicateTree(operation, predicate, root, layouts[root]);
                    }
                    else if (fieldFilters.TryGetValue(operation, out var filter))
                    {
                        var root = valid[use.Elements];
                        var layout = layouts[root];
                        if (!DensePredicateLayout(root, allowMaps: true))
                            throw new MlirTypedRejectionException("Dynamic code is disabled. A record filter needs a dense list.");
                        PublishFieldListResult(filter, layout);
                        PublishPredicateTree(operation, filter.Filter, root, layout);
                        foreach (var (call, consumer) in filter.Predicates)
                            PublishPredicateTree(call, consumer, root, layout);
                    }
                    else if (fieldMaps.TryGetValue(operation, out var map))
                    {
                        var root = valid[use.Elements];
                        var layout = layouts[root];
                        var denseStringFields = DenseRecordStringFields(root, layout, requireDenseRows: false)
                            .Select(field => field.Name).ToHashSet();
                        if (layout.Any(field => field.Optional || field.OwnKeyFlag != 0 ||
                                field.Storage is not ("!tsnet.number" or "f64" or "!tsnet.optional_boolean" or "!tsnet.string" or
                                    MlirCapturePlan.StringArrayStorage)))
                            throw new MlirTypedRejectionException("Dynamic code is disabled. A field map needs a complete record layout.");
                        var copy = rawStringRecordMaps.GetValueOrDefault(operation) ??
                            PlanRecordMap(operation, c, captures, names, declarations, incoming, null, layout,
                                denseStringFields);
                        if (copy == null)
                            throw new MlirTypedRejectionException("Dynamic code is disabled. A field map needs a complete record layout.");
                        if (!SameFieldLayout(layout, copy.Fields))
                            throw new MlirTypedRejectionException(
                                "Dynamic code is disabled. A field map output must match its input record fields.");
                        PublishRecordMap(operation, copy, layout);
                        PublishFieldListResult(map, layout);
                    }
                    else ListPushes.Add(operation);
                    break;
                case NodeKind.Property: ListLengths.Add(operation); break;
                case NodeKind.ForOf: RecordListIterations.Add(operation); break;
                case NodeKind.Index:
                    ListReads.Add(operation, layouts[valid[use.Elements]]);
                    NullableListReads.Add(operation);
                    break;
            }
        }

        void PublishFieldListResult(RecordFieldListResult result, Field[] layout)
        {
            if (result.Bindings.Keys.Any(Lists.ContainsKey) || result.Returns.Any(ListResults.ContainsKey))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A record list result needs one layout.");
            foreach (int symbol in result.Returns) ListResults.Add(symbol, layout);
            foreach (var (symbol, module) in result.Bindings)
            {
                Lists.Add(symbol, layout);
                if (!module) continue;
                ModuleLists.Add(symbol);
                captures.Captured.Remove(symbol);
            }
            ListLengths.UnionWith(result.Lengths);
            foreach (int index in result.Indices) ListReads.Add(index, layout);
            NullableListReads.UnionWith(result.Indices);
        }

        if (requiredDenseMaps.Any(call => !RecordMaps.TryGetValue(call, out var map) ||
            map.OutputLayout.Any(field => field.Storage == MlirCapturePlan.StringArrayStorage &&
                !MapPreservesStringField(map.Map, field.Name))))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A mapped list used by a predicate needs a dense result.");

        bool MapPreservesStringField(RecordMap map, int name)
        {
            if (map.Initializers == null) return false;
            var source = map.Initializers.LastOrDefault(step => step.Field?.Name == name ||
                step.SpreadFields?.Any(field => field.Name == name) == true);
            if (source.Field is {} field)
                return map.StringFieldMaps?.ContainsKey(field.Initializer) == true;
            return source.SpreadSource != 0 && N(source.SpreadSource) is { kind: NodeKind.Name } row && row.symbol == map.CellParameter;
        }

        bool DensePredicateLayout(RecordBinding root, bool allowMaps)
        {
            var key = (root, allowMaps);
            if (densePredicateLayouts.TryGetValue(key, out bool dense)) return dense;
            var fieldValues = recursiveLiterals.Where(entry => valid.GetValueOrDefault(entry.Value) == root)
                .Select(entry => entry.Key).ToArray();
            var literals = fieldValues.Where(id => N(id).kind == NodeKind.Array).ToHashSet();
            var returnedLists = fieldValues.Where(id => N(id).kind == NodeKind.Call).ToArray();
            var inputs = sourceListWrites.Values.Concat(listFieldInitializers
                .Where(input => input.Value.Owner != null && !distinctNestedListInitializers.Contains(input.Key))
                .Select(input => input.Value))
                .Select(input => input.Source).Distinct()
                .Where(source => valid.GetValueOrDefault(source) == root).ToArray();
            int[] maps = fieldMaps.Where(entry => valid.GetValueOrDefault(entry.Value.Output) == root)
                .Select(entry => entry.Key).ToArray();
            layoutComponents ??= valid.ToLookup(entry => entry.Value, entry => entry.Key);
            var componentLists = layoutComponents[root].Select(binding => binding.List)
                .Where(list => list != null).Distinct().ToArray();
            dense = (literals.Count != 0 || inputs.Length != 0 || returnedLists.Length != 0) &&
                fieldValues.Length == literals.Count + returnedLists.Length &&
                !layoutComponents[root].Any(binding => binding.List?.Flow is { FieldArguments.Length: > 0 }) &&
                inputs.All(input => DenseSourceList(input.List)) &&
                returnedLists.All(IsDenseReturnedList) &&
                !nestedListWrites.Any(write => literals.Contains(N(write).right) && N(N(write).right).children != 0) &&
                (maps.Length == 0 || allowMaps && layoutComponents[root].All(binding => binding.List == null)) &&
                literals.All(literal => Nodes(N(literal).children).All(item => PresentListItem(item))) &&
                recursiveUses.All(entry => valid.GetValueOrDefault(entry.Value.Elements) != root ||
                    MlirCapturePlan.MethodReceiver(N(entry.Key), "push", c) == 0 ||
                    Nodes(N(entry.Key).children).All(item => PresentListItem(item)));
            if (dense) requiredDenseMaps.UnionWith(maps);
            densePredicateLayouts.Add(key, dense);
            return dense;

            bool IsDenseReturnedList(int call)
            {
                int function = Calls.GetValueOrDefault(call);
                if (function == 0) function = N(N(call).left).symbol;
                return function != 0 && ListResults.TryGetValue(function, out var layout) &&
                    SameFieldLayout(layout, layouts[valid[root]]) &&
                    componentLists.Any(list => list.Flow?.Results.Contains(function) == true && DenseSourceList(list));
            }

            bool DenseSourceList(RecordList list) =>
                list is { Module: false, Sparse: false, NullableItem: 0, WeakMap: false, Map: null,
                    Normalization.Assignment: 0, Replacements.Count: 0, CopyMaps: null or { Count: 0 },
                    Flow: var flow } && (flow == null ||
                    (!flow.HasDefault || EmptyRecordListLiteral(N(list.Literal))) &&
                    flow.SuppliedLiterals.All(input => N(input) is { kind: NodeKind.Array } supplied &&
                        Nodes(supplied.children).All(item => PresentListItem(item)))) &&
                !classRecordListLayouts.ContainsKey(list.Literal) &&
                N(list.Literal) is { kind: NodeKind.Array } literal &&
                Nodes(literal.children).All(item => PresentListItem(item)) &&
                list.DeferredItems.All(item => PresentListItem(item)) &&
                list.Pushes.All(call => Nodes(N(call).children).All(item => PresentListItem(item)));
        }

        void PublishPredicateTree(int call, RecordPredicate predicate, RecordBinding root, Field[] layout)
        {
            foreach (var child in predicate.Children)
            {
                int name = RecordReadName(N(child.Source), c);
                var field = layout.FirstOrDefault(field => field.Name == name);
                if (field == null || field.Optional || field.MethodSymbol != 0 || !Reads.TryAdd(child.Source, field))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A nested predicate needs a typed list field.");
                if (child.Records == null)
                {
                    if (!DenseRecordStringFields(root, layout, requireDenseRows: true, allowMaps: true).Any(field => field.Name == name) ||
                        !stringDensity.FieldReadPreservesDensity(child.Source))
                        throw new MlirTypedRejectionException("Dynamic code is disabled. A nested predicate needs a dense string field.");
                    DenseStringArrayFieldReads.Add(child.Source);
                    RequiredStringFieldPredicates.Add(child.Call);
                    continue;
                }
                var elements = nestedFields.GetValueOrDefault(root)?.GetValueOrDefault(name);
                if (field.RowLayout == null || elements == null || !HasLayout(elements) ||
                    !SameFieldLayout(field.RowLayout, layouts[valid[elements]]) || !DensePredicateLayout(valid[elements], allowMaps: true))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A nested predicate needs a dense record list field.");
                RecursiveListFields.Add(child.Source);
                PublishPredicateTree(child.Call, child.Records, valid[elements], field.RowLayout);
            }
            PublishRecordPredicate(call, predicate, layout, c);
        }

        foreach (var (group, records) in callbackRecords)
            if (records.All(HasLayout)) group.Select(captures);
        foreach (var (_, binding) in captures.Declarations)
        {
            var source = binding.Source;
            if (binding.Scope <= 0 || binding.IsVar || binding.IsParameter ||
                source is not { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } ||
                declarations[source.symbol].Count() != 1 || captures.Captured.Contains(source.symbol) ||
                !Reads.TryGetValue(source.left, out var field) || field.Storage != "!tsnet.optional_string" ||
                !names[source.symbol].All(read => ReadOnlyUse(read, c, captures.Parents, stopAtOuterProperty: true))) continue;
            RecordStringLocals.Add(source.symbol);
        }
        foreach (var (root, recordPatterns) in patterns)
        {
            if (!layouts.ContainsKey(root)) continue;
            foreach (var (pattern, fields) in recordPatterns) PublishRecordPattern(pattern, fields, captures);
        }
        foreach (var (binding, borrowed) in borrowedConstructorLayouts)
            if (HasLayout(binding))
                foreach (int argument in borrowed.Arguments) PayloadConstructorArguments.Remove(argument);
        var typedTupleRecords = new Dictionary<int, Field[]>();
        foreach (var (input, binding) in tupleRecords)
            if (valid.TryGetValue(binding, out var root) && layouts.TryGetValue(root, out var layout))
                typedTupleRecords.Add(input, layout);
        var typedTupleProjections = tupleRecordProjections.Where(entry => HasLayout(entry.Value))
            .ToDictionary(entry => entry.Key, entry => layouts[valid[entry.Value]]);
        SelectTupleResults(c, captures, directCalls, RecordReturns, names, declarations, incoming,
            typedTupleRecords, typedTupleProjections);
        if (AuditedTupleRecordBindings.Any(entry =>
            !RecordPatterns.TryGetValue(entry.Value, out var fields) || !fields.Any(field => field.Symbol == entry.Key)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A forwarded tuple record needs a proven tuple layout.");

        // A delegate is constructed even when no call reads the field. The
        // initializer can supply its signature when the declaration cannot.
        foreach (Field callback in RecordLiterals.Values.SelectMany(fields => fields)
            .Where(field => field.CallbackSignature.symbol != 0))
        {
            captures.TypedCallbackTargets.Add(callback.CallbackSignature.symbol);
            if (CallbackReturnsVoid(callback.CallbackSignature))
                captures.VoidCallbackTargets.Add(callback.CallbackSignature.symbol);
        }

        foreach (var group in RecordLiterals.Values.SelectMany(fields => fields)
            .Where(field => field.Initializer != 0 && field.CallbackSignature.symbol != 0 &&
                N(field.Initializer).kind == NodeKind.Name)
            .GroupBy(field => field.CallbackSignature.symbol))
        {
            int symbol = group.Key;
            var initializers = group.Select(field => field.Initializer).ToHashSet();
            if (!captures.RootFunctions.ContainsKey(symbol) || captures.WrittenFunctions.Contains(symbol) ||
                !names[symbol].All(read => initializers.Contains(read) || DirectRootCall(read))) continue;
            foreach (var field in group)
            {
                if (captures.NamedRecordCallbacks.TryGetValue(field.Initializer, out var previous))
                {
                    if (previous.symbol != field.CallbackSignature.symbol)
                        throw new MlirTypedRejectionException("Dynamic code is disabled. A named callback has conflicting record layouts.");
                }
                else captures.NamedRecordCallbacks.Add(field.Initializer, field.CallbackSignature);
            }
            captures.Captured.Remove(symbol);
            captures.ElidedRootCallbackValues.Add(symbol);
        }

        bool DirectRootCall(int read)
        {
            int parent = captures.Parents.at(read);
            return incoming[read] == 1 && parent != 0 && incoming[parent] == 1 &&
                N(parent) is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call && call.left == read;
        }

        void RegisterTupleRecordInputs()
        {
            if (TupleMapCandidates.Count == 0) return;
            var directArguments = directCalls.SelectMany(site => site.Arguments).SelectMany(arguments => arguments).ToHashSet();
            var byteRecordReceivers = captures.ByteRecordFields.Values.Where(field => field.TuplePattern != 0)
                .Select(field => (field.TuplePattern, field.Receiver)).ToHashSet();
            foreach (var map in TupleMapCandidates)
            {
                var tuples = map.Values.Returns.Where(tuple =>
                    !captures.InDeadBranch(tuple.Expression, c, incoming)).ToArray();
                if (tuples.Length == 0) continue;
                foreach (var column in map.Projections.Where(projection => directArguments.Contains(projection.Read) &&
                    CouldBeRecord(N(projection.Read)) && projection.Index < tuples[0].Elements.Length)
                    .GroupBy(projection => projection.Index))
                {
                    var producers = tuples.Select(tuple => tuple.Elements[column.Key]).ToArray();
                    if (producers.Any(id => incoming[id] != 1 ||
                        !(N(id).kind == NodeKind.Object && !tupleRecords.ContainsKey(id) ||
                          N(id).kind == NodeKind.Name && Origin(id) != null)) ||
                        column.Any(projection => tupleRecordProjections.ContainsKey(projection.Read))) continue;
                    var record = new RecordBinding { StoredInTuple = true };
                    foreach (int producer in producers)
                    {
                        if (N(producer).kind == NodeKind.Name) Connect(record, Origin(producer));
                        else
                        {
                            tupleRecords.Add(producer, record);
                            AddInput(record, producer);
                        }
                    }
                    foreach (var (read, _) in column) tupleRecordProjections.Add(read, record);
                }
                foreach (int pattern in map.Values.Patterns)
                {
                    int slot = 0;
                    foreach (int child in Nodes(N(pattern).children))
                    {
                        int column = slot++;
                        var target = N(child);
                        if (column >= tuples[0].Elements.Length ||
                            target is not { kind: NodeKind.Binding, symbol: not 0, left: 0, right: 0,
                                third: 0, fourth: 0, children: 0, constant: false } ||
                            incoming[child] != 1 || declarations[target.symbol].Count() != 1 ||
                            captures.Captured.Contains(target.symbol) || captures.TypedArrayBindings.ContainsKey(target.symbol) ||
                            LocalInstances.ContainsKey(target.symbol) || bindings.ContainsKey(target.symbol) ||
                            (!names[target.symbol].Any(directArguments.Contains) && !byteRecordReceivers.Contains((pattern, target.symbol))) ||
                            !captures.Declarations.TryGetValue(child, out var lexical) ||
                            lexical is not { Scope: > 0, IsParameter: false, IsVar: false } || !CouldBeRecord(lexical.Storage)) continue;
                        var producers = tuples.Select(tuple => tuple.Elements[column]).ToArray();
                        if (producers.Any(producer => N(producer).kind != NodeKind.Name || Origin(producer) == null)) continue;
                        var alias = new RecordBinding(lexical);
                        bindings.Add(target.symbol, alias);
                        tupleRecordAliases.Add(target.symbol, pattern);
                        foreach (int producer in producers)
                        {
                            var source = Origin(producer);
                            Connect(alias, source);
                        }
                    }
                }
            }
        }

        bool CanReadBorrowedField(int id, Field[] layout)
        {
            int name = RecordReadName(N(id), c);
            var field = layout.FirstOrDefault(field => field.Name == name);
            return field != null && PayloadArray(field) && !writtenPayloadSlots.Contains(field.PayloadSlot) &&
                !Reads.ContainsKey(id) && !linkedInputs.ContainsKey(id) && !linkedReceivers.Contains(id) &&
                (captures.OwnedArrayRecordFields.GetValueOrDefault(id) == captures.PayloadFieldStorage(field) || IsTruthRead(id));
        }
    }

    internal static bool InheritedObjectProperty(int name, Compiler c) =>
        is_text(name, "constructor", c) || is_text(name, "toString", c) || is_text(name, "toLocaleString", c) ||
        is_text(name, "valueOf", c) || is_text(name, "hasOwnProperty", c) || is_text(name, "isPrototypeOf", c) ||
        is_text(name, "propertyIsEnumerable", c) || is_text(name, "__proto__", c) ||
        is_text(name, "__defineGetter__", c) || is_text(name, "__defineSetter__", c) ||
        is_text(name, "__lookupGetter__", c) || is_text(name, "__lookupSetter__", c);
}
