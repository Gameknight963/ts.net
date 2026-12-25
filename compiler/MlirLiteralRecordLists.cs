using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal const string NumericRecordMapStorage = "!tsnet.clr_numeric_record_map";
    internal readonly Dictionary<int, Field[]> RecordLiterals = [];
    internal readonly record struct LiteralInitializer(Field Field, int SpreadSource = 0,
        Field[] SpreadFields = null, int Discard = 0, int SetOwnKeyFlag = 0, bool SkipMissingSpread = false,
        Field[] FieldsToCopy = null);
    internal readonly Dictionary<int, LiteralInitializer[]> RecordInitializers = [];
    internal readonly HashSet<int> NullableListReads = [];
    internal readonly HashSet<int> ModuleLists = [];
    internal readonly HashSet<int> UninitializedRecordLists = [];
    internal readonly HashSet<int> SingletonListWrites = [];
    internal readonly Dictionary<int, int> FixedRecordArrays = [];
    internal readonly HashSet<int> RecordListCopies = [];
    internal readonly HashSet<int> RecordListReverseReceivers = [];
    internal readonly HashSet<int> RecordListPops = [];
    internal readonly Dictionary<int, int?> RecordListWrites = [];
    internal readonly HashSet<int> SparseRecordLists = [];
    internal readonly HashSet<int> PendingScheduledRecordLists = [];
    internal readonly HashSet<int> SparseRecordLiterals = [];
    internal readonly HashSet<int> OptionalRecordListResults = [];
    internal readonly HashSet<int> UndefinedRecordListReturns = [];
    internal readonly HashSet<int> NullableRecordListValues = [];
    internal readonly HashSet<int> MissingScheduledListArguments = [];
    internal readonly HashSet<int> PresentRecordListChoices = [];
    internal readonly HashSet<int> CompletionListChoices = [];
    internal readonly HashSet<int> CompletionListResults = [];
    internal readonly HashSet<int> CompletionListBindings = [];
    internal readonly HashSet<int> CompletionListProjections = [];
    internal readonly Dictionary<int, (int Value, bool Equal)> ListTrueComparisons = [];
    internal readonly HashSet<int> ListReferenceComparisons = [];
    internal readonly Dictionary<int, Node> RecordSortComparators = [];
    internal sealed record RecordSort(Node Comparator, int[] Reads, int Capture);
    sealed record RecordListFlow(HashSet<int> Results, Dictionary<int, bool> Bindings,
        HashSet<int> SuppliedLiterals, HashSet<int> Assertions, HashSet<int> Uninitialized, bool HasDefault)
    {
        internal readonly Dictionary<int, RootCallSites> LocalCalls = [];
        internal readonly HashSet<int> OptionalResults = [];
        internal readonly HashSet<int> UndefinedReturns = [];
        internal readonly HashSet<int> NullableValues = [];
        internal readonly HashSet<int> PresentChoices = [];
        internal readonly HashSet<int> CompletionChoices = [];
        internal readonly HashSet<int> CompletionResults = [];
        internal readonly HashSet<int> CompletionBindings = [];
        internal readonly HashSet<int> CompletionProjections = [];
        internal readonly Dictionary<int, (int Value, bool Equal)> TrueComparisons = [];
        internal readonly HashSet<int> ReferenceComparisons = [];
        internal readonly HashSet<int> ScheduledParameters = [];
        internal readonly Dictionary<int, int> MissingScheduledArguments = [];
        internal readonly HashSet<int> ForwardedDefaultParameters = [];
        internal readonly HashSet<int> FieldStores = [];
        internal readonly HashSet<int> FieldInitializers = [];
        internal int[] FieldArguments { get; init; } = [];
        internal bool HasFieldDestinations => FieldStores.Count != 0 || FieldInitializers.Count != 0;
    }
    sealed record RecordList(int Symbol, int Literal, bool Module, Dictionary<int, Field[]> Records,
        HashSet<int> Lengths, HashSet<int> Pushes, List<int> Indices, HashSet<int> Copies,
        Dictionary<int, RecordSort> Sorts, List<int> DeferredItems, Dictionary<int, int?> Replacements,
        RecordMap Map, NestedRows Rows = null, RecordListOwner Owner = null, RecordListFlow Flow = null,
        Dictionary<int, RecordMap> CopyMaps = null, Dictionary<int, RecordPredicate> Predicates = null,
        Dictionary<int, Field[]> MapOutputBindings = null,
        MlirCapturePlan.SingletonListNormalization Normalization = default, int NullableItem = 0, bool Sparse = false,
        HashSet<int> Iterations = null, HashSet<int> ReverseReceivers = null, bool ScheduledCapture = false,
        HashSet<int> Pops = null, bool WeakMap = false, HashSet<int> AtReads = null, bool DifferentLiteralRows = false,
        Field[][] ProducerRows = null, HashSet<int> ForwardedPushes = null);
    readonly List<RecordList> literalLists = [];

    internal static bool EmptyArrayDefault(Node parameter, Compiler c) =>
        OrdinaryDefaultParameter(parameter) && EmptyRecordListLiteral(get_node(parameter.left, c));

    static bool OrdinaryRecordListLiteral(Node node) => node is
        { kind: NodeKind.Array, left: 0, right: 0, third: 0, fourth: 0, constant: false };

    static bool EmptyRecordListLiteral(Node node) => OrdinaryRecordListLiteral(node) && node.children == 0;

    internal static bool IsAbsentSparseRecordItem(int id, Compiler c) =>
        get_node(id, c) is { kind: NodeKind.Undefined, left: 0, right: 0, third: 0, fourth: 0, children: 0 } item &&
        (is_text(get_token(item.token, c).text, "hole", c) || MlirCapturePlan.IsExplicitUndefined(id, c));

    internal static int[] RecordIncomingEdges(Compiler c)
    {
        var incoming = new int[c.node_store.count() + 1];
        for (int id = 1; id < incoming.Length; id++)
        {
            var node = get_node(id, c);
            // A jump target is a control-flow edge, not a syntax child.
            if (node.kind is NodeKind.Break or NodeKind.Continue) continue;
            incoming[node.left]++;
            incoming[node.right]++;
            incoming[node.third]++;
            incoming[node.fourth]++;
            for (int child = node.children; child != 0; child = get_node(child, c).next)
                if (child != node.fourth) incoming[child]++;
        }
        return incoming;
    }

    internal static bool DefinedStringLiteral(int id, Compiler c, int budget = 16)
    {
        if (budget == 0 || id == 0) return false;
        var value = get_node(id, c);
        if (value.kind == NodeKind.String) return true;
        if (value.kind == NodeKind.Conditional)
            return DefinedStringLiteral(value.right, c, budget - 1) && DefinedStringLiteral(value.third, c, budget - 1);
        return value is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
            is_text(get_token(value.token, c).text, text_plus, c) &&
            DefinedStringLiteral(value.left, c, budget - 1) && DefinedStringLiteral(value.right, c, budget - 1);
    }

    internal static bool SameFieldLayout(Field[] left, Field[] right) =>
        left.Length == right.Length && left.All(field => right.Any(other => SameField(field, other)));

    static string OptionalCopyStorage(string storage) => storage switch
    {
        "f64" or "!tsnet.number" => "!tsnet.number",
        "i1" or "!tsnet.optional_boolean" => "!tsnet.optional_boolean",
        "!tsnet.string" or "!tsnet.optional_string" => "!tsnet.optional_string",
        _ => null
    };

    static Dictionary<int, Field> OptionalLiteralListFields(IReadOnlyCollection<Field[]> rows, Compiler c,
        bool allowProvedClassFields = false)
    {
        var optional = new Dictionary<int, Field>();
        foreach (var group in rows.SelectMany(row => row).GroupBy(field => field.Name))
        {
            var representative = group.First();
            string first = representative.Storage;
            if (first == NestedListField ||
                allowProvedClassFields && first is SelfListField or MlirCapturePlan.PrimitiveValueStorage)
            {
                if (first == NestedListField && representative.RowLayout == null || InheritedObjectProperty(group.Key, c) ||
                    group.Any(field => !SameField(field, representative))) return null;
                if (group.Count() != rows.Count)
                    optional.Add(group.Key, representative with { Initializer = 0 });
                continue;
            }
            if (group.Count() == rows.Count && group.All(field => field.Storage == first)) continue;
            string storage = OptionalCopyStorage(first);
            if (storage == null || InheritedObjectProperty(group.Key, c) ||
                group.Any(field => OptionalCopyStorage(field.Storage) != storage)) return null;
            optional.Add(group.Key, new(group.Key, 0, storage));
        }
        return optional;
    }

    static bool SameField(Field field, Field other) =>
        field.Name == other.Name && field.Storage == other.Storage &&
        (field.RawStringArraySlot?.Selected == true) == (other.RawStringArraySlot?.Selected == true) &&
        field.MethodSymbol == other.MethodSymbol &&
        field.CallbackSignatureType == other.CallbackSignatureType &&
        field.CallbackSignature.type == other.CallbackSignature.type &&
        (field.CallbackSignatureType != 0 || field.CallbackSignature.symbol == other.CallbackSignature.symbol) &&
        field.StoredClosure == other.StoredClosure && field.ArraySlot == other.ArraySlot &&
        field.RecordSnapshot == other.RecordSnapshot && field.OwnKeyFlag == other.OwnKeyFlag &&
        (field.Nested == null ? other.Nested == null :
            other.Nested != null && SameFieldLayout(field.Nested, other.Nested)) &&
        (field.Alternative == null ? other.Alternative == null :
            other.Alternative != null && SameField(field.Alternative, other.Alternative)) &&
        (field.RowLayout == null ? other.RowLayout == null :
            other.RowLayout != null && SameFieldLayout(field.RowLayout, other.RowLayout));

    internal static bool SameClosedRecordLayout(Field[] left, Field[] right)
    {
        if (left.Length != right.Length) return false;
        for (int index = 0; index < left.Length; index++)
            if (!SameClosedField(left[index], right[index])) return false;
        return true;

        static bool SameClosedField(Field first, Field second) => SameField(first, second) &&
            first.Optional == second.Optional &&
            SameNested(first.Nested, second.Nested) && SameNested(first.RowLayout, second.RowLayout) &&
            (first.Alternative == null ? second.Alternative == null :
                second.Alternative != null && SameClosedField(first.Alternative, second.Alternative));

        static bool SameNested(Field[] first, Field[] second) => first == null
            ? second == null
            : second != null && SameClosedRecordLayout(first, second);
    }

    static bool HasLiteralDeletionHint(Node node, Compiler c) =>
        node is { kind: NodeKind.Object, right: not 0, children: not 0 } &&
        get_node(node.right, c) is { kind: NodeKind.Undefined, left: 0 } hint &&
        is_text(get_token(hint.token, c).text, "object literal type", c) &&
        get_node(node.children, c) is { kind: NodeKind.Spread, right: 0, third: 0, fourth: 0, children: 0, constant: false } spread &&
        MlirCapturePlan.IsExplicitUndefined(spread.left, c);

    static Field[] DescribeClosedRecord(int id, int depth, Compiler c, Func<int, int> initializer,
        Func<int, string> leafStorage = null)
    {
        int remaining = 128;
        return Describe(id, depth);

        Field[] Describe(int syntax, int budget)
        {
            if (syntax == 0 || budget == 0 || remaining-- <= 0) return null;
            var value = get_node(syntax, c);
            return value.kind switch
            {
                NodeKind.Object => LiteralFields(syntax, c, allowNested: true, budget: budget,
                    leafStorage: leafStorage, recordReference: Describe),
                NodeKind.Name => Describe(initializer(value.symbol), budget - 1),
                NodeKind.Assert when RecordAsAssertion(value, c) => Describe(value.left, budget - 1),
                NodeKind.Property when value is { left: not 0, right: 0, third: 0, fourth: 0, children: 0 } =>
                    Describe(value.left, budget - 1)?.FirstOrDefault(field => field.Name == value.name)?.Nested,
                _ => null
            };
        }
    }

    static string PayloadRegExpStorage(int id, Compiler c, MlirCapturePlan captures = null)
    {
        var value = get_node(id, c);
        if (value is { kind: NodeKind.Construct, left: not 0 } &&
            get_node(value.left, c) is { kind: NodeKind.BuiltinNamespace } target &&
            is_text(get_token(target.token, c).text, "RegExp", c))
            return MlirCapturePlan.RegExpStorage;
        if (value.regexp_literal || captures?.RegExpConstructions.Contains(id) == true)
            return MlirCapturePlan.RegExpStorage;
        if (captures == null) return null;
        if (captures.TryReadStableStaticRegExpField(id, out _) ||
            captures.PlainClasses.Reads.TryGetValue(id, out var read) &&
                read.Storage == MlirCapturePlan.RegExpStorage)
            return MlirCapturePlan.RegExpStorage;
        return null;
    }

    internal static Field[] LiteralFields(int id, Compiler c, bool allowNested = false, int budget = 16,
        Func<int, string> leafStorage = null, Func<int, int> literalMethod = null, Func<int, int> storedClosure = null,
        Func<int, int, Field[]> recordReference = null, Dictionary<int, LiteralInitializer[]> initializers = null,
        bool allowDeletionHint = false, Func<int, bool> packedPrimitive = null,
        Func<int, int, Field> describeField = null)
    {
        if (budget == 0) return null;
        Node N(int entry) => get_node(entry, c);

        var node = N(id);
        bool deletionHint = allowDeletionHint && HasLiteralDeletionHint(node, c);
        if (node.kind != NodeKind.Object || node.constant || node.left != 0 || node.right != 0 && !deletionHint ||
            node.third != 0 || node.fourth != 0 || node.children == 0) return null;
        var fields = new List<Field>();
        var fieldIndices = new Dictionary<int, int>();
        List<LiteralInitializer> ordered = null;
        bool layoutChanged = false;
        // The frontend inserts an inert spread to keep the general path dictionary-backed.
        for (int child = deletionHint ? N(node.children).next : node.children; child != 0; child = N(child).next)
        {
            var field = N(child);
            if (field.kind == NodeKind.Spread)
            {
                if (initializers == null || field is not { left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                    !is_text(get_token(field.token, c).text, "...", c)) return null;
                var source = recordReference?.Invoke(field.left, budget - 1);
                if (source == null || source.Any(item => item.MethodSymbol != 0 || item.Alternative != null)) return null;
                ordered ??= fields.Select(item => new LiteralInitializer(item)).ToList();
                ordered.Add(new(null, field.left, source));
                foreach (var item in source)
                    if (!Include(item)) return null;
                continue;
            }
            if (field.kind != NodeKind.Property || field.name == 0 || field.left == 0 ||
                field.right != 0 || field.third != 0 || field.fourth != 0 || field.children != 0 ||
                field.constant || is_text(field.name, "__proto__", c))
                return null;
            int size = text_size(field.name, c);
            if (size == 0 || Enumerable.Range(0, size).Any(offset => text_byte(field.name, offset, c) == 0))
                return null;
            if (describeField?.Invoke(id, child) is {} described)
            {
                if (!IncludeInitializer(described)) return null;
                continue;
            }
            int closure = storedClosure?.Invoke(field.left) ?? 0;
            if (closure != 0)
            {
                if (!IncludeInitializer(new(field.name, field.left, null, StoredClosure: closure))) return null;
                continue;
            }
            var value = N(field.left);
            string storage = packedPrimitive?.Invoke(field.left) == true ? MlirCapturePlan.PrimitiveValueStorage :
                value.type == 0 ? null : get_type(value.type, c).kind switch
            {
                TypeKind.Number => "!tsnet.number",
                TypeKind.Boolean => "!tsnet.optional_boolean",
                TypeKind.String when DefinedStringLiteral(field.left, c) => "!tsnet.string",
                _ => null
            };
            Field[] nested = null;
            if (storage == null && allowNested)
                nested = value.kind == NodeKind.Object
                    ? LiteralFields(field.left, c, allowNested: true, budget: budget - 1,
                        leafStorage: leafStorage, literalMethod: literalMethod, storedClosure: storedClosure,
                        recordReference: recordReference, initializers: initializers, packedPrimitive: packedPrimitive,
                        describeField: describeField)
                    : recordReference?.Invoke(field.left, budget - 1);
            if (nested == null) storage ??= leafStorage?.Invoke(field.left);
            int method = storage == null && nested == null && value.kind == NodeKind.FunctionValue
                ? literalMethod?.Invoke(field.left) ?? 0 : 0;
            if (storage == null && nested == null && method == 0) return null;
            if (!IncludeInitializer(new(field.name, field.left, storage, nested, MethodSymbol: method))) return null;
        }
        if (ordered != null)
        {
            if (layoutChanged && !FilterReplacedSpreadFields()) return null;
            initializers[id] = ordered.ToArray();
        }
        return fields.ToArray();

        bool FilterReplacedSpreadFields()
        {
            var lastWriters = new HashSet<int>();
            var explicitWinners = new HashSet<int>();
            for (int index = ordered.Count - 1; index >= 0; index--)
            {
                var step = ordered[index];
                if (step.Field is {} direct)
                {
                    if (!SameField(direct, fields[fieldIndices[direct.Name]])) return false;
                    if (lastWriters.Add(direct.Name)) explicitWinners.Add(direct.Name);
                    continue;
                }
                var copies = new List<Field>();
                foreach (var field in step.SpreadFields)
                {
                    lastWriters.Add(field.Name);
                    var final = fields[fieldIndices[field.Name]];
                    if (SameField(field, final))
                    {
                        copies.Add(field);
                        continue;
                    }
                    // The source expression still runs. This data field is
                    // replaced by an unconditional own initializer.
                    if (!explicitWinners.Contains(field.Name) || field.Optional || field.OwnKeyFlag != 0 ||
                        final.MethodSymbol != 0 || final.Optional || final.OwnKeyFlag != 0) return false;
                }
                if (copies.Count != step.SpreadFields.Length)
                    ordered[index] = step with { FieldsToCopy = copies.ToArray() };
            }
            return true;
        }

        bool IncludeInitializer(Field field)
        {
            ordered?.Add(new(field));
            return Include(field);
        }

        bool Include(Field field)
        {
            if (fieldIndices.TryAdd(field.Name, fields.Count))
            {
                fields.Add(field);
                return true;
            }
            int index = fieldIndices[field.Name];
            if (ordered == null) return false;
            layoutChanged |= !SameField(fields[index], field);
            fields[index] = field;
            return true;
        }
    }

    internal void SelectLiteralLists(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => get_node(id, c);
        var declarations = captures.Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        bool ConstantBinding(MlirLexicalBinding binding) =>
            binding.Source.kind == NodeKind.Variable && binding.Source.constant && binding.Source.fourth == 0 &&
            !binding.IsVar && !binding.IsParameter && declarations[binding.Storage.symbol].Count() == 1;
        bool StableListBinding(MlirLexicalBinding binding) =>
            ConstantBinding(binding) ||
            binding.Source is { kind: NodeKind.Variable, left: not 0, fourth: 0 } &&
            !binding.IsVar && !binding.IsParameter && declarations[binding.Storage.symbol].Count() == 1 &&
            names[binding.Storage.symbol].All(read =>
                ReadOnlyUse(read, c, captures.Parents, stopAtOuterProperty: true));
        bool LocalConstant(MlirLexicalBinding binding) => ConstantBinding(binding) &&
            binding.Scope > 0 && !captures.Captured.Contains(binding.Storage.symbol);
        bool CapturedList(MlirLexicalBinding binding) => StableListBinding(binding) && binding.Scope > 0 &&
            captures.CapturedOnlyByLocalArrows(binding.Storage.symbol);
        var module = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var candidates = captures.Declarations.Where(entry => StableListBinding(entry.Value) &&
            (entry.Value.Scope > 0 || module.Contains(entry.Key))).Where(entry =>
        {
            var binding = entry.Value;
            if (ListAttachments.ContainsKey(binding.Storage.symbol)) return true;
            return binding.Storage.type != 0 && binding.Source.left != 0 &&
                N(binding.Source.left).kind is NodeKind.Array or NodeKind.Call &&
                get_type(binding.Storage.type, c) is { kind: TypeKind.Array, element: not 0 } type &&
                (get_type(type.element, c).kind is TypeKind.Shape or TypeKind.RecordUnion ||
                 IsNestedRecordList(type.element, c) ||
                 get_type(type.element, c).kind == TypeKind.Any &&
                 (CanInferFactoryList(binding) || prototypePushArguments.Count != 0 ||
                  NonemptyRecordArray(binding.Source.left))) &&
                !Lists.ContainsKey(binding.Storage.symbol);
        }).ToArray();
        var sparseCandidates = captures.Declarations.Where(entry => ConstantBinding(entry.Value) &&
            entry.Value.Scope > 0 && entry.Value.Source.left != 0 && entry.Value.Storage.type != 0 &&
            get_type(entry.Value.Storage.type, c) is { kind: TypeKind.Array, element: not 0 } array &&
            get_type(array.element, c).kind is TypeKind.Shape or TypeKind.Any or TypeKind.RecordUnion &&
            OrdinaryArray(entry.Value.Source.left)).ToArray();
        var fieldCandidates = captures.Declarations.Values.Where(binding => LocalConstant(binding) &&
            binding.Source.left != 0 && binding.Storage.type != 0 &&
            get_type(binding.Storage.type, c).kind == TypeKind.Shape && N(binding.Source.left).kind == NodeKind.Object &&
            !LocalInstances.ContainsKey(binding.Storage.symbol) && !RecordLiterals.ContainsKey(binding.Source.left))
            .Select(binding => (Binding: binding, Literals: RecordListFieldLiterals(binding, c).ToArray()))
            .Where(candidate => candidate.Literals.Length != 0).ToArray();
        var stringArrayRecords = module.Where(id => captures.Declarations.TryGetValue(id, out var binding) &&
            ConstantBinding(binding) && binding.Source.left != 0 && N(binding.Source.left).kind == NodeKind.Object)
            .Select(id => captures.Declarations[id]).ToArray();
        var defaults = captures.Declarations.Where(entry => entry.Value.IsParameter &&
            EmptyArrayDefault(entry.Value.Source, c) &&
            !captures.TypedArrayBindings.ContainsKey(entry.Value.Storage.symbol) &&
            declarations[entry.Value.Storage.symbol].Count() == 1).ToArray();
        var suppliedParameters = captures.Declarations.Values.Where(binding => binding.IsParameter &&
            !binding.Source.constant && OrdinaryForwardingParameter(binding.Source) &&
            declarations[binding.Storage.symbol].Count() == 1 &&
            !captures.TypedArrayBindings.ContainsKey(binding.Storage.symbol) &&
            (captures.ClosedArrayParameters.Contains(binding.Storage.symbol) ||
             binding.Storage.type != 0 && get_type(binding.Storage.type, c) is { kind: TypeKind.Array, element: not 0 } type &&
             get_type(type.element, c).kind is TypeKind.Shape or TypeKind.Any or TypeKind.RecordUnion)).Select(binding => binding.Storage.symbol).ToHashSet();
        var assigned = captures.Declarations.Values.Where(binding => UninitializedListBinding(binding) &&
            !captures.Captured.Contains(binding.Storage.symbol) && !Lists.ContainsKey(binding.Storage.symbol) &&
            declarations[binding.Storage.symbol].Count() == 1 && binding.Storage.type != 0 &&
            get_type(binding.Storage.type, c) is { kind: TypeKind.Array, element: not 0 } array &&
            get_type(array.element, c).kind is TypeKind.Shape or TypeKind.Any or TypeKind.RecordUnion).ToArray();
        bool hasDirectRecordArrayReturn = ids.Any(id => N(id).kind == NodeKind.Array &&
            N(id).type != 0 && get_type(N(id).type, c) is { kind: TypeKind.Array, element: not 0 } array &&
            get_type(array.element, c).kind is TypeKind.Shape or TypeKind.RecordUnion &&
            N(captures.Parents.at(id)) is { kind: NodeKind.Return, left: var value } && value == id);
        if (candidates.Length == 0 && sparseCandidates.Length == 0 && fieldCandidates.Length == 0 && stringArrayRecords.Length == 0 &&
            defaults.Length == 0 && assigned.Length == 0 && captures.SingletonListParameters.Count == 0 &&
            suppliedParameters.Count == 0 && captures.WeakMapListPlans.Count == 0 && classRecordListFlows.Count == 0 &&
            classChildListArguments.Count == 0 && !hasDirectRecordArrayReturn) return;

        int Parent(int id) => captures.Parents.at(id);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = RecordIncomingEdges(c);
        DenseStringArrayProof density = null;
        Dictionary<int, RootCallSites> directCalls = null;
        Dictionary<int, RootCallSites> listCallSites = null;
        Dictionary<int, RootCallSites> localCalls = null;
        Dictionary<int, (RootCallSites Sites, int Index)> callsById = null;
        ILookup<int, int> returns = null;
        int[] argumentUses = null;
        var defaultListBindings = new HashSet<int>();
        var returnedClassListBindings = new HashSet<int>();

        Dictionary<int, RootCallSites> DirectCalls() =>
            directCalls ??= FindRootCallSites(c, captures, names,
                ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol), incoming,
                canOmit: captures.HasScheduledCallbackDefault, supportsDefault: captures.HasScheduledCallbackDefault)
                .ToDictionary(site => site.Function.symbol);

        Dictionary<int, RootCallSites> LocalCalls() =>
            localCalls ??= captures.LocalRecordCallCandidates.ToDictionary(site => site.Function.symbol);

        Dictionary<int, RootCallSites> ListCallSites() =>
            listCallSites ??= DirectCalls().Values
                .Where(site => !captures.ScheduledListCallbackSites.ContainsKey(site.Function.symbol))
                .Concat(ClosedClassCallSites(c, captures, names, incoming, supportsListDefaults: true))
                .Concat(LocalCalls().Values).Concat(captures.ScheduledListCallbackSites.Values)
                .ToDictionary(site => site.Function.symbol);

        Dictionary<int, (RootCallSites Sites, int Index)> ListCallsById() =>
            callsById ??= ListCallSites().Values.SelectMany(sites =>
                sites.Calls.Select((id, index) => (id, sites, index)))
                .ToDictionary(entry => entry.id, entry => (entry.sites, entry.index));

        bool ReadOnly(int id) => ReadOnlyUse(id, c, captures.Parents);

        foreach (var (symbol, plan) in captures.WeakMapListPlans)
            SelectList(captures.Bindings[symbol], visitorCapture: false, weakMap: plan);

        if (classRecordListFlows.Count != 0)
        {
            var calls = Calls.ToLookup(call => call.Value, call => call.Key);
            foreach (var (origin, methods, forwarded) in classRecordListFlows)
            {
                var uses = methods.SelectMany(method => calls[method]).ToArray();
                if (uses.All(ClassMethodCalls.Contains) && forwarded.All(read => ClassMethodCalls.Contains(Parent(read))))
                    SelectList(null, visitorCapture: false, classOrigin: origin, classMethods: methods,
                        classUses: uses.Concat(forwarded));
            }
        }
        foreach (var arguments in classChildListArguments)
            if (arguments.All(read => ClassMethodCalls.Contains(Parent(read))))
                SelectList(null, visitorCapture: false, fieldArguments: arguments);
        foreach (var binding in stringArrayRecords)
            SelectStringArrayRecord(binding, c, captures, names, declarations, incoming);
        foreach (var (symbol, normalization) in captures.SingletonListParameters)
            if (!captures.Captured.Contains(symbol) && !Lists.ContainsKey(symbol))
                SelectList(declarations[symbol].Single().Value, visitorCapture: false, normalization: normalization);
        foreach (var binding in assigned)
        {
            var stores = names[binding.Storage.symbol].Where(use => !captures.InDeadBranch(use, c, incoming))
                .Select(use => (Use: use, Parent: Parent(use))).Where(site => site.Parent != 0 &&
                    N(site.Parent).left == site.Use && MlirCapturePlan.PlainAssignment(N(site.Parent), c))
                .Select(site => site.Parent).Take(2).ToArray();
            if (stores.Length == 1 && OrdinaryArray(N(stores[0]).right) && incoming[N(stores[0]).right] == 1)
                SelectList(binding, visitorCapture: false, initialStore: stores[0]);
        }
        if (defaults.Length != 0)
        {
            var calls = FindRootCallSites(c, captures, names,
                ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol), incoming,
                canOmit: OrdinaryDefaultParameter, supportsDefault: OrdinaryDefaultParameter)
                .Concat(ClosedClassCallSites(c, captures, names, incoming, supportsListDefaults: true)
                    .Where(site => CallbackNodes(c, site.Function.children).Any(id => EmptyArrayDefault(N(id), c))))
                .ToDictionary(site => site.Function.symbol);
            foreach (var (declaration, binding) in defaults)
            {
                int owner = FunctionOwner(declaration);
                int symbol = binding.Storage.symbol;
                if (owner == 0 || defaultListBindings.Contains(symbol) || Lists.ContainsKey(symbol) ||
                    !calls.TryGetValue(N(owner).symbol, out var sites)) continue;
                int position = Array.IndexOf(CallbackNodes(c, sites.Function.children).ToArray(), declaration);
                if (position < 0 || !names[symbol].All(reference =>
                {
                    int reader = FunctionOwner(reference);
                    int site = reader == owner ? reference : captures.InlineVisitorCreation(reader, owner, c, incoming);
                    return site != 0 && captures.InsideFunctionBody(site, owner, incoming, c);
                })) continue;
                SelectList(binding, captures.Captured.Contains(symbol),
                    sites.Arguments.Select(arguments => arguments[position]).ToHashSet(), defaultSite: sites);
            }
        }
        foreach (var (declaration, binding) in candidates)
        {
            int symbol = binding.Storage.symbol;
            if (defaultListBindings.Contains(symbol) || Lists.ContainsKey(symbol) ||
                literalLists.Any(list => list.Symbol == symbol || list.Flow?.Bindings.ContainsKey(symbol) == true)) continue;
            if (ListAttachments.ContainsKey(symbol))
            {
                SelectList(binding, visitorCapture: false);
                continue;
            }
            var type = get_type(binding.Storage.type, c);
            bool visitorCapture = false;
            if (returnedClassListBindings.Contains(symbol)) continue;
            if (binding.Scope > 0 && captures.Captured.Contains(symbol) && !CapturedList(binding))
            {
                int owner = FunctionOwner(declaration);
                if (owner == 0 || N(binding.Source.left).kind != NodeKind.Array) continue;
                if (!names[symbol].All(reference =>
                {
                    int reader = FunctionOwner(reference);
                    int site = reader == owner ? reference : captures.InlineVisitorCreation(reader, owner, c, incoming);
                    return site != 0 && captures.BindingPrecedes(declaration, site, incoming, c);
                })) continue;
                visitorCapture = true;
            }
            if (IsNestedRecordList(type.element, c))
            {
                if (!LocalConstant(binding) || N(binding.Source.left) is not { kind: NodeKind.Array, children: 0 }) continue;
                density ??= new(c, captures, names, declarations, incoming);
                if (PlanClosedRecordList(binding, binding.Source.left, true, names[binding.Storage.symbol],
                    c, captures, names, declarations, incoming, density) is {} rows)
                    literalLists.Add(rows);
            }
            // The frontend also reports object unions as Any. For a new literal
            // candidate, every initializer must prove its fields from the source.
            else
            {
                bool erasedElements = get_type(type.element, c).kind is TypeKind.Any or TypeKind.RecordUnion;
                bool factory = erasedElements && CanInferFactoryList(binding);
                int count = literalLists.Count;
                SelectList(binding, visitorCapture, requireLiteralFields:
                    erasedElements && !factory && prototypePushArguments.Count == 0);
                // Closed callers can supply a destination layout for a returned list.
                if (factory && literalLists.Count == count && names[binding.Storage.symbol].Any(reference =>
                    N(Parent(reference)) is { kind: NodeKind.Return } result && result.left == reference))
                    SelectList(binding, visitorCapture, inferStoredRows: true);
            }
        }
        // A closed array literal returned directly from a function has no
        // lexical binding for the list planner to start from. Seed the same
        // planner from that return value so its normal caller and use audits
        // can select a typed list result.
        var returnSites = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(FunctionOwner);
        foreach (var group in ids.Where(id => N(id).kind == NodeKind.Array &&
                N(Parent(id)) is { kind: NodeKind.Return, left: var value } && value == id)
            .GroupBy(id => FunctionOwner(Parent(id))))
        {
            if (group.Key == 0 || group.Count() != 1) continue;
            int functionId = get_symbol(N(group.Key).symbol, c).function;
            var function = N(functionId);
            int literal = group.Single();
            if (function is not { kind: NodeKind.Function, right: 0, internal_continuation: false, type: not 0 } ||
                get_type(function.type, c) is not { kind: TypeKind.Array, element: not 0 } result ||
                get_type(result.element, c).kind is not (TypeKind.Shape or TypeKind.RecordUnion) ||
                !AlwaysReturnsOrThrows(function.left, c) ||
                RecordReturnExpressions(function, c, captures, returnSites, incoming) is not [var exit] || exit != literal)
                continue;
            SelectList(null, visitorCapture: false, directReturnLiteral: literal);
        }
        HashSet<int> scheduledHosts = null;
        foreach (var (declaration, binding) in sparseCandidates)
            SelectSparseList(declaration, binding);
        foreach (var (binding, literals) in fieldCandidates)
        {
            density ??= new(c, captures, names, declarations, incoming);
            if (PlanRecordListFields(binding, literals, c, captures, names, declarations, incoming, density) is {} lists)
                literalLists.AddRange(lists);
        }
        if (suppliedParameters.Count != 0)
        {
            // These lists have no local initializer. Every caller supplies a
            // literal, and the function can read or forward it to a local alias.
            var functionsUsingArguments = ids.Where(id => N(id).kind == NodeKind.Arguments).Select(FunctionOwner).ToHashSet();
            var classSites = ClosedClassCallSites(c, captures, names, incoming)
                .Where(site => site.Calls.All(ClassMethodCalls.Contains));
            foreach (var site in DirectCalls().Values.Concat(classSites))
            {
                if (functionsUsingArguments.Contains(get_symbol(site.Function.symbol, c).function)) continue;
                int position = 0;
                foreach (int declaration in CallbackNodes(c, site.Function.children))
                {
                    int ordinal = position++;
                    int symbol = N(declaration).symbol;
                    if (!suppliedParameters.Contains(symbol) || Lists.ContainsKey(symbol) ||
                        captures.HasStaticBinding(symbol) || LocalInstances.ContainsKey(symbol) ||
                        literalLists.Any(list => list.Symbol == symbol || list.Flow?.Bindings.ContainsKey(symbol) == true) ||
                        !captures.Declarations.TryGetValue(declaration, out var binding) || !binding.IsParameter) continue;
                    bool visitorCapture = captures.Captured.Contains(symbol);
                    if (visitorCapture)
                    {
                        int owner = FunctionOwner(declaration);
                        if (owner == 0 || !names[symbol].All(reference =>
                        {
                            int reader = FunctionOwner(reference);
                            int use = reader == owner ? reference : captures.InlineVisitorCreation(reader, owner, c, incoming);
                            return use != 0 && captures.InsideFunctionBody(use, owner, incoming, c);
                        })) continue;
                    }
                    var actuals = site.Arguments.Select(arguments => arguments[ordinal]).ToArray();
                    if (actuals.Length != 0 && actuals.All(argument => argument != 0 &&
                        OrdinaryArray(argument, empty: visitorCapture)))
                        SelectList(binding, visitorCapture, suppliedArguments: actuals);
                }
            }
        }

        int FunctionOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        void SelectSparseList(int declaration, MlirLexicalBinding binding)
        {
            int symbol = binding.Storage.symbol;
            int literal = binding.Source.left;
            if (Lists.ContainsKey(symbol) || captures.TypedArrayBindings.ContainsKey(symbol) ||
                literalLists.Any(list => list.Symbol == symbol || list.Flow?.Bindings.ContainsKey(symbol) == true)) return;
            bool scheduledCapture = captures.Captured.Contains(symbol) && !CapturedList(binding);
            if (scheduledCapture)
            {
                // Scheduled readers must prove when they enter the body after layout selection.
                if (scheduledHosts == null)
                {
                    scheduledHosts = [];
                    foreach (int site in captures.TypedScheduledCalls.Keys)
                        for (int parent = Parent(site); parent != 0; parent = Parent(parent))
                            if (N(parent).kind == NodeKind.Function) scheduledHosts.Add(parent);
                }
                if (!scheduledHosts.Contains(FunctionOwner(declaration))) return;
            }

            var values = new List<int>();
            for (int item = N(literal).children; item != 0; item = N(item).next)
            {
                if (incoming[item] != 1 || N(item).kind == NodeKind.Spread) return;
                if (!IsAbsentSparseRecordItem(item, c)) values.Add(item);
            }

            var reads = new List<int>();
            var writes = new Dictionary<int, int?>();
            foreach (int reference in names[symbol])
            {
                int index = Parent(reference);
                if (index == 0 || incoming[reference] != 1 || incoming[index] != 1 ||
                    (!scheduledCapture && !captures.BindingPrecedes(declaration, reference, incoming, c)) ||
                    N(index) is not { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } access ||
                    access.left != reference || N(access.right).type == 0 ||
                    get_type(N(access.right).type, c).kind != TypeKind.Number) return;
                if (ReadOnly(index)) reads.Add(index);
                else
                {
                    int write = Parent(index);
                    if (write == 0 || incoming[write] != 1 ||
                        N(write) is not { left: not 0, right: not 0 } assignment || assignment.left != index ||
                        incoming[assignment.right] != 1 ||
                        !MlirCapturePlan.PlainAssignment(assignment, c) ||
                        !captures.DiscardedAssignment(write, c, incoming)) return;
                    if (!MlirCapturePlan.IsExplicitUndefined(assignment.right, c)) values.Add(assignment.right);
                    writes.Add(write, null);
                }
            }
            if (writes.Count == 0 || values.Count == 0) return;
            literalLists.Add(new(symbol, literal, false, [], [], [], reads, [], [], values, writes, null,
                Sparse: true, ScheduledCapture: scheduledCapture));
        }

        bool OrdinaryArray(int id, bool empty = false) =>
            empty ? EmptyRecordListLiteral(N(id)) : OrdinaryRecordListLiteral(N(id));

        bool NonemptyRecordArray(int id) => OrdinaryArray(id) &&
            N(id) is { children: not 0 } array && N(array.children).kind == NodeKind.Object;

        bool CanInferFactoryList(MlirLexicalBinding binding) =>
            LocalConstant(binding) && OrdinaryArray(binding.Source.left, empty: true) &&
            !captures.TypedArrayBindings.ContainsKey(binding.Storage.symbol);

        (RootCallSites Sites, int[] Arguments, int[] Literals, int[][] Aliases,
            (RootCallSites Sites, int Parameter, int[] Returns, int[] Arguments)[] Stages)?
            ForwardedListResult(int call)
        {
            if (!ListCallsById().TryGetValue(call, out var callSite)) return null;
            var sites = callSite.Sites;
            if (callSite.Index >= sites.Calls.Length || sites.Calls[callSite.Index] != call) return null;
            returns ??= ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(FunctionOwner);
            var stages = new List<(RootCallSites Sites, int Parameter, int[] Returns, int[] Arguments)>();
            var visited = new HashSet<int>();
            int[] rootInputs = null;
            while (true)
            {
                int function = get_symbol(sites.Function.symbol, c).function;
                var target = N(function);
                if (target.kind != NodeKind.Function || target.right != 0 || target.internal_continuation ||
                    get_type(target.type, c).kind != TypeKind.Array || sites.Calls.Length == 0 ||
                    !visited.Add(sites.Function.symbol)) return null;
                var exits = RecordReturnExpressions(target, c, captures, returns, incoming);
                if (exits.Length == 0 || !AlwaysReturnsOrThrows(target.left, c)) return null;
                int expression = exits[0];
                int symbol;
                int position;
                if (exits.Length == 1 && N(expression) is { kind: NodeKind.Call } returnedCall &&
                    ListCallsById().TryGetValue(expression, out var nested) &&
                    nested.Sites.Calls.Length == 1 && nested.Sites.Calls[0] == expression &&
                    nested.Index < nested.Sites.Arguments.Length &&
                    FunctionOwner(expression) == function)
                {
                    var parameters = CallbackNodes(c, sites.Function.children).ToArray();
                    var nestedArguments = nested.Sites.Arguments[nested.Index];
                    position = Array.FindIndex(parameters, parameter =>
                        nestedArguments.Any(argument => N(argument) is { kind: NodeKind.Name } name &&
                            name.symbol == N(parameter).symbol));
                    if (position < 0) return null;
                    symbol = N(parameters[position]).symbol;
                    if (nestedArguments.Count(argument => N(argument) is { kind: NodeKind.Name } name &&
                        name.symbol == symbol) != 1 || !UnreassignedParameter(symbol, parameters[position])) return null;
                    stages.Add((sites, symbol, exits, sites.Arguments.Select(arguments =>
                        position < arguments.Length ? arguments[position] : 0).ToArray()));
                    sites = nested.Sites;
                    continue;
                }
                if (exits.Any(exit => N(exit) is not { kind: NodeKind.Name } value ||
                    value.symbol != N(expression).symbol)) return null;
                symbol = N(expression).symbol;
                var terminalParameters = CallbackNodes(c, sites.Function.children).ToArray();
                position = Array.FindIndex(terminalParameters, id => N(id).symbol == symbol);
                if (position < 0 || !UnreassignedParameter(symbol, terminalParameters[position])) return null;
                var arguments = sites.Arguments.Select(actuals => position < actuals.Length ? actuals[position] : 0).ToArray();
                if (arguments.Length == 0 || arguments.Any(argument => argument == 0)) return null;
                stages.Add((sites, symbol, exits, arguments));
                rootInputs = stages[0].Arguments;
                break;
            }

            bool UnreassignedParameter(int symbol, int parameterId)
            {
                var parameter = N(parameterId);
                return OrdinaryForwardingParameter(parameter) && parameter.left == 0 && parameter.type != 0 &&
                    get_type(parameter.type, c).kind == TypeKind.Array && !captures.Captured.Contains(symbol) &&
                    !captures.TypedArrayBindings.ContainsKey(symbol) && declarations[symbol].Count() == 1 &&
                    captures.Declarations.TryGetValue(parameterId, out var declaration) && declaration.IsParameter &&
                    !names[symbol].Any(reference =>
                    {
                        int parent = Parent(reference);
                        return parent != 0 && N(parent) is { kind: NodeKind.Assign, left: not 0 } assignment &&
                            assignment.left == reference;
                    });
            }

            (int Literal, int[] Aliases) SourceLiteral(int input)
            {
                if (input == 0 || incoming[input] != 1) return (0, []);
                if (OrdinaryArray(input)) return (input, []);
                var aliases = new List<int>();
                var seen = new HashSet<int>();
                int source = input;
                while (N(source) is { kind: NodeKind.Name } name)
                {
                    if (!seen.Add(name.symbol) || declarations[name.symbol].Count() != 1) return (0, []);
                    var binding = declarations[name.symbol].Single().Value;
                    if (!ConstantBinding(binding) || binding.Source.left == 0 || incoming[binding.Source.left] != 1)
                        return (0, []);
                    aliases.Add(name.symbol);
                    source = binding.Source.left;
                    if (OrdinaryArray(source)) return (source, aliases.ToArray());
                }
                return (0, []);
            }
            var sources = rootInputs.Select(SourceLiteral).ToArray();
            var literals = sources.Select(source => source.Literal).ToArray();
            if (rootInputs.Length == 0 || literals.Any(literal => literal == 0)) return null;
            var root = stages[0];
            return (root.Sites, rootInputs, literals,
                sources.Select(source => source.Aliases).ToArray(), stages.ToArray());
        }

        bool UninitializedListBinding(MlirLexicalBinding binding) => binding is
            { IsVar: false, IsParameter: false, Scope: > 0, Source:
                { kind: NodeKind.Variable, constant: false, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } source } &&
            MlirCapturePlan.IsExplicitUndefined(source.left, c);

        void SelectList(MlirLexicalBinding binding, bool visitorCapture, HashSet<int> defaultArguments = null,
            MlirCapturePlan.SingletonListNormalization normalization = default, int initialStore = 0,
            int[] suppliedArguments = null, MlirCapturePlan.WeakMapListPlan weakMap = null,
            RecordList classOrigin = null, int[] classMethods = null, IEnumerable<int> classUses = null,
            bool requireLiteralFields = false, bool inferStoredRows = false, int[] fieldArguments = null,
            RootCallSites defaultSite = default, int directReturnLiteral = 0)
        {
            int list = binding?.Storage.symbol ?? 0;
            var attachment = ListAttachments.GetValueOrDefault(list);
            var forwardedResult = binding != null && binding.Source.left != 0 && N(binding.Source.left).kind == NodeKind.Call
                ? ForwardedListResult(binding.Source.left) : null;
            int literal = classOrigin?.Literal ?? (directReturnLiteral != 0 ? directReturnLiteral : weakMap != null ? 0 : initialStore != 0 ? N(initialStore).right : normalization.Assignment != 0
                ? normalization.Literal : attachment?.Literal ?? (forwardedResult is {} forwarded
                    ? forwarded.Literals[0] : binding?.Source.left ?? 0));
            var sourceLiteral = literal == 0 ? default : N(literal);
            bool suppliedEmpty = suppliedArguments != null && suppliedArguments.All(argument => EmptyRecordListLiteral(N(argument)));
            int nullableItem = normalization.Input;
            int initializerItem = sourceLiteral.children;
            if (initialStore != 0 && initializerItem != 0 && N(initializerItem) is { kind: NodeKind.Name, next: 0 } singletonParameter &&
                captures.ClosedRecordParameters.Contains(singletonParameter.symbol))
                nullableItem = initializerItem;
            Field[] layout = classOrigin == null ? null : classRecordListLayouts[classOrigin.Literal].Fields;
            var fieldsByName = layout == null ? new Dictionary<int, Field>() : layout.ToDictionary(field => field.Name);
            var records = new Dictionary<int, Field[]>(classOrigin?.Records ?? []);
            var lengths = new HashSet<int>(classOrigin?.Lengths ?? []);
            var pushes = new HashSet<int>(classOrigin?.Pushes ?? []);
            var pendingForwardedPushes = classOrigin?.ForwardedPushes is {} plannedPushes
                ? new HashSet<int>(plannedPushes) : null;
            var pops = new HashSet<int>(classOrigin?.Pops ?? []);
            var atReads = new HashSet<int>(classOrigin?.AtReads ?? []);
            var indices = new List<int>(classOrigin?.Indices ?? []);
            var copies = new HashSet<int>();
            var copyMaps = new Dictionary<int, RecordMap>();
            var sorts = new Dictionary<int, RecordSort>();
            var predicates = new Dictionary<int, RecordPredicate>();
            var iterations = new HashSet<int>();
            var reversals = new HashSet<int>();
            var deferredItems = new List<int>(classOrigin?.DeferredItems ?? []);
            var replacements = new Dictionary<int, int?>();
            var flow = new RecordListFlow([], [], [], [], [], defaultArguments != null)
            {
                FieldArguments = fieldArguments ?? [],
            };
            var requiredArguments = new Dictionary<int, int[]>();
            var requiredReturns = new Dictionary<int, int[]>();
            var requiredStores = new Dictionary<int, int[]>();
            var argumentBindings = new Dictionary<int, int>();
            var checkedValues = new HashSet<int>();
            bool differentLiteralRows = classOrigin?.DifferentLiteralRows == true;
            // A declared union permits distinct literal rows, but every row still
            // needs a mergeable scalar layout before the list can stay typed.
            bool declaredUnionRows = binding is { Storage: { type: not 0 } } &&
                get_type(binding.Storage.type, c) is { kind: TypeKind.Array, element: not 0 } declaredArray &&
                get_type(declaredArray.element, c).kind == TypeKind.RecordUnion ||
                directReturnLiteral != 0 && N(directReturnLiteral).type != 0 &&
                get_type(N(directReturnLiteral).type, c) is { kind: TypeKind.Array, element: not 0 } returnedArray &&
                get_type(returnedArray.element, c).kind == TypeKind.RecordUnion;
            var requiredClassFields = differentLiteralRows
                ? layout.Where(field => classOrigin.Records.Values.Concat(classOrigin.ProducerRows ?? [])
                    .All(row => row.Any(item => item.Name == field.Name))).ToArray()
                : [];

            bool IncludeItems(int first, bool requireFields = false)
            {
                for (int item = first; item != 0; item = N(item).next)
                {
                    if (incoming[item] != 1) return false;
                    if (declaredUnionRows && N(item).type != 0 &&
                        get_type(N(item).type, c).kind is TypeKind.Any or TypeKind.Unknown) return false;
                    int initializer = item;
                    Field[] fields;
                    if (prototypePushArguments.TryGetValue(item, out var prototype))
                    {
                        initializer = prototype.Creation;
                        fields = PrototypeCreations[initializer].Layout;
                    }
                    else fields = LiteralFields(item, c,
                        leafStorage: classOrigin == null && !inferStoredRows && fieldArguments == null && !declaredUnionRows
                            ? null : value => OptionalStringStorage(value, c));
                    if (fields == null)
                    {
                        if (requireFields) return false;
                        if (N(item).kind is not (NodeKind.Name or NodeKind.Object or NodeKind.Call) &&
                            !(suppliedArguments != null && N(item).kind == NodeKind.Index) &&
                            !RecordAsAssertion(N(item), c)) return false;
                        deferredItems.Add(item);
                        continue;
                    }
                    if (layout == null)
                    {
                        layout = fields;
                        foreach (var field in fields) fieldsByName.Add(field.Name, field);
                    }
                    else if (fields.Length != layout.Length || fields.Any(field =>
                        !fieldsByName.TryGetValue(field.Name, out var expected) ||
                        expected.Storage != field.Storage && (classOrigin == null && fieldArguments == null ||
                            field.Storage != "!tsnet.string" || expected.Storage != "!tsnet.optional_string")))
                    {
                        bool closedUnionRows = declaredUnionRows && deferredItems.Count == 0 &&
                            OptionalLiteralListFields(records.Values.Append(fields).ToArray(), c) != null;
                        if (!requireLiteralFields && !inferStoredRows &&
                            !closedUnionRows &&
                            (classOrigin is not { DifferentLiteralRows: true } ||
                             fields.Any(field => !fieldsByName.TryGetValue(field.Name, out var expected) ||
                                field.Storage != expected.Storage && OptionalCopyStorage(field.Storage) != expected.Storage) ||
                             requiredClassFields.Any(field => fields.All(item => item.Name != field.Name)))) return false;
                        differentLiteralRows = true;
                    }
                    if (!records.TryAdd(initializer, fields)) return false;
                }
                return true;
            }

            RecordMap map = null;
            if (sourceLiteral.kind == NodeKind.Call)
            {
                density ??= new(c, captures, names, declarations, incoming);
                map = PlanRecordMap(literal, c, captures, names, declarations, incoming, density);
                if (map == null) return;
                layout = map.Fields;
                foreach (var field in layout) fieldsByName.Add(field.Name, field);
                records.Add(map.Element, layout);
            }
            else if (!IncludeItems(sourceLiteral.children, requireLiteralFields)) return;
            int[] mapReads = weakMap?.Calls.Where(call => call.Value == "get").Select(call => call.Key).ToArray() ?? [];
            var pending = fieldArguments != null ? new Queue<int>(fieldArguments) :
                classOrigin != null ? new Queue<int>(classUses) : weakMap != null ? new Queue<int>(mapReads) :
                directReturnLiteral != 0 ? new Queue<int>([directReturnLiteral]) :
                initialStore == 0 ? new Queue<int>(names[list]) : new Queue<int>();
            if (forwardedResult is {} result)
            {
                foreach (var stage in result.Stages)
                {
                    if (!flow.Bindings.TryAdd(stage.Parameter, false) ||
                        !requiredReturns.TryAdd(stage.Sites.Function.symbol, stage.Returns) ||
                        !requiredArguments.TryAdd(stage.Parameter, stage.Arguments)) return;
                    TrackLocalCall(stage.Sites);
                    checkedValues.UnionWith(stage.Returns);
                }
                for (int index = 0; index < result.Arguments.Length; index++)
                {
                    int argument = result.Arguments[index];
                    int inputLiteral = result.Literals[index];
                    checkedValues.Add(argument);
                    flow.SuppliedLiterals.Add(inputLiteral);
                    if (N(argument) is { kind: NodeKind.Name } name)
                    {
                        if (declarations[name.symbol].Count() != 1) return;
                        var (declaration, inputBinding) = declarations[name.symbol].Single();
                        if (!ConstantBinding(inputBinding) || !AddListBinding(name.symbol, inputBinding.Scope == 0)) return;
                        foreach (int reference in names[name.symbol]) pending.Enqueue(reference);
                    }
                    foreach (int alias in result.Aliases[index])
                    {
                        if (alias == (N(argument).kind == NodeKind.Name ? N(argument).symbol : 0)) continue;
                        if (declarations[alias].Count() != 1) return;
                        var (declaration, inputBinding) = declarations[alias].Single();
                        if (!ConstantBinding(inputBinding) || !AddListBinding(alias, inputBinding.Scope == 0)) return;
                        foreach (int reference in names[alias]) pending.Enqueue(reference);
                    }
                    if (inputLiteral != literal && !records.ContainsKey(inputLiteral) &&
                        !IncludeItems(N(inputLiteral).children, requireLiteralFields)) return;
                }
                foreach (var stage in result.Stages)
                    foreach (int reference in names[stage.Parameter]) pending.Enqueue(reference);
            }
            if (initialStore != 0)
            {
                if (!AssignListLocal(initialStore, N(initialStore).left)) return;
                checkedValues.Add(literal);
            }
            if (flow.HasDefault && (incoming[literal] != 1 || !defaultArguments.All(IncludeSuppliedList))) return;
            if (suppliedArguments != null && !suppliedArguments.All(IncludeSuppliedList)) return;
            if (weakMap != null && !weakMap.Inputs.All(IncludeSuppliedList)) return;
            while (pending.TryDequeue(out int reference))
            {
                if (reference == normalization.Input || reference == normalization.Target ||
                    captures.FoldedShapeGuardReads.Contains(reference) || captures.InDeadBranch(reference, c, incoming)) continue;
                if (!checkedValues.Add(reference)) continue;
                int id = Parent(reference);
                if (id == 0 || incoming[reference] != 1 || incoming[id] != 1) return;
                var member = N(id);
                if (attachment != null && member.left == reference &&
                    (id == attachment.Member || attachment.Reads.Contains(id))) continue;
                if (weakMap?.Inputs.Contains(reference) == true) continue;
                if (IsTruthRead(reference, c, captures.Parents, incoming)) continue;
                if (TrueComparison(id) is {} test && test.Value == reference)
                {
                    flow.TrueComparisons.Add(id, test);
                    continue;
                }
                if (member is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    (member.left == reference || member.right == reference) &&
                    get_token(member.token, c).text is var equality &&
                    (is_text(equality, "==", c) || is_text(equality, "===", c) ||
                     is_text(equality, "!=", c) || is_text(equality, "!==", c)))
                {
                    int other = member.left == reference ? member.right : member.left;
                    if (N(other).kind != NodeKind.Name || incoming[other] != 1) return;
                    flow.ReferenceComparisons.Add(id);
                    continue;
                }
                if (member is { kind: NodeKind.ForOf, constant: true, left: not 0, third: 0,
                        fourth: not 0, children: 0 } && member.right == reference && nullableItem == 0)
                {
                    iterations.Add(id);
                    continue;
                }
                if (member.third != 0 || member.fourth != 0) return;
                if (nullableItem != 0 &&
                    (member.left != reference || member.kind is not (NodeKind.Property or NodeKind.Index) ||
                     member.kind == NodeKind.Property && !is_text(member.name, "length", c) &&
                        !is_text(member.name, "some", c) && !is_text(member.name, "every", c)))
                    return;
                if (member.left != reference)
                {
                    if (member.right == reference && MlirCapturePlan.PlainAssignment(member, c))
                    {
                        if (binding?.Scope != 0 &&
                            N(member.left) is { kind: NodeKind.Property, left: not 0, name: not 0,
                                right: 0, third: 0, fourth: 0, children: 0 } field &&
                            !InheritedObjectProperty(field.name, c) && incoming[member.left] == 1 &&
                            captures.DiscardedAssignment(id, c, incoming))
                        {
                            flow.FieldStores.Add(id);
                            continue;
                        }
                        if (!AssignListLocal(id, member.left)) return;
                        continue;
                    }
                    if (suppliedArguments != null) return;
                    if (member.kind != NodeKind.Call ||
                        !(flow.HasDefault && defaultArguments.Contains(reference)) && !PassListArgument(id, reference)) return;
                    continue;
                }
                if (member is
                    { kind: NodeKind.Property, name: not 0, right: 0, children: 0, constant: false } &&
                    incoming[Parent(id)] == 1 &&
                    N(Parent(id)) is { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false } &&
                    !InheritedObjectProperty(member.name, c) &&
                    (binding is { Scope: > 0 } || fieldArguments != null && ReturnedListInitializer(reference)))
                {
                    flow.FieldInitializers.Add(reference);
                    continue;
                }
                if (member.kind == NodeKind.Return)
                {
                    if (suppliedArguments != null && !suppliedEmpty || !FollowReturns(FunctionOwner(id), reference)) return;
                }
                else if (RecordAsAssertion(member, c, list: true))
                {
                    flow.Assertions.Add(id);
                    pending.Enqueue(id);
                }
                else if (member is { kind: NodeKind.Binary, right: not 0, children: 0 } &&
                    is_text(get_token(member.token, c).text, "||", c))
                {
                    flow.PresentChoices.Add(id);
                    pending.Enqueue(id);
                }
                else if (member.kind == NodeKind.Variable && captures.Declarations.TryGetValue(id, out var alias))
                {
                    bool moduleAlias = alias.Scope == 0;
                    int symbol = alias.Storage.symbol;
                    if (alias.IsVar || alias.IsParameter || declarations[symbol].Count() != 1 ||
                        alias.Source is not { left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                        moduleAlias && (!module.Contains(id) || !alias.Source.constant) ||
                        !AddListBinding(symbol, moduleAlias)) return;
                    foreach (int read in names[symbol]) pending.Enqueue(read);
                }
                else if (member.kind == NodeKind.Expression) continue;
                else if (member.kind == NodeKind.OptionalChain && RecordListAtCall(member, c))
                    atReads.Add(id);
                else if (member.kind == NodeKind.Index && member.right != 0 && N(member.right).type != 0 &&
                    get_type(N(member.right).type, c).kind == TypeKind.Number)
                {
                    if (ReadOnly(id)) indices.Add(id);
                    else
                    {
                        if (nullableItem != 0 || suppliedArguments != null) return;
                        int assignment = Parent(id);
                        var write = N(assignment);
                        if (binding is not { Scope: > 0 } || N(reference).symbol != list ||
                            write.left != id || !MlirCapturePlan.PlainAssignment(write, c) ||
                            !Standalone(assignment) || N(write.right).next != 0 || !IncludeItems(write.right)) return;
                        var index = LiteralIndex(member.right);
                        if (index == null && N(member.right).kind != NodeKind.Update) return;
                        replacements.Add(assignment, index);
                    }
                }
                else if (member.kind == NodeKind.Property && member.right == 0 &&
                    is_text(member.name, "length", c) && ReadOnly(id))
                    lengths.Add(id);
                else if (suppliedArguments != null && !(visitorCapture && suppliedEmpty &&
                    member.kind == NodeKind.Property && is_text(member.name, "push", c)) &&
                    !(member.kind == NodeKind.Property &&
                      (is_text(member.name, "filter", c) || is_text(member.name, "some", c) ||
                       is_text(member.name, "every", c)))) return;
                else if (member.kind == NodeKind.Property && is_text(member.name, "at", c))
                {
                    int call = Parent(id);
                    if (call == 0 || incoming[call] != 1 || N(call).left != id || !RecordListAtCall(N(call), c)) return;
                    atReads.Add(call);
                }
                else if (member.kind == NodeKind.Property && member.right == 0 && is_text(member.name, "push", c))
                {
                    int call = Parent(id);
                    if (call == 0 || N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } operation ||
                        operation.left != id ||
                        pendingForwardedPushes?.Remove(call) != true && !IncludeItems(operation.children)) return;
                    pushes.Add(call);
                }
                else if (member is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } &&
                    is_text(member.name, "pop", c))
                {
                    int call = Parent(id);
                    if (!Standalone(call) || N(call) is not
                        { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: 0 } operation ||
                        operation.left != id) return;
                    pops.Add(call);
                }
                else if (member.kind == NodeKind.Property && member.right == 0 &&
                    is_text(member.name, "slice", c))
                {
                    int call = Parent(id);
                    if (call == 0 || incoming[call] != 1 ||
                        N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } operation ||
                        operation.left != id || !FullSlice(operation.children) || !copies.Add(call)) return;
                    pending.Enqueue(call);
                }
                else if (member.kind == NodeKind.Property && member.right == 0 && is_text(member.name, "map", c))
                {
                    int call = Parent(id);
                    if (layout == null || layout.Any(field => field.Optional || field.OwnKeyFlag != 0 ||
                            field.Storage is not ("!tsnet.number" or "!tsnet.optional_boolean" or "!tsnet.string")) ||
                        call == 0 || N(call).left != id ||
                        PlanRecordMap(call, c, captures, names, declarations, incoming, density, layout) is not {} copy ||
                        !copyMaps.TryAdd(call, copy)) return;
                    pending.Enqueue(call);
                }
                else if (member.kind == NodeKind.Property && member.right == 0 &&
                    (is_text(member.name, "some", c) || is_text(member.name, "every", c) || is_text(member.name, "filter", c)))
                {
                    int call = Parent(id);
                    bool some = is_text(member.name, "some", c);
                    bool filter = is_text(member.name, "filter", c);
                    if (MlirCapturePlan.MethodReceiver(N(call), filter ? "filter" : some ? "some" : "every", c) != reference ||
                        PlanRecordPredicate(call, reference, some, c, captures, incoming) is not {} predicate ||
                        !predicates.TryAdd(call, filter ? predicate with { Filter = true } : predicate)) return;
                    if (filter) pending.Enqueue(call);
                }
                else if (member.kind == NodeKind.Property && member.right == 0 && is_text(member.name, "reverse", c))
                {
                    int call = Parent(id);
                    if (call == 0 || incoming[call] != 1 ||
                        N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: 0 } operation ||
                        operation.left != id) return;
                    reversals.Add(reference);
                    pending.Enqueue(call);
                }
                else if (member.kind == NodeKind.Property && member.right == 0 && is_text(member.name, "sort", c))
                {
                    int call = Parent(id);
                    if (call == 0 || incoming[call] != 1 || N(call).left != id ||
                        PlanRecordSort(N(call), c, captures, incoming) is not {} sort ||
                        sort.Capture != 0 && !captures.CanBindSortCapture(sort.Capture, call)) return;
                    sorts.Add(call, sort);
                    pending.Enqueue(call);
                }
                else return;
            }
            // Every argument and every normal return must carry this layout.
            if (pendingForwardedPushes is { Count: > 0 } || requiredArguments.Values.Concat(requiredReturns.Values).Concat(requiredStores.Values)
                .Any(values => values.Any(value => !checkedValues.Contains(value))))
                return;
            if (declaredUnionRows && differentLiteralRows &&
                (deferredItems.Count != 0 || OptionalLiteralListFields(records.Values.ToArray(), c) == null)) return;
            flow.Results.UnionWith(requiredReturns.Keys);
            if (classMethods != null) flow.Results.UnionWith(classMethods);
            if (inferStoredRows && (!flow.HasFieldDestinations || deferredItems.Count != 0)) return;
            if (!ValidateNullableUses() || !ValidateCompletionUses()) return;
            if (differentLiteralRows && (deferredItems.Count != (classOrigin?.DeferredItems.Count ?? 0) || copyMaps.Count != 0 ||
                sorts.Count != 0 || records.Keys.Any(PrototypeCreations.ContainsKey))) return;
            if (copyMaps.Count != 0 && (replacements.Count != 0 || deferredItems.Count != 0 ||
                records.Keys.Any(PrototypeCreations.ContainsKey))) return;
            if (predicates.Count != 0 && (replacements.Count != 0 ||
                records.Keys.Any(PrototypeCreations.ContainsKey))) return;
            // Pop can reduce the minimum count assumed by the indexed-store proofs.
            if (pops.Count != 0 && replacements.Count != 0) return;
            if (flow.HasFieldDestinations && (replacements.Count != 0 || predicates.Count != 0 || copyMaps.Count != 0))
                return;
            foreach (var (assignment, index) in replacements)
                if (index is int offset ? offset >= MinimumCount(assignment) : !BoundedPostIncrement(assignment)) return;
            bool hasTypedUse = fieldArguments != null || classOrigin != null || attachment != null ||
                weakMap != null || indices.Count != 0 || sorts.Count != 0 || replacements.Count != 0 ||
                iterations.Count != 0 || reversals.Count != 0 || pops.Count != 0 || atReads.Count != 0 ||
                pushes.Count != 0 && layout != null ||
                (flow.HasDefault || normalization.Assignment != 0 || initialStore != 0 || suppliedArguments != null) &&
                (lengths.Count != 0 || pushes.Count != 0) ||
                visitorCapture && pushes.Count != 0 ||
                (flow.Results.Count != 0 || flow.Bindings.Count != 0 || CapturedList(binding) && pushes.Count != 0) &&
                lengths.Count != 0 || copyMaps.Count != 0 || predicates.Count != 0 || flow.HasFieldDestinations;
            // A field's other uses can provide the row layout for an empty initializer or field argument.
            bool emptyFieldSource = layout == null && flow.FieldInitializers.Count != 0 && sorts.Count == 0 &&
                weakMap == null && (literal == 0 || EmptyRecordListLiteral(sourceLiteral)) &&
                flow.SuppliedLiterals.All(input => EmptyRecordListLiteral(N(input)));
            bool layoutFromField = fieldArguments != null && sorts.Count == 0;
            if (!hasTypedUse || deferredItems.Count == 0 && !emptyFieldSource && !layoutFromField &&
                (layout == null || sorts.Values.Any(sort => sort.Reads.Any(read =>
                    !fieldsByName.TryGetValue(N(read).name, out var field) || field.Storage != "!tsnet.number")))) return;
            if (flow.SuppliedLiterals.Any(input => ListLiterals.TryGetValue(input, out var existing) &&
                !SameFieldLayout(existing, layout))) return;
            if (!inferStoredRows && predicates.Count == 0 && binding != null && CanInferFactoryList(binding) && binding.Storage.type != 0 &&
                get_type(binding.Storage.type, c) is { kind: TypeKind.Array, element: not 0 } array &&
                get_type(array.element, c).kind == TypeKind.Any && prototypePushArguments.Count == 0 &&
                !deferredItems.Any(item => N(item).kind == NodeKind.Call)) return;
            if (flow.HasDefault && deferredItems.Count != 0 &&
                (flow.FieldInitializers.Count == 0 || flow.OptionalResults.Contains(defaultSite.Function.symbol) ||
                 !requiredReturns.TryGetValue(defaultSite.Function.symbol, out var defaultReturns) ||
                 !defaultReturns.All(value => N(value) is { kind: NodeKind.Name } name && name.symbol == list))) return;
            // Fixed numeric records already have a lowering that can eliminate
            // list storage and checked index conversions.
            if (initialStore == 0 && !flow.HasDefault && suppliedArguments == null && flow.Results.Count == 0 &&
                flow.Bindings.Count == 0 && !flow.HasFieldDestinations && map == null && deferredItems.Count == 0 &&
                binding is { Scope: > 0 } && copies.Count == 0 && pushes.Count == 0 &&
                sorts.Count == 0 && replacements.Count == 0 && copyMaps.Count == 0 && predicates.Count == 0 &&
                iterations.Count == 0 && reversals.Count == 0 && pops.Count == 0 && atReads.Count == 0 &&
                layout.All(field => field.Storage == "!tsnet.number")) return;
            if ((iterations.Count != 0 || reversals.Count != 0) && deferredItems.Any(item => N(item).kind == NodeKind.Index)) return;
            var mapOutputBindings = new Dictionary<int, Field[]>();
            var changingMapBindings = new HashSet<int>();
            bool discoveredMapAlias;
            do
            {
                discoveredMapAlias = false;
                foreach (int symbol in flow.Bindings.Keys)
                {
                    if (mapOutputBindings.ContainsKey(symbol) || declarations[symbol].Count() != 1) continue;
                    var (_, outputBinding) = declarations[symbol].Single();
                    if (outputBinding is not { IsVar: false, IsParameter: false, Source:
                            { kind: NodeKind.Variable, constant: true, left: not 0 } }) continue;
                    if (copyMaps.TryGetValue(outputBinding.Source.left, out var outputMap) && outputMap.RecordReads != null)
                    {
                        mapOutputBindings.Add(symbol, outputMap.Fields);
                        if (!SameFieldLayout(layout, outputMap.Fields)) changingMapBindings.Add(symbol);
                        discoveredMapAlias = true;
                    }
                    else if (N(outputBinding.Source.left) is { kind: NodeKind.Name } alias &&
                        mapOutputBindings.TryGetValue(alias.symbol, out var aliasLayout))
                    {
                        mapOutputBindings.Add(symbol, aliasLayout);
                        if (changingMapBindings.Contains(alias.symbol)) changingMapBindings.Add(symbol);
                        discoveredMapAlias = true;
                    }
                }
            }
            while (discoveredMapAlias);
            bool SafeMappedListBinding(int symbol)
            {
                foreach (int read in names[symbol])
                {
                    int useId = Parent(read);
                    if (useId == 0 || incoming[read] != 1 || incoming[useId] != 1) return false;
                    var use = N(useId);
                    if (use.kind == NodeKind.Variable && use.left == read &&
                        captures.Declarations.TryGetValue(useId, out var alias) &&
                        flow.Bindings.ContainsKey(alias.Storage.symbol) && declarations[alias.Storage.symbol].Count() == 1)
                    {
                        var (_, local) = declarations[alias.Storage.symbol].Single();
                        if (!local.IsVar && !local.IsParameter && local.Source.constant && local.Source.left == read) continue;
                    }
                    if (use.kind == NodeKind.Property && use.left == read && use.right == 0 &&
                        is_text(use.name, "map", c) && copyMaps.ContainsKey(Parent(useId))) continue;
                    if (use.kind == NodeKind.Property && use.left == read && use.right == 0 &&
                        is_text(use.name, "length", c) && ReadOnly(useId)) continue;
                    if (use.kind == NodeKind.Index && use.left == read && use.right != 0 && N(use.right).type != 0 &&
                        get_type(N(use.right).type, c).kind == TypeKind.Number && ReadOnly(useId)) continue;
                    return false;
                }
                return true;
            }
            if (changingMapBindings.Any(symbol => !SafeMappedListBinding(symbol)))
                throw new MlirTypedRejectionException(
                    "Dynamic code is disabled. A mapped record list is written to or escapes its typed layout.");
            bool FlowListSymbol(int symbol) => symbol == list || flow.Bindings.ContainsKey(symbol);
            foreach (int comparison in flow.ReferenceComparisons)
            {
                var expression = N(comparison);
                if (N(expression.left) is not { kind: NodeKind.Name } left ||
                    N(expression.right) is not { kind: NodeKind.Name } right ||
                    !FlowListSymbol(left.symbol) || !FlowListSymbol(right.symbol)) return;
                var leftLayout = mapOutputBindings.GetValueOrDefault(left.symbol) ?? layout;
                var rightLayout = mapOutputBindings.GetValueOrDefault(right.symbol) ?? layout;
                if (!SameFieldLayout(leftLayout, rightLayout)) return;
            }
            literalLists.Add(new(list, literal, binding?.Scope == 0, records, lengths, pushes, indices, copies, sorts,
                deferredItems, replacements, map, Flow: flow, CopyMaps: copyMaps, Predicates: predicates,
                MapOutputBindings: mapOutputBindings,
                Normalization: normalization, NullableItem: nullableItem, Iterations: iterations, ReverseReceivers: reversals,
                Pops: pops, WeakMap: weakMap != null, AtReads: atReads, DifferentLiteralRows: differentLiteralRows));
            if (classOrigin != null || fieldArguments != null) returnedClassListBindings.UnionWith(flow.Bindings.Keys);
            if (flow.HasDefault)
            {
                defaultListBindings.Add(list);
                defaultListBindings.UnionWith(flow.Bindings.Keys);
            }

            bool CanBindList(int symbol, bool moduleBinding = false, bool scheduledParameter = false) =>
                !defaultListBindings.Contains(symbol) && !returnedClassListBindings.Contains(symbol) &&
                (moduleBinding || scheduledParameter || !captures.Captured.Contains(symbol)) &&
                !captures.HasStaticBinding(symbol) &&
                !captures.TypedArrayBindings.ContainsKey(symbol) && !Lists.ContainsKey(symbol) &&
                !LocalInstances.ContainsKey(symbol);

            bool AddListBinding(int symbol, bool moduleBinding, bool scheduledParameter = false) =>
                symbol != list && CanBindList(symbol, moduleBinding, scheduledParameter) &&
                flow.Bindings.TryAdd(symbol, moduleBinding);

            bool ReturnedListInitializer(int reference)
            {
                int source = reference;
                if (N(reference) is { kind: NodeKind.Name } local)
                {
                    if (!flow.Bindings.TryGetValue(local.symbol, out bool moduleAlias) || moduleAlias ||
                        declarations[local.symbol].Count() != 1) return false;
                    var (declaration, alias) = declarations[local.symbol].Single();
                    if (!LocalConstant(alias) || !captures.BindingPrecedes(declaration, reference, incoming, c) ||
                        FunctionOwner(declaration) != FunctionOwner(reference)) return false;
                    source = alias.Source.left;
                }
                return N(source).kind == NodeKind.Call && checkedValues.Contains(source) &&
                    ListCallsById().TryGetValue(source, out var result) &&
                    requiredReturns.ContainsKey(result.Sites.Function.symbol);
            }

            bool AssignListLocal(int assignment, int destination)
            {
                if (N(destination) is not { kind: NodeKind.Name, symbol: not 0 } local ||
                    incoming[destination] != 1 || !captures.DiscardedAssignment(assignment, c, incoming) ||
                    declarations[local.symbol].Count() != 1) return false;
                if (requiredStores.ContainsKey(local.symbol)) return true;
                var (declaration, binding) = declarations[local.symbol].Single();
                int owner = FunctionOwner(declaration);
                if (owner == 0 || FunctionOwner(assignment) != owner ||
                    !UninitializedListBinding(binding) ||
                    (assignment == initialStore ? !CanBindList(local.symbol) : !AddListBinding(local.symbol, false)))
                    return false;
                var writes = new HashSet<int>();
                var reads = new HashSet<int>();
                foreach (int use in names[local.symbol])
                {
                    if (captures.InDeadBranch(use, c, incoming)) continue;
                    if (incoming[use] != 1 || FunctionOwner(use) != owner) return false;
                    int parent = Parent(use);
                    var node = N(parent);
                    if (node.left == use && MlirCapturePlan.PlainAssignment(node, c))
                    {
                        if (incoming[parent] != 1 || !captures.DiscardedAssignment(parent, c, incoming)) return false;
                        writes.Add(parent);
                    }
                    else
                    {
                        if (!ReadOnlyUse(use, c, captures.Parents, stopAtOuterProperty: true)) return false;
                        reads.Add(use);
                    }
                }
                if (!writes.Contains(assignment) ||
                    !captures.ReadsHaveValue(declaration, false, reads, writes, c, incoming, followKnownBranches: true))
                    return false;
                requiredStores.Add(local.symbol, writes.Select(write => N(write).right).ToArray());
                flow.Uninitialized.Add(local.symbol);
                foreach (int use in reads) pending.Enqueue(use);
                return true;
            }

            bool IncludeSuppliedList(int actual)
            {
                if (RecordDefaultArgumentMissing(actual, c)) return true;
                if (incoming[actual] != 1) return false;
                int source = actual;
                if (N(actual) is { kind: NodeKind.Name } name)
                {
                    if (declarations[name.symbol].Count() != 1) return false;
                    var (id, supplied) = declarations[name.symbol].Single();
                    source = supplied.Source.left;
                    if (source == 0 || !ConstantBinding(supplied)) return false;
                    if (flow.SuppliedLiterals.Contains(source)) return flow.Bindings.ContainsKey(name.symbol);
                    bool moduleBinding = supplied.Scope == 0;
                    if (moduleBinding ? !module.Contains(id) : !names[name.symbol].All(read =>
                        captures.BindingPrecedes(id, read, incoming, c))) return false;
                    if (!AddListBinding(name.symbol, moduleBinding)) return false;
                    foreach (int read in names[name.symbol]) pending.Enqueue(read);
                }
                return incoming[source] == 1 && OrdinaryArray(source) && flow.SuppliedLiterals.Add(source) &&
                    IncludeItems(N(source).children);
            }

            bool PassListArgument(int call, int reference)
            {
                if (!ListCallsById().TryGetValue(call, out var target)) return false;
                int position = Array.IndexOf(target.Sites.Arguments[target.Index], reference);
                if (position < 0) return false;
                int parameterId = target.Sites.Function.children;
                for (int index = 0; index < position; index++) parameterId = N(parameterId).next;
                var parameter = N(parameterId);
                int symbol = parameter.symbol;
                argumentBindings.Add(reference, symbol);
                if (requiredArguments.ContainsKey(symbol)) return true;
                bool scheduledParameter = captures.Captured.Contains(symbol) &&
                    captures.IsScheduledRecordCallCandidate(target.Sites.Function.symbol);
                bool classMethod = ClassMethodCalls.Contains(call);
                bool hasDefault = classMethod && EmptyArrayDefault(parameter, c);
                if (!hasDefault && (parameter.constant || !OrdinaryForwardingParameter(parameter)) || parameter.type == 0 ||
                    get_type(parameter.type, c).kind is not (TypeKind.Array or TypeKind.Any) &&
                        !captures.ClosedArrayParameters.Contains(symbol) ||
                    declarations[symbol].Count() != 1 ||
                    !captures.Declarations.TryGetValue(parameterId, out var declaration) || !declaration.IsParameter ||
                    !AddListBinding(symbol, false, scheduledParameter)) return false;
                if (scheduledParameter) flow.ScheduledParameters.Add(symbol);
                var arguments = target.Sites.Arguments.Select(arguments => arguments[position]).ToArray();
                if (hasDefault)
                {
                    if (incoming[parameter.left] != 1 || !flow.SuppliedLiterals.Add(parameter.left)) return false;
                    flow.ForwardedDefaultParameters.Add(symbol);
                    arguments = arguments.Where(argument => !RecordDefaultArgumentMissing(argument, c)).ToArray();
                }
                if (classOrigin != null || classMethod)
                    foreach (int argument in arguments)
                    {
                        if (incoming[argument] == 1 && EmptyRecordListLiteral(N(argument)))
                        {
                            flow.SuppliedLiterals.Add(argument);
                            checkedValues.Add(argument);
                        }
                        else if (classOrigin != null && (OrdinaryArray(argument) ||
                            N(argument) is { kind: NodeKind.Name } local && declarations[local.symbol].Count() == 1 &&
                            declarations[local.symbol].Single().Value is {} binding && LocalConstant(binding) &&
                            OrdinaryArray(binding.Source.left)))
                        {
                            if (!IncludeSuppliedList(argument)) return false;
                            if (OrdinaryArray(argument)) checkedValues.Add(argument);
                        }
                    }
                if (captures.ScheduledListCallbackSites.ContainsKey(target.Sites.Function.symbol))
                {
                    foreach (int argument in arguments)
                        if (incoming[argument] == 1 && MlirCapturePlan.PureCallbackUndefined(argument, c))
                            flow.MissingScheduledArguments.Add(argument, symbol);
                    if (flow.MissingScheduledArguments.Count != 0)
                        arguments = arguments.Where(argument => !flow.MissingScheduledArguments.ContainsKey(argument)).ToArray();
                }
                requiredArguments.Add(symbol, arguments);
                TrackLocalCall(target.Sites);
                // Record all writes now so a use of the parameter cannot be
                // rejected before the flow reaches the assigned value.
                var stores = new List<int>();
                foreach (int use in names[symbol])
                {
                    if (captures.InDeadBranch(use, c, incoming)) continue;
                    int parent = Parent(use);
                    var write = N(parent);
                    if (write.left == use && MlirCapturePlan.PlainAssignment(write, c))
                    {
                        if (incoming[use] != 1 || incoming[write.right] != 1 || !Standalone(parent)) return false;
                        stores.Add(write.right);
                    }
                    else pending.Enqueue(use);
                }
                if (stores.Count != 0) requiredStores.Add(symbol, stores.ToArray());
                return true;
            }

            bool FullSlice(int argument) => argument == 0 ||
                incoming[argument] == 1 &&
                N(argument) is { kind: NodeKind.Number, next: 0, left: 0, right: 0, third: 0, fourth: 0, children: 0 } value &&
                number(get_token(value.token, c).text, c) == 0;

            RootCallSites ResultSites(int symbol) => defaultSite.Calls != null && defaultSite.Function.symbol == symbol
                ? defaultSite : ListCallSites().GetValueOrDefault(symbol);

            bool FollowReturns(int function, int reference)
            {
                if (function == 0) return false;
                var target = N(function);
                int symbol = target.symbol;
                if (requiredReturns.TryGetValue(symbol, out var knownExits)) return knownExits.Contains(reference);
                if (get_type(target.type, c).kind is not (TypeKind.Array or TypeKind.Any) ||
                    ListResults.ContainsKey(symbol) || RecordResults.ContainsKey(symbol) ||
                    captures.OwnedArrayReturns.ContainsKey(symbol) || captures.ReturnedClosureFactories.ContainsKey(symbol) ||
                    captures.ByteRecordReturns.Contains(symbol) || captures.ErrorResults.Contains(symbol)) return false;
                var sites = ResultSites(symbol);
                if (sites.Calls == null) return false;
                returns ??= ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(FunctionOwner);
                var exits = RecordReturnExpressions(target, c, captures, returns, incoming);
                if (exits.Length == 0 || exits.Any(exit => MlirCapturePlan.IsExplicitUndefined(exit, c)))
                {
                    var valued = new List<int>();
                    bool missing = !AlwaysReturnsOrThrows(target.left, c, FollowFinally);
                    foreach (int statement in returns[function])
                    {
                        if (captures.InEarlyDeadBranch(statement, c, incoming)) continue;
                        if (incoming[statement] != 1) return false;
                        int child = statement;
                        for (int parent = Parent(child); parent != function; parent = Parent(child))
                        {
                            if (parent == 0) return false;
                            var region = N(parent);
                            if (region.kind == NodeKind.Try && (region.left != child || !FollowFinally(region))) return false;
                            child = parent;
                        }
                        int value = N(statement).left;
                        if (value != 0 && incoming[value] != 1) return false;
                        if (value == 0 || MlirCapturePlan.IsExplicitUndefined(value, c))
                        {
                            missing = true;
                            if (value != 0) flow.UndefinedReturns.Add(statement);
                        }
                        else valued.Add(value);
                    }
                    if (missing) flow.OptionalResults.Add(symbol);
                    exits = valued.ToArray();
                }
                if (!exits.Contains(reference)) return false;
                requiredReturns.Add(symbol, exits);
                TrackLocalCall(sites);
                foreach (int call in sites.Calls) pending.Enqueue(call);
                return true;
            }

            bool FollowFinally(Node node) => node.right == 0 && node.third != 0 &&
                captures.LocalProtectedControlFlow(node.left, c, siblings: false, out _) &&
                captures.LocalProtectedControlFlow(node.third, c, siblings: false, out bool returns) && !returns;

            void TrackLocalCall(RootCallSites sites)
            {
                int symbol = sites.Function.symbol;
                if (LocalCalls().ContainsKey(symbol)) flow.LocalCalls.TryAdd(symbol, sites);
            }

            bool ValidateNullableUses()
            {
                // Follow absence from the calls that can actually return it.
                if (mapReads.Length == 0 && flow.OptionalResults.Count == 0 && flow.MissingScheduledArguments.Count == 0)
                    return true;
                var values = new Queue<int>(flow.OptionalResults.SelectMany(symbol => ResultSites(symbol).Calls));
                foreach (int read in mapReads) values.Enqueue(read);
                foreach (int parameter in flow.MissingScheduledArguments.Values.Distinct())
                    foreach (int read in names[parameter])
                    {
                        var write = N(Parent(read));
                        if (!captures.InDeadBranch(read, c, incoming) &&
                            (write.left != read || !MlirCapturePlan.PlainAssignment(write, c))) values.Enqueue(read);
                    }
                while (values.TryDequeue(out int reference))
                {
                    if (!flow.NullableValues.Add(reference)) continue;
                    int id = Parent(reference);
                    var consumer = N(id);
                    if (IsTruthRead(reference, c, captures.Parents, incoming)) continue;
                    if (flow.TrueComparisons.ContainsKey(id)) continue;
                    if (iterations.Contains(id) && consumer.right == reference) continue;
                    if (consumer.left == reference)
                    {
                        if (consumer.kind == NodeKind.Expression || indices.Contains(id) || lengths.Contains(id) ||
                            atReads.Contains(id) || consumer.kind == NodeKind.Property &&
                            (pushes.Contains(Parent(id)) || pops.Contains(Parent(id)) || atReads.Contains(Parent(id))))
                            continue;
                        if (flow.PresentChoices.Contains(id) && TrueLiteral(consumer.right))
                        {
                            // The fallback replaces undefined with true. Its result is not nullable here.
                            flow.CompletionChoices.Add(id);
                            continue;
                        }
                        if (flow.Assertions.Contains(id))
                        {
                            values.Enqueue(id);
                            continue;
                        }
                        if (consumer.kind == NodeKind.Return &&
                            requiredReturns.ContainsKey(N(FunctionOwner(id)).symbol))
                        {
                            int symbol = N(FunctionOwner(id)).symbol;
                            if (flow.OptionalResults.Add(symbol))
                                foreach (int call in ResultSites(symbol).Calls) values.Enqueue(call);
                            continue;
                        }
                        if (consumer.kind == NodeKind.Variable && flow.Bindings.ContainsKey(consumer.symbol))
                        {
                            foreach (int use in names[consumer.symbol]) values.Enqueue(use);
                            continue;
                        }
                    }
                    int binding = argumentBindings.GetValueOrDefault(reference);
                    if (binding == 0 && consumer.right == reference && MlirCapturePlan.PlainAssignment(consumer, c))
                        binding = N(consumer.left).symbol;
                    if (binding == 0 || !flow.Bindings.ContainsKey(binding)) return false;
                    if (flow.ForwardedDefaultParameters.Contains(binding)) continue;
                    foreach (int use in names[binding])
                    {
                        var write = N(Parent(use));
                        if (write.left != use || !MlirCapturePlan.PlainAssignment(write, c)) values.Enqueue(use);
                    }
                }
                return true;
            }

            bool ValidateCompletionUses()
            {
                // A read that accepted a list may still be invalid on the true alternative.
                var values = new Queue<int>(flow.CompletionChoices);
                var seen = new HashSet<int>();
                while (values.TryDequeue(out int reference))
                {
                    if (!seen.Add(reference) || captures.InDeadBranch(reference, c, incoming)) continue;
                    if (!checkedValues.Contains(reference)) return false;
                    int id = Parent(reference);
                    var consumer = N(id);
                    if (IsTruthRead(reference, c, captures.Parents, incoming) ||
                        flow.TrueComparisons.ContainsKey(id)) continue;
                    if (consumer.left != reference) return false;
                    if (consumer.kind == NodeKind.Expression) continue;
                    if (flow.PresentChoices.Contains(id) && TrueLiteral(consumer.right))
                    {
                        if (flow.CompletionChoices.Add(id)) values.Enqueue(id);
                        continue;
                    }
                    if (consumer.kind == NodeKind.Return)
                    {
                        int symbol = N(FunctionOwner(id)).symbol;
                        if (!requiredReturns.ContainsKey(symbol)) return false;
                        if (flow.CompletionResults.Add(symbol))
                            foreach (int call in ResultSites(symbol).Calls) values.Enqueue(call);
                        continue;
                    }
                    if (consumer.kind == NodeKind.Variable &&
                        flow.Bindings.TryGetValue(consumer.symbol, out bool moduleAlias))
                    {
                        if (moduleAlias || !consumer.constant || captures.Captured.Contains(consumer.symbol)) return false;
                        if (flow.CompletionBindings.Add(consumer.symbol))
                            foreach (int read in names[consumer.symbol])
                            {
                                if (captures.InDeadBranch(read, c, incoming)) continue;
                                if (FunctionOwner(read) != FunctionOwner(id) ||
                                    !captures.BindingPrecedes(id, read, incoming, c)) return false;
                                values.Enqueue(read);
                            }
                        continue;
                    }
                    if ((!indices.Contains(id) && !lengths.Contains(id) && !flow.Assertions.Contains(id)) ||
                        N(reference) is not { kind: NodeKind.Name } name ||
                        !flow.CompletionBindings.Contains(name.symbol)) return false;
                    flow.CompletionProjections.Add(reference);
                }
                return flow.CompletionProjections.All(reference =>
                    ExcludesTrue(reference, N(reference).symbol) || ExcludesCompletionByParameter(reference, seen));
            }

            bool ExcludesTrue(int reference, int symbol)
            {
                for (int child = reference, parent = Parent(child); parent != 0; child = parent, parent = Parent(child))
                {
                    if (incoming[parent] != 1 || N(parent).kind == NodeKind.Function) return false;
                    var branch = N(parent);
                    if (branch.kind == NodeKind.If && TrueComparison(branch.left) is {} test &&
                        N(test.Value) is { kind: NodeKind.Name } name && name.symbol == symbol &&
                        (test.Equal ? branch.third : branch.right) == child) return true;
                }
                return false;
            }

            bool ExcludesCompletionByParameter(int reference, HashSet<int> mixedValues)
            {
                int host = FunctionOwner(reference);
                var local = declarations[N(reference).symbol].Single().Value;
                foreach (var (symbol, present) in ParameterGuards(reference))
                {
                    if (present || !ImmutableParameter(symbol, host)) continue;
                    var proven = new Dictionary<int, bool>();
                    if (TrueRequiresParameter(local.Source.left)) return true;

                    bool TrueRequiresParameter(int expression)
                    {
                        if (proven.TryGetValue(expression, out bool cached)) return cached;
                        proven.Add(expression, false);
                        return proven[expression] = CheckOrigin(expression);
                    }

                    bool CheckOrigin(int expression)
                    {
                        if (!mixedValues.Contains(expression) || incoming[expression] != 1) return false;
                        var value = N(expression);
                        if (flow.CompletionChoices.Contains(expression))
                            return MissingRequiresParameter(value.left);
                        if (value.kind == NodeKind.Name && flow.CompletionBindings.Contains(value.symbol))
                            return TrueRequiresParameter(declarations[value.symbol].Single().Value.Source.left);
                        var callee = ClosedNestedCallee(expression);
                        if (callee.symbol == 0 || !flow.CompletionResults.Contains(callee.symbol)) return false;
                        var exits = requiredReturns[callee.symbol].Where(mixedValues.Contains).ToArray();
                        return exits.Length != 0 && exits.All(TrueRequiresParameter);
                    }

                    bool MissingRequiresParameter(int expression)
                    {
                        var callee = ClosedNestedCallee(expression);
                        if (callee.symbol == 0 || flow.CompletionResults.Contains(callee.symbol) ||
                            !flow.OptionalResults.Contains(callee.symbol) || !AlwaysReturnsOrThrows(callee.left, c)) return false;
                        bool guardedExit = false;
                        foreach (int statement in returns[get_symbol(callee.symbol, c).function])
                        {
                            if (captures.InEarlyDeadBranch(statement, c, incoming)) continue;
                            int value = N(statement).left;
                            if (value == 0 || MlirCapturePlan.PureCallbackUndefined(value, c))
                            {
                                if (!ParameterGuards(statement).Contains((symbol, true))) return false;
                                guardedExit = true;
                            }
                            else if (!requiredReturns[callee.symbol].Contains(value) || flow.NullableValues.Contains(value)) return false;
                        }
                        return guardedExit;
                    }

                    Node ClosedNestedCallee(int call)
                    {
                        if (N(call).kind != NodeKind.Call || incoming[call] != 1 ||
                            !ListCallsById().TryGetValue(call, out var target) ||
                            !flow.LocalCalls.ContainsKey(target.Sites.Function.symbol)) return default;
                        int function = get_symbol(target.Sites.Function.symbol, c).function;
                        return captures.InsideFunctionBody(function, host, incoming, c) &&
                            target.Sites.Calls.All(site => captures.InsideFunctionBody(site, host, incoming, c))
                            ? target.Sites.Function : default;
                    }
                }
                return false;
            }

            bool WithinFunction(int id, int host)
            {
                for (int parent = Parent(id); parent != 0; parent = Parent(parent))
                    if (parent == host) return true;
                return false;
            }

            bool ImmutableParameter(int symbol, int host)
            {
                if (host == 0 || declarations[symbol].Count() != 1) return false;
                var (declaration, parameter) = declarations[symbol].Single();
                if (!parameter.IsParameter || FunctionOwner(declaration) != host ||
                    !captures.ProjectedCallbackArguments.Contains(symbol) &&
                    (parameter.Source.type == 0 || get_type(parameter.Source.type, c).kind != TypeKind.Boolean)) return false;
                argumentUses ??= ids.Where(id => N(id).kind == NodeKind.Arguments).ToArray();
                return names[symbol].All(read => incoming[read] == 1 && ReadOnlyUse(read, c, captures.Parents)) &&
                    !argumentUses.Any(id => WithinFunction(id, host));
            }

            IEnumerable<(int Symbol, bool Present)> ParameterGuards(int reference)
            {
                for (int child = reference, parent = Parent(child); parent != 0; child = parent, parent = Parent(child))
                {
                    if (incoming[parent] != 1 || N(parent).kind == NodeKind.Function) yield break;
                    var branch = N(parent);
                    if (branch.kind != NodeKind.If || incoming[branch.left] != 1 ||
                        child != branch.right && child != branch.third) continue;
                    var condition = N(branch.left);
                    bool negated = condition is { kind: NodeKind.Unary, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                        is_text(get_token(condition.token, c).text, "!", c) && incoming[condition.left] == 1;
                    if (negated) condition = N(condition.left);
                    if (condition is { kind: NodeKind.Name, symbol: not 0 }) yield return (condition.symbol, (child == branch.right) != negated);
                }
            }

            (int Value, bool Equal)? TrueComparison(int id)
            {
                if (id == 0 || incoming[id] != 1 || N(id) is not
                    { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } comparison)
                    return null;
                int op = get_token(comparison.token, c).text;
                bool equal = is_text(op, "===", c);
                if (!equal && !is_text(op, "!==", c)) return null;
                if (incoming[comparison.left] != 1 || incoming[comparison.right] != 1) return null;
                if (TrueLiteral(comparison.right)) return (comparison.left, equal);
                if (TrueLiteral(comparison.left)) return (comparison.right, equal);
                return null;
            }

            bool TrueLiteral(int id) => N(id) is
                { kind: NodeKind.Boolean, left: 0, right: 0, third: 0, fourth: 0, children: 0 } literal &&
                is_text(get_token(literal.token, c).text, "true", c);

            bool Standalone(int expression) => expression != 0 && incoming[expression] == 1 &&
                N(Parent(expression)) is { kind: NodeKind.Expression } statement && statement.left == expression;

            int? LiteralIndex(int id)
            {
                var key = N(id);
                if (key.kind != NodeKind.Number) return null;
                double value = number(get_token(key.token, c).text, c);
                return value >= 0 && value < int.MaxValue && value == Math.Truncate(value) ? (int)value : null;
            }

            long MinimumCount(int before)
            {
                long minimum = map == null ? ItemCount(sourceLiteral.children) : 0;
                foreach (int push in pushes)
                    if (N(N(N(push).left).left).symbol == list && Standalone(push) &&
                        captures.BindingPrecedes(Parent(push), before, incoming, c))
                        minimum += ItemCount(N(push).children);
                return minimum;
            }

            bool BoundedPostIncrement(int assignment)
            {
                int body = Parent(Parent(assignment)), loop = Parent(body);
                if (N(body).kind != NodeKind.Block || incoming[body] != 1 ||
                    N(loop) is not { kind: NodeKind.While, left: not 0 } whileLoop ||
                    whileLoop.right != body || incoming[loop] != 1) return false;
                int block = Parent(loop), key = N(N(assignment).left).right;
                if (N(block).kind != NodeKind.Block || incoming[block] != 1 ||
                    N(key) is not { kind: NodeKind.Update, constant: false, left: not 0, right: 0, third: 0, fourth: 0 } update ||
                    incoming[key] != 1 || incoming[update.left] != 1 || !Op(update, "++") ||
                    N(update.left) is not { kind: NodeKind.Name, symbol: not 0 } counter ||
                    !FindLocal(counter.symbol, mutable: true, out var counterBinding) ||
                    LiteralIndex(counterBinding.Value.Source.left) is not int start ||
                    names[counter.symbol].Any(reference => reference != update.left &&
                        !ReadOnlyUse(reference, c, captures.Parents, stopAtOuterProperty: true))) return false;

                var test = N(whileLoop.left);
                if (test is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0 } ||
                    !Name(test.left, counter.symbol)) return false;
                bool increasing = Op(test, "<");
                if (!increasing && !Op(test, "!=") && !Op(test, "!==")) return false;
                int limit = test.right, offset = 0;
                if (N(limit) is { kind: NodeKind.Binary, left: not 0, right: not 0 } difference && Op(difference, "-"))
                {
                    if (LiteralIndex(difference.right) is not int amount) return false;
                    offset = amount;
                    limit = difference.left;
                }
                if (N(limit) is not { kind: NodeKind.Name, symbol: not 0 } size ||
                    !FindLocal(size.symbol, mutable: false, out var sizeBinding)) return false;
                int length = sizeBinding.Value.Source.left;
                if (!lengths.Contains(length) || N(N(length).left).symbol != list) return false;
                if (increasing) return true;

                // Both bindings are initialized in the block containing the
                // while. A fresh length cannot be paired with an old counter.
                int sizeStatement = InBlock(sizeBinding.Key);
                if (sizeStatement == 0 || InBlock(counterBinding.Key) == 0) return false;
                long minimum = MinimumCount(length);
                var excluded = new HashSet<int>();
                for (int id = sizeStatement; id != loop && id != 0; id = N(id).next)
                {
                    if (N(id) is not { kind: NodeKind.If, left: not 0 } guard ||
                        !AlwaysReturnsOrThrows(guard.right, c)) continue;
                    var condition = N(guard.left);
                    if (condition.kind == NodeKind.Unary && Op(condition, "!") && Name(condition.left, size.symbol))
                        excluded.Add(0);
                    else if (condition.kind == NodeKind.Binary && (Op(condition, "==") || Op(condition, "===")))
                    {
                        if (Name(condition.left, size.symbol) && LiteralIndex(condition.right) is int value)
                            excluded.Add(value);
                        if (Name(condition.right, size.symbol) && LiteralIndex(condition.left) is int reverse)
                            excluded.Add(reverse);
                    }
                }
                while (minimum < int.MaxValue && excluded.Contains((int)minimum)) minimum++;
                return minimum >= (long)start + offset;

                bool FindLocal(int symbol, bool mutable, out KeyValuePair<int, MlirLexicalBinding> entry)
                {
                    entry = default;
                    if (declarations[symbol].Count() != 1 || captures.Captured.Contains(symbol)) return false;
                    entry = declarations[symbol].Single();
                    return entry.Value is { IsVar: false, IsParameter: false, Source.kind: NodeKind.Variable,
                        Source.left: not 0, Source.right: 0, Source.third: 0, Source.fourth: 0 } &&
                        entry.Value.Source.constant != mutable &&
                        captures.BindingPrecedes(entry.Key, loop, incoming, c);
                }

                int InBlock(int id)
                {
                    int parent = Parent(id);
                    if (parent == block) return id;
                    return Parent(parent) == block && MlirCapturePlan.IsDeclaratorGroup(parent, incoming, c) ? parent : 0;
                }

                bool Name(int id, int symbol) => N(id) is { kind: NodeKind.Name } value && value.symbol == symbol;
                bool Op(Node node, string op) => is_text(get_token(node.token, c).text, op, c);
            }

            int ItemCount(int first)
            {
                int count = 0;
                for (int item = first; item != 0; item = N(item).next) count++;
                return count;
            }
        }
    }

    internal static RecordSort PlanRecordSort(Node call, Compiler c, MlirCapturePlan captures, int[] incoming)
    {
        Node N(int id) => get_node(id, c);
        if (call is not { kind: NodeKind.Call, children: not 0, right: 0, third: 0, fourth: 0 } ||
            incoming[call.children] != 1 ||
            N(call.children) is not { kind: NodeKind.FunctionValue, left: not 0, next: 0, constant: false } value ||
            !is_text(get_token(value.token, c).text, "arrow function", c) ||
            N(value.left) is not { kind: NodeKind.Function, children: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                internal_continuation: false } comparator || get_type(comparator.type, c).kind != TypeKind.Number)
            return null;
        var first = N(comparator.children);
        if (first.next == 0 || !OrdinaryForwardingParameter(first) || first.constant ||
            N(first.next) is not { next: 0, constant: false } second || !OrdinaryForwardingParameter(second) ||
            captures.Captured.Contains(first.symbol) || captures.Captured.Contains(second.symbol)) return null;

        var reads = new List<int>();
        var locals = new Dictionary<int, int>();
        int capture = 0;
        if (!AlwaysReturnsOrThrows(comparator.left, c) || !CheckBody(comparator.left, 64)) return null;
        return new RecordSort(comparator, reads.ToArray(), capture);

        bool CheckBody(int id, int depth)
        {
            if (depth == 0 || incoming[id] != 1) return false;
            var node = N(id);
            if (node.kind == NodeKind.Block)
            {
                for (int child = node.children; child != 0; child = N(child).next)
                    if (!CheckBody(child, depth - 1)) return false;
                return true;
            }
            if (node is { kind: NodeKind.Return, left: not 0 })
                return CheckExpression(node.left);
            if (node is { kind: NodeKind.If, left: not 0, right: not 0, fourth: 0, children: 0 })
                return CheckExpression(node.left, condition: true) && CheckBody(node.right, depth - 1) &&
                    (node.third == 0 || CheckBody(node.third, depth - 1));
            return node is { kind: NodeKind.Variable, constant: true, symbol: not 0, type: not 0,
                    left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                get_type(node.type, c).kind == TypeKind.Number && !captures.Captured.Contains(node.symbol) &&
                CheckExpression(node.left) && locals.TryAdd(node.symbol, id);
        }

        bool CheckExpression(int expression, bool condition = false)
        {
            var pending = new Stack<(int Id, bool Condition)>();
            pending.Push((expression, condition));
            while (pending.TryPop(out var current))
            {
                int id = current.Id;
                if (incoming[id] != 1) return false;
                var node = N(id);
                if (current.Condition)
                {
                    if (node.kind == NodeKind.Boolean) continue;
                    if (node is not { kind: NodeKind.Binary, left: not 0, right: not 0,
                        third: 0, fourth: 0, children: 0 }) return false;
                    int test = get_token(node.token, c).text;
                    if (!is_text(test, "===", c) && !is_text(test, "!==", c) &&
                        !is_text(test, "<", c) && !is_text(test, "<=", c) &&
                        !is_text(test, ">", c) && !is_text(test, ">=", c)) return false;
                    pending.Push((node.left, false));
                    pending.Push((node.right, false));
                    continue;
                }
                if (node.kind == NodeKind.Number) continue;
                if (node.kind == NodeKind.Name && locals.TryGetValue(node.symbol, out int declaration) &&
                    captures.BindingPrecedes(declaration, id, incoming, c)) continue;
                if (node is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    N(node.left) is { kind: NodeKind.Name } receiver &&
                    (receiver.symbol == first.symbol || receiver.symbol == second.symbol))
                {
                    reads.Add(id);
                    continue;
                }
                if (node is { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    N(node.left) is { kind: NodeKind.Name, symbol: not 0 } array &&
                    captures.Captured.Contains(array.symbol) && (capture == 0 || capture == array.symbol))
                {
                    capture = array.symbol;
                    pending.Push((node.right, false));
                    continue;
                }
                if (node is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 })
                {
                    pending.Push((node.left, true));
                    pending.Push((node.right, false));
                    pending.Push((node.third, false));
                    continue;
                }
                int token = get_token(node.token, c).text;
                if (node.kind == NodeKind.Unary && (is_text(token, "+", c) || is_text(token, "-", c)))
                {
                    pending.Push((node.left, false));
                    continue;
                }
                if (node.kind != NodeKind.Binary ||
                    !(is_text(token, "-", c) || is_text(token, "+", c) || is_text(token, "*", c) ||
                      is_text(token, "/", c) || is_text(token, "%", c) || is_text(token, "||", c))) return false;
                pending.Push((node.left, false));
                pending.Push((node.right, false));
            }
            return true;
        }
    }

    static int FixedRecordCount(RecordList list) => list is
        { Module: true, DeferredItems.Count: 0, Pushes.Count: 0, Copies.Count: 0, Sorts.Count: 0, Replacements.Count: 0,
          Flow: null or { Bindings.Count: 0, HasFieldDestinations: false }, CopyMaps: null or { Count: 0 }, Predicates: null or { Count: 0 },
          Iterations: null or { Count: 0 }, ReverseReceivers: null or { Count: 0 }, Pops: null or { Count: 0 },
          AtReads: null or { Count: 0 } }
        ? list.Records.Count : 0;

    static bool HasBoundedFixedRecordIndex(RecordList list, Node read, Compiler c)
    {
        int count = FixedRecordCount(list);
        if (count == 0 || get_node(read.left, c) is not { kind: NodeKind.Name } array ||
            array.symbol != list.Symbol) return false;
        return RecordIndexInBounds(get_node(read.right, c), count, c);
    }

    internal static bool RecordIndexInBounds(Node key, int count, Compiler c)
    {
        bool SmallInteger(Node node)
        {
            if (node.kind != NodeKind.Number) return false;
            double value = number(get_token(node.token, c).text, c);
            return value >= 0 && value < count && value == Math.Truncate(value);
        }

        // A nonnegative Int32 mask bounds the result independently of the other operand.
        return SmallInteger(key) || key.kind == NodeKind.Binary && is_text(get_token(key.token, c).text, "&", c) &&
            (SmallInteger(get_node(key.left, c)) || SmallInteger(get_node(key.right, c)));
    }

    void PublishRecordListOwner(int symbol, RecordListOwner holder, Dictionary<int, Field[]> layouts)
    {
        var fields = holder.Fields.Select(field => layouts.TryGetValue(field.Initializer, out var layout)
            ? field with { RowLayout = layout } : field).ToArray();
        RecordLiterals.Add(holder.Literal, fields);
        LocalInstances.Add(symbol, fields);
        var byName = fields.ToDictionary(field => field.Name);
        foreach (var (read, name) in holder.Reads) Reads.Add(read, byName[name]);
        if (holder.Result is {} result) PublishNestedRowReturn(result, fields);
    }

    void SelectRecordList(RecordList list, Field[] layout, MlirCapturePlan captures, Compiler c)
    {
        if (list.Rows is {} rows)
        {
            if (list.Owner == null) NestedRowBindings.Add(list.Symbol, layout);
            NestedRowLiterals.Add(list.Literal, layout);
            foreach (int read in rows.Reads) NestedRowReads.Add(read, layout);
            foreach (var (call, map) in rows.Maps) PublishRecordMap(call, map, layout);
        }
        else if (list.Normalization.Assignment != 0)
            SingletonListWrites.Add(list.Normalization.Assignment);
        else if (list.WeakMap)
            captures.PublishWeakMapList(list.Symbol, layout);
        else if (list.Owner == null && list.Symbol != 0)
        {
            if (!Lists.TryAdd(list.Symbol, layout) && !SameFieldLayout(Lists[list.Symbol], layout))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A list variable has incompatible row layouts.");
            if (list.ScheduledCapture)
                PendingScheduledRecordLists.Add(list.Symbol);
            else if (!list.Module && captures.Captured.Contains(list.Symbol))
                captures.LocalRecordCaptures.Add(list.Symbol);
        }
        RecordListCopies.UnionWith(list.Copies);
        if (list.CopyMaps != null)
            foreach (var (call, map) in list.CopyMaps)
            {
                if (layout.Any(field => field.Optional || field.OwnKeyFlag != 0))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. Mapping records requires a complete input layout.");
                PublishRecordMap(call, map, layout);
            }
        if (list.Flow is {} flow)
        {
            if (flow.HasDefault) DefaultRecordParameters.Add(list.Symbol);
            DefaultRecordParameters.UnionWith(flow.ForwardedDefaultParameters);
            foreach (int literal in flow.SuppliedLiterals) ListLiterals.TryAdd(literal, layout);
            RecordAssertions.UnionWith(flow.Assertions);
            UninitializedRecordLists.UnionWith(flow.Uninitialized);
            foreach (int function in flow.Results)
                if (!ListResults.TryAdd(function, layout) && !SameFieldLayout(ListResults[function], layout))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A list-returning function has incompatible row layouts.");
            OptionalRecordListResults.UnionWith(flow.OptionalResults);
            UndefinedRecordListReturns.UnionWith(flow.UndefinedReturns);
            NullableRecordListValues.UnionWith(flow.NullableValues);
            MissingScheduledListArguments.UnionWith(flow.MissingScheduledArguments.Keys);
            PresentRecordListChoices.UnionWith(flow.PresentChoices.Except(flow.CompletionChoices));
            CompletionListChoices.UnionWith(flow.CompletionChoices);
            CompletionListResults.UnionWith(flow.CompletionResults);
            CompletionListBindings.UnionWith(flow.CompletionBindings);
            CompletionListProjections.UnionWith(flow.CompletionProjections);
            foreach (var (comparison, test) in flow.TrueComparisons) ListTrueComparisons.TryAdd(comparison, test);
            ListReferenceComparisons.UnionWith(flow.ReferenceComparisons);
            foreach (var sites in flow.LocalCalls.Values) captures.RequireLocalRecordCalls(sites);
            foreach (var (symbol, moduleAlias) in flow.Bindings)
            {
                var bindingLayout = list.MapOutputBindings?.GetValueOrDefault(symbol) ?? layout;
                if (!Lists.TryAdd(symbol, bindingLayout) && !SameFieldLayout(Lists[symbol], bindingLayout))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A list variable has incompatible row layouts.");
                if (flow.ScheduledParameters.Contains(symbol)) PendingScheduledRecordLists.Add(symbol);
                if (moduleAlias)
                {
                    ModuleLists.Add(symbol);
                    captures.Captured.Remove(symbol);
                }
            }
        }
        if (list.Module && !list.WeakMap)
        {
            ModuleLists.Add(list.Symbol);
            captures.Captured.Remove(list.Symbol);
            int count = FixedRecordCount(list);
            if (count != 0) FixedRecordArrays.Add(list.Literal, count);
        }
        if (list.Rows == null && list.Literal != 0)
        {
            if (list.Map == null)
            {
                if (!ListLiterals.TryAdd(list.Literal, layout) && !SameFieldLayout(ListLiterals[list.Literal], layout))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A shared record list was inferred with incompatible fields.");
            }
            else PublishRecordMap(list.Literal, list.Map, layout);
        }
        if (list.Sparse)
        {
            SparseRecordLists.Add(list.Symbol);
            SparseRecordLiterals.Add(list.Literal);
        }
        ListLengths.UnionWith(list.Lengths);
        ListPushes.UnionWith(list.Pushes);
        if (list.Iterations != null) RecordListIterations.UnionWith(list.Iterations);
        if (list.ReverseReceivers != null) RecordListReverseReceivers.UnionWith(list.ReverseReceivers);
        if (list.Pops != null) RecordListPops.UnionWith(list.Pops);
        if (list.AtReads != null)
            foreach (int call in list.AtReads)
            {
                RecordListAtReads.Add(call, layout);
                NullableListReads.Add(call);
                RecordSavedRowOrigin(call);
            }
        foreach (int id in list.Indices)
        {
            var read = get_node(id, c);
            int symbol = read.left != 0 && get_node(read.left, c) is { kind: NodeKind.Name } receiver
                ? receiver.symbol : 0;
            var readLayout = symbol != 0 ? list.MapOutputBindings?.GetValueOrDefault(symbol) ?? layout : layout;
            ListReads.Add(id, readLayout);
            RecordSavedRowOrigin(id);
        }
        foreach (var (id, index) in list.Replacements) RecordListWrites.Add(id, index);
        NullableListReads.UnionWith(list.Indices);
        foreach (var (call, sort) in list.Sorts)
        {
            var first = get_node(sort.Comparator.children, c);
            var second = get_node(first.next, c);
            LocalInstances.Add(first.symbol, layout);
            LocalInstances.Add(second.symbol, layout);
            foreach (int read in sort.Reads)
                Reads.Add(read, layout.First(field => field.Name == get_node(read, c).name));
            RecordSortComparators.Add(call, sort.Comparator);
            captures.TypedCallbackTargets.Add(sort.Comparator.symbol);
        }

        void RecordSavedRowOrigin(int read)
        {
            if (ClassListRowStores.TryGetValue(read, out int expected) && expected == list.Literal)
                provedClassListRowStores.Add(read);
        }
    }
}
