using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string RegExpStorage = "!tsnet.regexp";
    internal const string RegExpArrayStorage = "!tsnet.regexp_array";
    internal const string RegExpMatchStorage = "!tsnet.regexp_match";
    internal const string StringOrRegExpStorage = "!tsnet.string_or_regexp";
    internal enum RegExpMember { Source, LastIndex }
    internal enum RegExpMatchMember { Capture, OptionalCapture, Index, Length, Input }
    sealed record RegExpFieldPath(int Name, RegExpFieldPath Next);
    sealed record MatchLocalAssignments(HashSet<int> Writes, HashSet<int> Reads);
    internal readonly HashSet<int> RegExpBindings = [];
    internal readonly HashSet<int> RegExpArrayLiterals = [];
    internal readonly HashSet<int> MissingRegExpValues = [];
    internal readonly Dictionary<int, int> RegExpUndefinedComparisons = [];
    internal readonly HashSet<int> RegExpReturns = [];
    internal readonly HashSet<int> StringOrRegExpParameters = [];
    internal readonly Dictionary<int, bool> StringOrRegExpReads = [];
    internal readonly HashSet<int> RegExpConstructions = [];
    internal readonly HashSet<int> WholeMatchSplitSeparators = [];
    internal readonly Dictionary<int, RegExpMember> RegExpReads = [];
    internal readonly HashSet<int> RegExpWrites = [];
    internal readonly HashSet<int> RegExpTests = [];
    internal readonly HashSet<int> RegExpTruthMatches = [];
    internal readonly HashSet<int> RegExpExecs = [];
    internal readonly Dictionary<int, (MlirPlainClasses.RecordVariantRead Plan, bool Exec)> VariantRegExpCalls = [];
    internal readonly Dictionary<int, (MlirPlainClasses.RecordVariantRead Plan, int[] Slots)> GuardedRegExpReads = [];
    internal readonly HashSet<int> StringRegExpMatches = [];
    internal readonly HashSet<int> StringRegExpSearches = [];
    internal readonly Dictionary<int, int> RegExpReplacementsNeedingStringFields = [];
    internal readonly HashSet<int> RegExpMatchBindings = [];
    internal readonly HashSet<int> NullableRegExpMatchChoices = [];
    internal readonly Dictionary<int, uint[]> MutableRegExpCaptures = [];
    internal readonly Dictionary<int, uint[]> ForwardedRegExpCaptures = [];
    internal readonly Dictionary<int, uint> RegExpCaptureWrites = [];
    internal readonly HashSet<int> RegExpMatchAssertions = [];
    internal readonly HashSet<int> RegExpMatchPatterns = [];
    internal readonly Dictionary<int, int> RegExpNullComparisons = [];
    internal readonly Dictionary<int, int> RegExpMissingCaptures = [];
    internal readonly Dictionary<int, RegExpMatchMember> RegExpMatchReads = [];

    internal bool IsRegExpStringRead(int id) => RegExpMatchReads.TryGetValue(id, out var member) &&
        member is RegExpMatchMember.Capture or RegExpMatchMember.OptionalCapture or RegExpMatchMember.Input;

    void ValidateRegExpReplacementFields(Compiler c)
    {
        foreach (var (call, read) in RegExpReplacementsNeedingStringFields)
        {
            if (PlainClasses.Reads.GetValueOrDefault(read) is not
                { Storage: "!tsnet.string" or "!tsnet.optional_string", MethodSymbol: 0, StoredClosure: 0, Alternative: null } ||
                PlainClasses.RecordFieldSelections.ContainsKey(read) || PlainClasses.RecordChoiceReads.ContainsKey(read) ||
                PlainClasses.RecordVariantReads.ContainsKey(read) || PlainClasses.InstanceGetterReads.ContainsKey(read) ||
                PlainClasses.StaticGetterReads.ContainsKey(read) || PlainClasses.Calls.ContainsKey(call) ||
                PlainClasses.StaticMethodCalls.ContainsKey(call) || RecordClosureCalls.ContainsKey(call))
            {
                var token = get_token(get_node(call, c).token, c);
                throw new MlirTypedRejectionException(
                    $"Dynamic code is disabled. A regex replacement needs a proven string field at {token.line}:{token.column}.");
            }
        }
    }

    internal static uint? RegExpCaptureIndex(int id, Compiler c)
    {
        if (id == 0 || get_node(id, c) is not { kind: NodeKind.Number } index) return null;
        double key = number(get_token(index.token, c).text, c);
        return key >= 0 && key < uint.MaxValue && key == Math.Truncate(key) ? (uint)key : null;
    }

    internal bool IsCaptureFreeRegExp(int id, Compiler c,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations) =>
        KnownRegExpCaptures(id, c, declarations) == PatternCaptures.None;

    internal bool HasOnlyParticipatingSplitCaptures(int id, Compiler c,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations) =>
        KnownRegExpCaptures(id, c, declarations) != PatternCaptures.Unknown;

    enum PatternCaptures { Unknown, None, WholeMatch }

    PatternCaptures KnownRegExpCaptures(int id, Compiler c,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations)
    {
        id = RegExpConstructionOrigin(id, c, declarations, PlainClasses.Reads,
            PlainClasses.RecordLiterals, PlainClasses.RecordInitializers, staticReads: StaticRecordReads,
            staticWrites: StaticRecordWrites);
        if (!RegExpConstructions.Contains(id)) return PatternCaptures.Unknown;
        var pattern = get_node(get_node(id, c).children, c);
        if (pattern.kind != NodeKind.String) return PatternCaptures.Unknown;
        int text = get_token(pattern.token, c).text;
        int end = text_size(text, c);
        bool wrapsMatch = end >= 2 && text_byte(text, 0, c) == '(' &&
            text_byte(text, 1, c) != '?' && text_byte(text, end - 1, c) == ')';
        if (wrapsMatch)
        {
            int suffix = end - 2;
            while (suffix >= 0 && text_byte(text, suffix, c) == '\\') suffix--;
            if ((end - 2 - suffix) % 2 != 0) return PatternCaptures.Unknown;
            end--;
        }
        for (int i = wrapsMatch ? 1 : 0; i < end; i++)
            if (text_byte(text, i, c) == '(' || wrapsMatch && text_byte(text, i, c) == ')')
                return PatternCaptures.Unknown;
        return wrapsMatch ? PatternCaptures.WholeMatch : PatternCaptures.None;
    }

    static int RegExpConstructionOrigin(int id, Compiler c,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        Dictionary<int, MlirPlainClasses.Field> reads, Dictionary<int, MlirPlainClasses.Field[]> literals,
        Dictionary<int, MlirPlainClasses.LiteralInitializer[]> initializers,
        Func<MlirPlainClasses.Field, bool> acceptField = null,
        Dictionary<int, MlirPlainClasses.Field> staticReads = null,
        Dictionary<int, MlirPlainClasses.Field> staticWrites = null)
    {
        // A shared layout does not prove that two regex values have the same flags.
        var visited = new HashSet<int>();
        while (id != 0 && visited.Add(id))
        {
            var node = get_node(id, c);
            if (node.kind == NodeKind.Construct)
                return get_node(node.left, c) is { kind: NodeKind.BuiltinNamespace } target &&
                    is_text(get_token(target.token, c).text, "RegExp", c) ? id : 0;
            if (reads.TryGetValue(id, out var field) && field.Storage == RegExpStorage)
            {
                if (acceptField != null && !acceptField(field)) return 0;
                int literal = ConstInitializer(get_node(node.left, c));
                if (!literals.TryGetValue(literal, out var fields) ||
                    initializers.TryGetValue(literal, out var steps) &&
                        steps.Any(step => step.SpreadSource != 0)) return 0;
                var matching = fields.Where(candidate => candidate.Name == field.Name).ToArray();
                if (matching.Length != 1) return 0;
                id = matching[0].Initializer;
            }
            else if (staticReads != null && staticReads.TryGetValue(id, out field) &&
                field.Storage == RegExpStorage &&
                !(staticWrites?.Values.Any(write => ReferenceEquals(write, field)) ?? false))
                id = field.Initializer;
            else id = ConstInitializer(node);
        }
        return 0;

        int ConstInitializer(Node reference)
        {
            if (reference.kind != NodeKind.Name || declarations[reference.symbol].Count() != 1) return 0;
            var binding = declarations[reference.symbol].Single().Value;
            return !binding.IsVar && !binding.IsParameter && binding.Source is
                { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } ? binding.Source.left : 0;
        }
    }

    bool PlanTypedRegExp(Compiler c, HashSet<int> provisionalUnusedGetters = null)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => id == 0 ? 0 : Parents.at(id);
        bool Op(Node node, string name) => is_text(get_token(node.token, c).text, name, c);
        bool Scalar(int id, TypeKind kind)
        {
            var node = N(id);
            return node.kind == NodeKind.Undefined ||
                kind == TypeKind.String && PrimitiveReads.TryGetValue(id, out var read) && read.Type == TypeKind.String ||
                kind == TypeKind.String && node.kind == NodeKind.Name &&
                    (StringDefaultParameters.Contains(node.symbol) || ClosedScalarLocals.GetValueOrDefault(node.symbol) == "!tsnet.string") ||
                node.type != 0 && get_type(node.type, c).kind == kind;
        }
        IEnumerable<int> List(int id)
        {
            for (; id != 0; id = N(id).next) yield return id;
        }
        bool ConstructorString(int id)
        {
            if (Scalar(id, TypeKind.String)) return true;
            var node = N(id);
            // A literal makes the addition a string even if the other
            // operand is a defaulted parameter with an erased source type.
            return node is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                Op(node, "+") && (N(node.left).kind == NodeKind.String && TypedString(node.right) ||
                    N(node.right).kind == NodeKind.String && TypedString(node.left));
        }
        bool TypedString(int id) => N(id).kind != NodeKind.Undefined && Scalar(id, TypeKind.String);
        bool Constructor(int id)
        {
            var node = N(id);
            if (node is not { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0 } ||
                N(node.left) is not { kind: NodeKind.BuiltinNamespace } target || !Op(target, "RegExp")) return false;
            return List(node.children).Take(3).Count() <= 2 && List(node.children).All(ConstructorString);
        }

        var provisionalEdges = provisionalUnusedGetters is { Count: > 0 }
            ? MlirPlainClasses.RecordIncomingEdges(c) : null;
        var ids = Enumerable.Range(1, c.node_store.count());
        if (PlainClasses.UnusedStaticMembers.Count != 0 || replayUnusedFunctionBodies is { Count: > 0 } ||
            provisionalUnusedGetters is { Count: > 0 })
            ids = ids.Where(LiveSyntax).ToArray();
        var origins = ids.Where(Constructor).ToArray();
        if (origins.Length == 0) return false;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return false;
        Dictionary<int, MatchLocalAssignments> guardedMatchAssignments = null;
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var incoming = provisionalEdges ?? MlirPlainClasses.RecordIncomingEdges(c);

        var values = new HashSet<int>();
        var bindings = new HashSet<int>();
        var requiredValues = new HashSet<int>();
        var functionResults = new HashSet<int>();
        var unionParameters = new HashSet<int>();
        var unionReads = new Dictionary<int, bool>();
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(EnclosingFunction);
        var closureCalls = PlainClasses.Calls.Where(call => LiveSyntax(call.Key))
            .ToLookup(call => call.Value, call => call.Key);
        var rootCalls = MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming).ToArray();
        var rootCallSymbols = rootCalls.Select(group => group.Function.symbol).ToHashSet();
        rootCalls = rootCalls.Concat(ClosedModuleFunctionCallSites()
            .Where(group => !rootCallSymbols.Contains(group.Function.symbol))).ToArray();
        var directCallsByFunction = rootCalls.ToDictionary(group => group.Function.symbol, group => group.Calls);
        var staticGetterSites = PlainClasses.StaticGetterReads.Where(site => LiveSyntax(site.Key))
            .ToLookup(site => site.Value.GetterSymbol, site => site.Key);
        var returnedClosures = FindRecordClosures(c, rootCalls, names, functionValues, declarations, module, incoming);
        var storedClosures = returnedClosures.Values.SelectMany(closure =>
            closure.StoredValues.Select(id => (Id: id, Method: closure.Function.symbol)))
            .ToDictionary(value => value.Id, value => value.Method);
        var captureCandidates = returnedClosures.Values.SelectMany(closure => closure.State).Select(id => N(id).symbol).ToHashSet();
        var callbackTargets = MlirPlainClasses.FindCallbacks(c, this, names, functionValues, incoming, module,
                rootCalls, regexResults: true, closureCaptures: captureCandidates)
            .SelectMany(group => group.Targets.Select(target => (target.symbol, group)))
            .ToLookup(entry => entry.symbol, entry => entry.group);
        var recordCallbackCalls = new Dictionary<int, HashSet<int>>();
        var recordCallbacks = PlainClasses.RecordLiterals.Values.SelectMany(fields => fields)
            .Where(field => field.CallbackSignatureType != 0 && field.CallbackSignature.symbol != 0)
            .GroupBy(field => field.CallbackSignatureType)
            .ToDictionary(group => group.Key, group => group.Select(field => field.CallbackSignature.symbol).ToHashSet());
        // A structurally typed callback slot can hold different implementations
        // at different call sites. The selected field read supplies the exact
        // signature, while each literal field proves one compatible target.
        foreach (int call in TypedCallbackCalls.Keys.Where(LiveSyntax))
        {
            var invocation = N(call);
            if (invocation is not { kind: NodeKind.Call, left: not 0 }) continue;
            int signatureType = PlainClasses.Reads.GetValueOrDefault(invocation.left)?.CallbackSignatureType ?? 0;
            if (signatureType == 0 ||
                get_type(signatureType, c) is not { kind: TypeKind.CallbackSignature, flags: 0 } signature ||
                get_type(signature.element, c).kind != TypeKind.RegExp ||
                !recordCallbacks.TryGetValue(signatureType, out var targets)) continue;
            foreach (int target in targets)
            {
                if (!recordCallbackCalls.TryGetValue(target, out var calls))
                    recordCallbackCalls.Add(target, calls = []);
                calls.Add(call);
            }
        }
        var selectedCallbacks = new HashSet<MlirPlainClasses.CallbackGroup>();
        var reads = new Dictionary<int, RegExpMember>();
        var tests = new HashSet<int>();
        var truthMatches = new HashSet<int>();
        var execs = new HashSet<int>();
        var stringMatches = new HashSet<int>();
        var globalMatches = new HashSet<int>();
        var stringSearches = new HashSet<int>();
        var writes = new HashSet<int>();
        var pending = new Queue<int>(origins);
        foreach (var (read, field) in PlainClasses.Reads)
            if (field.Storage == RegExpStorage && LiveSyntax(read)) pending.Enqueue(read);
        foreach (var (read, field) in StaticRecordReads)
            if (field.Storage == RegExpStorage && LiveSyntax(read)) pending.Enqueue(read);
        var recordWork = new Queue<int>();
        var recordValues = new Dictionary<int, MlirPlainClasses.Field[]>();
        var recordBindings = new Dictionary<int, MlirPlainClasses.Field[]>();
        var recordResults = new Dictionary<int, MlirPlainClasses.Field[]>();
        var recordLiterals = new Dictionary<int, MlirPlainClasses.Field[]>();
        var recordAssertions = new HashSet<int>();
        var recordInitializers = new Dictionary<int, MlirPlainClasses.LiteralInitializer[]>();
        var recordReads = new Dictionary<int, MlirPlainClasses.Field>();
        var recordWrites = new Dictionary<int, MlirPlainClasses.Field>();
        var recordAssignments = new HashSet<int>();
        var pendingRecordChoices = new HashSet<int>();
        var localRecordChoices = new Dictionary<int, MlirPlainClasses.RecordChoice>();
        var recordChoiceReads = new Dictionary<int, MlirPlainClasses.RecordChoiceRead>();
        var variantReads = new Dictionary<int, MlirPlainClasses.RecordVariantRead>();
        var variantCalls = new Dictionary<int, (MlirPlainClasses.RecordVariantRead Plan, bool Exec)>();
        var guardedReads = new Dictionary<int, MlirPlainClasses.RecordVariantRead>();
        var guardedSlots = new Dictionary<int, int[]>();
        var variantInputLayouts = new Dictionary<int, MlirPlainClasses.Field[]>();
        var variantInputs = new Dictionary<int, int>();
        var variantConditionalStores = new HashSet<int>();
        var variantNames = new Dictionary<string, int>();
        var regexRecordStores = new Dictionary<int, MlirPlainClasses.Field[]>();
        var regexRecordRootStores = new Dictionary<int, int>();
        var recordFlow = new List<(int From, int To)>();
        var nullableRecordUses = new HashSet<int>();
        var requiredRecords = new List<(int Id, MlirPlainClasses.Field[] Layout)>();
        var recordMethods = new HashSet<int>();
        var recordMethodCalls = new Dictionary<int, int>();
        var surplusRecordCalls = new HashSet<int>();
        var recordMethodSites = new Dictionary<int, List<int>>();
        var storedClosureSites = new Dictionary<int, List<int>>();
        var waitingArguments = new Queue<(int Call, int Value, MlirPlainClasses.Field[] Layout)>();
        var methodArguments = new List<(int Call, int Value, MlirPlainClasses.Field[] Layout)>();
        var replacementsNeedingStringFields = new Dictionary<int, int>();
        var arrayWork = new Queue<int>();
        var arrayValues = new HashSet<int>();
        var arrayBindings = new HashSet<int>();
        var arrayLiterals = new HashSet<int>();
        var arrayFlow = new List<(int From, int To)>();
        var arrayReads = new HashSet<int>();
        var mutableBindings = new HashSet<int>();
        // Declaration and function nodes join values flowing through bindings and returns.
        // Array reads are the only sources of a missing reference in this representation.
        var regexFlow = new List<(int From, int To)>();
        var needsPresent = new HashSet<int>();

        IEnumerable<MlirPlainClasses.RootCallSites> ClosedModuleFunctionCallSites()
        {
            foreach (var values in functionValues)
            {
                int functionSymbol = values.Key;
                if (values.Count() != 1 || RootFunctions.ContainsKey(functionSymbol) ||
                    Captured.Contains(functionSymbol) || WrittenFunctions.Contains(functionSymbol)) continue;
                int valueId = values.Single();
                var value = N(valueId);
                if (value is not { kind: NodeKind.FunctionValue, left: not 0, right: 0, third: 0, fourth: 0 } ||
                    N(value.left) is not { kind: NodeKind.Function, right: 0, fourth: 0,
                        internal_continuation: false } function || function.symbol != functionSymbol ||
                    incoming[valueId] != 1) continue;
                int[] declarationSites = Declarations.Where(entry => entry.Value.Scope == 0 &&
                    !entry.Value.IsVar && !entry.Value.IsParameter &&
                    entry.Value.Source is { kind: NodeKind.Variable, left: not 0,
                        right: 0, third: 0, fourth: 0 } declaration && declaration.left == valueId)
                    .Select(entry => entry.Key).ToArray();
                if (declarationSites.Length != 1) continue;
                var binding = N(declarationSites[0]);
                if (Declarations.GetValueOrDefault(declarationSites[0]) is not { Scope: 0, IsVar: false, IsParameter: false } ||
                    declarations[binding.symbol].Count() != 1) continue;
                var parameters = MlirPlainClasses.CallbackNodes(c, function.children).ToArray();
                var calls = new List<int>();
                var arguments = new List<int[]>();
                bool closed = true;
                foreach (int reference in names[binding.symbol])
                {
                    int callId = Parents.at(reference);
                    if (incoming[reference] != 1 || callId == 0 || incoming[callId] > 1 ||
                        N(callId) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call ||
                        call.left != reference) { closed = false; break; }
                    var actuals = MlirPlainClasses.CallbackNodes(c, call.children).ToArray();
                    if (actuals.Length != parameters.Length || actuals.Any(argument => N(argument).kind == NodeKind.Spread))
                    { closed = false; break; }
                    calls.Add(callId);
                    arguments.Add(actuals);
                }
                if (closed && calls.Count != 0)
                    yield return new(function, calls.ToArray(), arguments.ToArray());
            }
        }

        requiredValues.UnionWith(PlainClasses.PayloadRegExpInputs.Where(LiveSyntax));
        needsPresent.UnionWith(requiredValues);
        var requiredMatchCaptures = new HashSet<int>();
        var undefinedComparisons = new Dictionary<int, int>();
        foreach (int initializer in storedClosures.Keys)
            if (!AddRecordLiteral(Parent(Parent(initializer)))) return false;
        while (pending.Count != 0 || recordWork.Count != 0 || arrayWork.Count != 0 || waitingArguments.Count != 0)
        {
            if (arrayWork.TryDequeue(out int array))
            {
                if (!PlanArrayValue(array)) return false;
                continue;
            }
            if (recordWork.TryDequeue(out int record))
            {
                if (!UseRecord(record, recordValues[record])) return false;
                continue;
            }
            if (!pending.TryDequeue(out int id))
            {
                bool bound = false;
                for (int remaining = waitingArguments.Count; remaining > 0; remaining--)
                {
                    var argument = waitingArguments.Dequeue();
                    if (!recordMethodCalls.ContainsKey(argument.Call))
                    {
                        waitingArguments.Enqueue(argument);
                        continue;
                    }
                    if (!BindKnownArgument(argument.Call, argument.Value, argument.Layout)) return false;
                    bound = true;
                }
                // Resolve record methods first. A remaining replacement can use a field
                // whose string layout will be proved by record selection.
                if (!bound)
                    while (waitingArguments.TryDequeue(out var argument))
                        if (argument.Layout != null || !DeferStringReplacement(argument.Call, argument.Value)) return false;
                continue;
            }
            if (!values.Add(id)) continue;
            if (incoming[id] != 1) return false;
            int parent = Parent(id);
            var use = N(parent);
            if (use.kind == NodeKind.Property && use.left == id && N(Parent(parent)).kind == NodeKind.Object)
            {
                if (PlainClasses.PayloadRegExpInputs.Contains(id) &&
                    PlainClasses.RecordLiterals.ContainsKey(Parent(parent))) continue;
                if (!AddRecordLiteral(Parent(parent))) return false;
                continue;
            }
            if (use.kind == NodeKind.Array)
            {
                arrayWork.Enqueue(parent);
                continue;
            }
            if (use is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 } &&
                incoming[parent] == 1 && (use.right == id || use.third == id))
            {
                requiredValues.Add(use.right);
                requiredValues.Add(use.third);
                regexFlow.Add((id, parent));
                pending.Enqueue(parent);
                continue;
            }
            if (use is { kind: NodeKind.Variable, right: 0, third: 0, fourth: 0 } && use.left == id)
            {
                if (!Declarations.TryGetValue(parent, out var binding) || binding.IsVar || binding.IsParameter ||
                    binding.Scope == 0 && !module.Contains(parent) ||
                    !(use.constant ? Bind(use.symbol, module.Contains(parent)) : BindMutable(use.symbol))) return false;
                regexFlow.Add((id, parent));
                continue;
            }
            if (use is { kind: NodeKind.Assign, third: 0, fourth: 0, children: 0 } && Op(use, "="))
            {
                if (use.left == id && mutableBindings.Contains(N(id).symbol))
                {
                    requiredValues.Add(use.right);
                    continue;
                }
                if (use.right == id)
                {
                    if (PlainClasses.PayloadRegExpInputs.Contains(id) &&
                        PlainClasses.Writes.GetValueOrDefault(parent)?.Storage == RegExpStorage) continue;
                    var target = N(use.left);
                    if (target.kind == NodeKind.Name)
                    {
                        if (!BindMutable(target.symbol)) return false;
                        regexFlow.Add((id, declarations[target.symbol].Single().Key));
                        regexFlow.Add((id, parent));
                        pending.Enqueue(parent);
                        continue;
                    }
                    if (NumericArrayIndex(target))
                    {
                        arrayWork.Enqueue(target.left);
                        regexFlow.Add((id, parent));
                        pending.Enqueue(parent);
                        continue;
                    }
                }
            }
            if (use.kind == NodeKind.Binary && (Op(use, "===") || Op(use, "!==")) &&
                (use.left == id || use.right == id) &&
                N(use.left == id ? use.right : use.left) is { kind: NodeKind.Undefined, left: 0, right: 0, third: 0, fourth: 0, children: 0 })
            {
                undefinedComparisons.Add(parent, id);
                continue;
            }
            if (BooleanUse(id)) continue;
            if (use.kind == NodeKind.Call && use.left != id)
            {
                if (TruthOnlyStringMatch(parent, id)) { truthMatches.Add(parent); continue; }
                if (StringMatchCall(parent, id))
                {
                    if (ProvisionalGlobalRegExpMatches.ContainsKey(parent)) globalMatches.Add(parent);
                    else stringMatches.Add(parent);
                    needsPresent.Add(id);
                    continue;
                }
                if (use.children == id && N(id).next == 0 && incoming[parent] == 1 &&
                    TypedString(MethodReceiver(use, "search", c)))
                {
                    stringSearches.Add(parent);
                    needsPresent.Add(id);
                    continue;
                }
                if (StringPatternArgument(use, id)) { needsPresent.Add(id); continue; }
                if (!BindArgument(parent, id)) return false;
                continue;
            }
            if (use.kind == NodeKind.Return && use.left == id)
            {
                if (!BindReturn(parent)) return false;
                continue;
            }
            if (use.kind == NodeKind.Expression && use.left == id) continue;
            if (use is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                use.left != id || incoming[parent] != 1) return false;
            bool exec = is_text(use.name, "exec", c);
            if (exec || is_text(use.name, "test", c))
            {
                int callId = Parent(parent);
                var call = N(callId);
                if (call is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: not 0 } ||
                    call.left != parent || N(call.children).next != 0 ||
                    !Scalar(call.children, TypeKind.String) && !RequireMatchCapture(call.children)) return false;
                (exec ? execs : tests).Add(callId);
            }
            else if (is_text(use.name, "source", c))
            {
                if (!MlirPlainClasses.ReadOnlyUse(parent, c, Parents)) return false;
                reads.Add(parent, RegExpMember.Source);
            }
            else if (is_text(use.name, "lastIndex", c))
            {
                int assignmentId = Parent(parent);
                var assignment = N(assignmentId);
                if (assignment.kind == NodeKind.Assign && assignment.left == parent && Op(assignment, "=") &&
                    Scalar(assignment.right, TypeKind.Number)) writes.Add(assignmentId);
                else if (MlirPlainClasses.ReadOnlyUse(parent, c, Parents)) reads.Add(parent, RegExpMember.LastIndex);
                else return false;
            }
            else return false;
        }
        // Method bodies can introduce more aliases and call sites while their
        // arguments are being proved. Check each selected parameter against
        // the complete set before publishing any of the representations.
        foreach (var argument in methodArguments)
            if (!replacementsNeedingStringFields.ContainsKey(argument.Call) &&
                !BindKnownArgument(argument.Call, argument.Value, argument.Layout)) return false;
        if (pending.Count != 0 || recordWork.Count != 0 || arrayWork.Count != 0 || pendingRecordChoices.Count != 0) return false;
        if (!arrayValues.IsSubsetOf(Reachable(arrayLiterals, arrayFlow))) return false;
        foreach (var (method, sites) in recordMethodSites)
            if (functionResults.Contains(method))
                foreach (int site in sites) regexFlow.Add((get_symbol(method, c).function, site));
        var missing = Reachable(arrayReads, regexFlow);
        var missingRecords = Reachable(regexRecordRootStores.Keys, recordFlow);
        if (needsPresent.Overlaps(missing)) return false;
        if (missingRecords.Any(id => recordValues.ContainsKey(id) && !nullableRecordUses.Contains(id))) return false;
        if (!MatchInputsHavePlainFlags()) return false;
        if (functionResults.Overlaps(recordResults.Keys) ||
            !recordAssignments.IsSubsetOf(recordWrites.Keys) || !requiredValues.IsSubsetOf(values) || selectedCallbacks.Any(group =>
            group.Targets.Any(target => !functionResults.Contains(target.symbol))) || requiredRecords.Any(record =>
            !recordValues.TryGetValue(record.Id, out var actual) ||
            !MlirPlainClasses.SameFieldLayout(record.Layout, actual)) || !PlanClosureLayouts(out var closures) || !PlanMatches()) return false;
        // Class selection can discover some of the same record facts as this
        // pass. Validate every map overlap before publishing any regex facts,
        // then merge identical layouts and reject conflicting proofs.
        bool SameFields(MlirPlainClasses.Field[] left, MlirPlainClasses.Field[] right)
        {
            if (left == null || right == null) return left == right;
            if (left.Length != right.Length) return false;
            var unmatched = right.ToList();
            foreach (var field in left)
            {
                int match = unmatched.FindIndex(other => SameField(field, other));
                if (match < 0) return false;
                unmatched.RemoveAt(match);
            }
            return true;
        }
        bool SameField(MlirPlainClasses.Field left, MlirPlainClasses.Field right) =>
            left == null ? right == null : right != null && left.Name == right.Name &&
            left.Initializer == right.Initializer && left.Storage == right.Storage &&
            left.FactoryParameter == right.FactoryParameter && left.MethodSymbol == right.MethodSymbol &&
            left.CallbackSignature.Equals(right.CallbackSignature) && left.CallbackSignatureType == right.CallbackSignatureType &&
            left.StoredClosure == right.StoredClosure && left.SharedCell == right.SharedCell &&
            left.ArraySlot == right.ArraySlot && left.Optional == right.Optional && left.PayloadSlot == right.PayloadSlot &&
            left.RecordSnapshot == right.RecordSnapshot && left.OwnKeyFlag == right.OwnKeyFlag &&
            (left.RawStringArraySlot?.Selected == true) == (right.RawStringArraySlot?.Selected == true) &&
            SameFields(left.Nested, right.Nested) && SameFields(left.RowLayout, right.RowLayout) &&
            SameField(left.Alternative, right.Alternative);
        bool SameInitializers(MlirPlainClasses.LiteralInitializer[] left, MlirPlainClasses.LiteralInitializer[] right) =>
            left.Length == right.Length && left.Zip(right).All(pair =>
                SameField(pair.First.Field, pair.Second.Field) && pair.First.SpreadSource == pair.Second.SpreadSource &&
                SameFields(pair.First.SpreadFields, pair.Second.SpreadFields) && pair.First.Discard == pair.Second.Discard &&
                pair.First.SetOwnKeyFlag == pair.Second.SetOwnKeyFlag &&
                pair.First.SkipMissingSpread == pair.Second.SkipMissingSpread &&
                SameFields(pair.First.FieldsToCopy, pair.Second.FieldsToCopy));
        bool SameChoice(MlirPlainClasses.RecordChoice left, MlirPlainClasses.RecordChoice right) =>
            SameFields(left.First, right.First) && SameFields(left.Second, right.Second);
        bool SameChoiceRead(MlirPlainClasses.RecordChoiceRead left, MlirPlainClasses.RecordChoiceRead right) =>
            left.Symbol == right.Symbol && SameField(left.First, right.First) && SameField(left.Second, right.Second);
        bool SameVariantRead(MlirPlainClasses.RecordVariantRead left, MlirPlainClasses.RecordVariantRead right) =>
            SameField(left.Slot, right.Slot) && SameFields(left.Members, right.Members);
        bool SameClosure(MlirPlainClasses.ClosureObject left, MlirPlainClasses.ClosureObject right) =>
            left.Self == right.Self && left.DelegateTarget == right.DelegateTarget && left.ListReceiver == right.ListReceiver &&
            SameFields(left.Layout, right.Layout) && left.State.Count == right.State.Count &&
            left.State.All(entry => right.State.TryGetValue(entry.Key, out var field) && SameField(entry.Value, field)) &&
            (left.Initializers == null ? right.Initializers == null : right.Initializers != null &&
                left.Initializers.Length == right.Initializers.Length && left.Initializers.Zip(right.Initializers).All(pair =>
                    SameField(pair.First.Field, pair.Second.Field) && pair.First.IsSelector == pair.Second.IsSelector)) &&
            (left.CheckedStringCaptures == null ? right.CheckedStringCaptures == null :
                right.CheckedStringCaptures != null && left.CheckedStringCaptures.SetEquals(right.CheckedStringCaptures)) &&
            (left.Methods == null ? right.Methods == null : right.Methods != null && left.Methods.Count == right.Methods.Count &&
                left.Methods.All(entry => right.Methods.TryGetValue(entry.Key, out var method) && method.Equals(entry.Value)));
        bool SameGuardedRead((MlirPlainClasses.RecordVariantRead Plan, int[] Slots) left,
            (MlirPlainClasses.RecordVariantRead Plan, int[] Slots) right) =>
            SameVariantRead(left.Plan, right.Plan) && left.Slots.SequenceEqual(right.Slots);
        bool CanMerge<T>(Dictionary<int, T> current, Dictionary<int, T> proposed, Func<T, T, bool> same) =>
            proposed.All(entry => !current.TryGetValue(entry.Key, out var prior) || same(prior, entry.Value));
        bool Stage<T>(Dictionary<int, T> map, int key, T value, Func<T, T, bool> same)
        {
            if (map.TryGetValue(key, out var prior)) return same(prior, value);
            map.Add(key, value);
            return true;
        }
        void Merge<T>(Dictionary<int, T> current, Dictionary<int, T> proposed)
        {
            foreach (var entry in proposed) current.TryAdd(entry.Key, entry.Value);
        }
        var plannedArrayBindings = arrayBindings.ToDictionary(symbol => symbol, _ => RegExpArrayStorage);
        var plannedGuardedReads = guardedSlots.ToDictionary(entry => entry.Key,
            entry => (guardedReads[entry.Key], entry.Value));
        var plannedReplacements = replacementsNeedingStringFields.ToDictionary(entry => entry.Key, entry => entry.Value);
        var plannedClosureCalls = new Dictionary<int, int>();
        var plannedClosureObjects = new Dictionary<int, MlirPlainClasses.ClosureObject>();
        var plannedClosureMethods = new Dictionary<int, MlirPlainClasses.ClosureObject>();
        var plannedSiblingCalls = new Dictionary<int, int>();
        var plannedClosureOwners = new Dictionary<int, int>();
        var plannedMethodCreations = new Dictionary<int, int>();
        var plannedRecordResults = new Dictionary<int, MlirPlainClasses.Field[]>();
        foreach (var (symbol, layout) in recordResults)
            if (!Stage(plannedRecordResults, symbol, layout, SameFields))
                throw new MlirTypedRejectionException("Dynamic code is disabled. Repeated regex record results disagree.");
        var plannedInstances = new Dictionary<int, MlirPlainClasses.Field[]>();
        var plannedLocalInstances = new Dictionary<int, MlirPlainClasses.Field[]>();
        foreach (var (symbol, layout) in recordBindings)
        {
            int declaration = declarations[symbol].Single().Key;
            if (!Stage(module.Contains(declaration) ? plannedInstances : plannedLocalInstances, symbol, layout, SameFields))
                throw new MlirTypedRejectionException("Dynamic code is disabled. Repeated regex record bindings disagree.");
        }
        foreach (var (closure, state) in closures)
        {
            foreach (int call in closure.Calls)
                if (!Stage(plannedClosureCalls, call, closure.Function.symbol, EqualityComparer<int>.Default.Equals))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A closure call has conflicting targets.");
            if (storedClosureSites.TryGetValue(closure.Function.symbol, out var sites))
                foreach (int call in sites)
                    if (!Stage(plannedClosureCalls, call, closure.Function.symbol, EqualityComparer<int>.Default.Equals))
                        throw new MlirTypedRejectionException("Dynamic code is disabled. A closure call has conflicting targets.");
            var captured = new MlirPlainClasses.ClosureObject(null, state, state.Values.ToArray());
            if (!Stage(plannedClosureObjects, closure.Creation, captured, SameClosure) ||
                !Stage(plannedClosureMethods, closure.Function.symbol, captured, SameClosure) ||
                !Stage(plannedClosureOwners, closure.Creation, closure.Function.symbol, EqualityComparer<int>.Default.Equals) ||
                !Stage(plannedMethodCreations, closure.Function.symbol, closure.Creation, EqualityComparer<int>.Default.Equals))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A returned closure has conflicting layouts.");
            foreach (int call in closure.SelfCalls)
                if (!Stage(plannedSiblingCalls, call, closure.Function.symbol, EqualityComparer<int>.Default.Equals))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A closure call has conflicting targets.");
            if (!Stage(plannedRecordResults, closure.Factory.symbol, state.Values.ToArray(), SameFields))
                throw new MlirTypedRejectionException("Dynamic code is disabled. Repeated regex record results disagree.");
            foreach (int declaration in closure.Bindings)
            {
                int symbol = N(declaration).symbol;
                if (!Stage(module.Contains(declaration) ? plannedInstances : plannedLocalInstances,
                        symbol, state.Values.ToArray(), SameFields))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. Repeated regex record bindings disagree.");
            }
        }
        if (!CanMerge(PlainClasses.RecordLiterals, recordLiterals, SameFields) ||
            !CanMerge(PlainClasses.RecordResults, plannedRecordResults, SameFields) ||
            !CanMerge(PlainClasses.RecordInitializers, recordInitializers, SameInitializers) ||
            !CanMerge(PlainClasses.Reads, recordReads, SameField) ||
            !CanMerge(PlainClasses.LocalRecordChoices, localRecordChoices, SameChoice) ||
            !CanMerge(PlainClasses.RecordChoiceReads, recordChoiceReads, SameChoiceRead) ||
            !CanMerge(PlainClasses.RecordVariantReads, variantReads, SameVariantRead) ||
            !CanMerge(PlainClasses.RecordVariantInputs, variantInputs, EqualityComparer<int>.Default.Equals) ||
            !CanMerge(PlainClasses.RegexRecordStores, regexRecordStores, SameFields) ||
            !CanMerge(PlainClasses.RegexRecordRootStores, regexRecordRootStores, EqualityComparer<int>.Default.Equals) ||
            !CanMerge(PlainClasses.Writes, recordWrites, SameField) ||
            !CanMerge(PlainClasses.Calls, recordMethodCalls, EqualityComparer<int>.Default.Equals) ||
            !CanMerge(TypedArrayBindings, plannedArrayBindings, StringComparer.Ordinal.Equals) ||
            !CanMerge(RegExpUndefinedComparisons, undefinedComparisons, EqualityComparer<int>.Default.Equals) ||
            !CanMerge(VariantRegExpCalls, variantCalls, (left, right) =>
                left.Exec == right.Exec && SameVariantRead(left.Plan, right.Plan)) ||
            !CanMerge(GuardedRegExpReads, plannedGuardedReads, SameGuardedRead) ||
            !CanMerge(RegExpReplacementsNeedingStringFields, plannedReplacements, EqualityComparer<int>.Default.Equals) ||
            !CanMerge(RecordClosureCalls, plannedClosureCalls, EqualityComparer<int>.Default.Equals) ||
            !CanMerge(PlainClasses.ClosureObjects, plannedClosureObjects, SameClosure) ||
            !CanMerge(PlainClasses.ClosureMethods, plannedClosureMethods, SameClosure) ||
            plannedClosureOwners.Any(entry => PlainClasses.ClosureObjects.TryGetValue(entry.Key, out var existing) &&
                !PlainClasses.ClosureMethods.Any(method => method.Key == entry.Value && ReferenceEquals(method.Value, existing))) ||
            plannedMethodCreations.Any(entry => PlainClasses.ClosureMethods.TryGetValue(entry.Key, out var existing) &&
                !PlainClasses.ClosureObjects.Any(creation => creation.Key == entry.Value && ReferenceEquals(creation.Value, existing))) ||
            !CanMerge(PlainClasses.SiblingClosureCalls, plannedSiblingCalls, EqualityComparer<int>.Default.Equals) ||
            !CanMerge(PlainClasses.Instances, plannedInstances, SameFields) ||
            !CanMerge(PlainClasses.LocalInstances, plannedLocalInstances, SameFields) ||
            !CanMerge(StringOrRegExpReads, unionReads, EqualityComparer<bool>.Default.Equals) ||
            !CanMerge(RegExpReads, reads, EqualityComparer<RegExpMember>.Default.Equals) ||
            !CanMerge(ClosedScalarReturns, nullMethodsPreview(), StringComparer.Ordinal.Equals))
            throw new MlirTypedRejectionException("Dynamic code is disabled. Repeated regex and class proofs disagree.");

        Dictionary<int, string> nullMethodsPreview()
        {
            var nullMethods = recordMethods.Where(method =>
                N(MlirPlainClasses.SoleReturn(N(get_symbol(method, c).function), c)) is { kind: NodeKind.Null, left: 0 }).ToHashSet();
            return nullMethods.ToDictionary(method => method, _ => PrimitiveValueStorage);
        }
        RegExpBindings.UnionWith(bindings);
        RegExpArrayLiterals.UnionWith(arrayLiterals);
        MissingRegExpValues.UnionWith(missing);
        Merge(TypedArrayBindings, plannedArrayBindings);
        Merge(RegExpUndefinedComparisons, undefinedComparisons);
        RegExpReturns.UnionWith(functionResults);
        foreach (var group in selectedCallbacks) group.Select(this);
        Merge(PlainClasses.ClosureObjects, plannedClosureObjects);
        Merge(PlainClasses.ClosureMethods, plannedClosureMethods);
        Merge(PlainClasses.SiblingClosureCalls, plannedSiblingCalls);
        PlainClasses.Methods.UnionWith(closures.Select(entry => entry.Closure.Function.symbol));
        Merge(PlainClasses.RecordResults, plannedRecordResults);
        Captured.ExceptWith(closures.SelectMany(entry => entry.State.Keys));
        foreach (var closure in closures)
            foreach (int declaration in closure.Closure.Bindings) Captured.Remove(N(declaration).symbol);
        Merge(RecordClosureCalls, plannedClosureCalls);
        StringOrRegExpParameters.UnionWith(unionParameters);
        Merge(StringOrRegExpReads, unionReads);
        RegExpConstructions.UnionWith(origins);
        Merge(RegExpReads, reads);
        RegExpTests.UnionWith(tests);
        RegExpTruthMatches.UnionWith(truthMatches);
        RegExpExecs.UnionWith(execs);
        Merge(VariantRegExpCalls, variantCalls);
        Merge(GuardedRegExpReads, plannedGuardedReads);
        StringRegExpMatches.UnionWith(stringMatches);
        GlobalRegExpMatches.UnionWith(globalMatches);
        StringRegExpSearches.UnionWith(stringSearches);
        Merge(RegExpReplacementsNeedingStringFields, plannedReplacements);
        RegExpWrites.UnionWith(writes);
        Merge(PlainClasses.RecordLiterals, recordLiterals);
        PlainClasses.RecordAssertions.UnionWith(recordAssertions);
        Merge(PlainClasses.RecordInitializers, recordInitializers);
        Merge(PlainClasses.Reads, recordReads);
        Merge(PlainClasses.LocalRecordChoices, localRecordChoices);
        Merge(PlainClasses.RecordChoiceReads, recordChoiceReads);
        Merge(PlainClasses.RecordVariantReads, variantReads);
        Merge(PlainClasses.RecordVariantInputs, variantInputs);
        Merge(PlainClasses.RegexRecordStores, regexRecordStores);
        Merge(PlainClasses.RegexRecordRootStores, regexRecordRootStores);
        // The class planner still owns the guards for the original field reads.
        PlainClasses.RecursiveRecordReads.UnionWith(missingRecords.Where(id =>
            recordValues.ContainsKey(id) && !regexRecordRootStores.ContainsKey(id)));
        Merge(PlainClasses.Writes, recordWrites);
        PlainClasses.Methods.UnionWith(recordMethods);
        Merge(PlainClasses.Calls, recordMethodCalls);
        PlainClasses.RecordCallsWithSurplus.UnionWith(surplusRecordCalls);
        var nullMethods = recordMethods.Where(method =>
            N(MlirPlainClasses.SoleReturn(N(get_symbol(method, c).function), c)) is { kind: NodeKind.Null, left: 0 }).ToHashSet();
        foreach (int method in nullMethods) ClosedScalarReturns.TryAdd(method, PrimitiveValueStorage);
        foreach (var (call, method) in recordMethodCalls)
        {
            if (!nullMethods.Contains(method)) continue;
            PrimitiveReturnCalls.Add(call);
            int comparison = Parent(call);
            if (incoming[comparison] == 1 && MlirPlainClasses.IsPrimitiveMissingComparison(N(comparison), call, c))
                PrimitiveMissingComparisons.Add(comparison);
        }
        foreach (var (symbol, layout) in recordBindings)
        {
            int declaration = declarations[symbol].Single().Key;
            if (missingRecords.Contains(declaration)) PlainClasses.NullableRecordBindings.Add(symbol);
            if (module.Contains(declaration))
            {
                Captured.Remove(symbol);
            }
        }
        Merge(PlainClasses.Instances, plannedInstances);
        Merge(PlainClasses.LocalInstances, plannedLocalInstances);

        bool PlanClosureLayouts(out List<(RecordClosure Closure, Dictionary<int, MlirPlainClasses.Field> State)> layouts)
        {
            layouts = [];
            var callbacks = selectedCallbacks.ToDictionary(group => group.Parameter, group => group.Targets[0]);
            var published = new HashSet<int>();
            foreach (var closure in returnedClosures.Values)
            {
                if (!functionResults.Contains(closure.Function.symbol))
                {
                    if (closure.StoredValues.Length != 0) return false;
                    continue;
                }
                var state = new Dictionary<int, MlirPlainClasses.Field>();
                foreach (int declaration in closure.State)
                {
                    var binding = N(declaration);
                    int symbol = binding.symbol;
                    var callback = callbacks.GetValueOrDefault(symbol);
                    string storage = callback.symbol != 0 ? "!tsnet.clr_delegate" :
                        arrayBindings.Contains(symbol) ? RegExpArrayStorage :
                        bindings.Contains(symbol) ? RegExpStorage :
                        ScalarClosureStorage(binding, c);
                    if (storage == null || !published.Add(symbol)) return false;
                    state.Add(symbol, new(binding.name, 0, storage, CallbackSignature: callback));
                }
                if (closure.Bindings.Select(id => N(id).symbol).Any(symbol =>
                    arrayBindings.Contains(symbol) || bindings.Contains(symbol) || recordBindings.ContainsKey(symbol) ||
                    callbacks.ContainsKey(symbol) || TypedArrayBindings.ContainsKey(symbol))) return false;
                layouts.Add((closure, state));
            }

            // The candidate owners above are the only captures that the regex,
            // array and callback proofs may admit without a lexical frame.
            return captureCandidates.All(symbol => published.Contains(symbol) ||
                !bindings.Contains(symbol) && !arrayBindings.Contains(symbol) && !callbacks.ContainsKey(symbol));
        }

        bool Bind(int symbol, bool staticBinding)
        {
            if (declarations[symbol].Count() != 1 || !staticBinding && Captured.Contains(symbol) && !captureCandidates.Contains(symbol) ||
                arrayBindings.Contains(symbol) ||
                recordBindings.ContainsKey(symbol) || unionParameters.Contains(symbol) ||
                PlainClasses.Instances.ContainsKey(symbol) || PlainClasses.LocalInstances.ContainsKey(symbol))
                return false;
            if (bindings.Add(symbol))
            {
                int declaration = declarations[symbol].Single().Key;
                foreach (int read in names[symbol])
                {
                    regexFlow.Add((declaration, read));
                    pending.Enqueue(read);
                }
            }
            return true;
        }

        bool BindMutable(int symbol)
        {
            if (mutableBindings.Contains(symbol)) return true;
            if (declarations[symbol].Count() != 1) return false;
            var binding = declarations[symbol].Single().Value;
            var node = binding.Source;
            if (binding.Scope == 0 || binding.IsParameter || binding.IsVar || Captured.Contains(symbol) ||
                node is not { kind: NodeKind.Variable, constant: false, left: not 0, right: 0, third: 0, fourth: 0 } ||
                !Bind(symbol, staticBinding: false)) return false;
            mutableBindings.Add(symbol);
            requiredValues.Add(node.left);
            var initializer = N(node.left);
            if (NumericArrayIndex(initializer)) arrayWork.Enqueue(initializer.left);
            return true;
        }

        bool NumericArrayIndex(Node node) => node is { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
            Scalar(node.right, TypeKind.Number);

        bool PlanArrayValue(int id)
        {
            if (!arrayValues.Add(id)) return true;
            if (id == 0 || incoming[id] != 1) return false;
            var node = N(id);
            if (node.kind == NodeKind.Array)
            {
                arrayLiterals.Add(id);
                foreach (int item in List(node.children))
                    if (N(item) is not { kind: NodeKind.Undefined, constant: true, left: 0 }) requiredValues.Add(item);
            }
            else if (node.kind == NodeKind.Name && BindArray(node.symbol))
                arrayFlow.Add((declarations[node.symbol].Single().Key, id));
            else return false;

            int parent = Parent(id);
            var use = N(parent);
            if (use is { kind: NodeKind.Variable, left: not 0 } && use.left == id)
                return BindArray(use.symbol);
            if (use.kind == NodeKind.Call && use.left != id && N(use.left).kind == NodeKind.Name &&
                ClosedParameter(parent, id, out int parameter, out _)) return BindArray(parameter);
            if (use.left != id || incoming[parent] != 1) return false;
            if (use is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 })
                return is_text(use.name, "length", c) && MlirPlainClasses.ReadOnlyUse(parent, c, Parents);
            if (!NumericArrayIndex(use)) return false;
            var consumer = N(Parent(parent));
            if (consumer is { kind: NodeKind.Assign, right: not 0, third: 0, fourth: 0, children: 0 } &&
                consumer.left == parent && Op(consumer, "="))
                // Writes extend the length even for undefined. The closed uses cannot
                // distinguish an explicit undefined from a hole at an existing index.
                requiredValues.Add(consumer.right);
            else
            {
                arrayReads.Add(parent);
                pending.Enqueue(parent);
            }
            return true;
        }

        bool BindArray(int symbol)
        {
            if (arrayBindings.Contains(symbol)) return true;
            if (declarations[symbol].Count() != 1 || bindings.Contains(symbol) || unionParameters.Contains(symbol) ||
                recordBindings.ContainsKey(symbol) || TypedArrayBindings.ContainsKey(symbol) ||
                PlainClasses.Instances.ContainsKey(symbol) || PlainClasses.LocalInstances.ContainsKey(symbol)) return false;
            var (declaration, binding) = declarations[symbol].Single();
            if (binding.Scope == 0 ? !module.Contains(declaration) : Captured.Contains(symbol) && !captureCandidates.Contains(symbol)) return false;
            arrayBindings.Add(symbol);
            if (binding.IsParameter)
            {
                var owner = N(EnclosingFunction(declaration));
                if (!OrdinaryForwardingParameter(binding.Source) ||
                    !RootFunctions.ContainsKey(owner.symbol) && !ModuleArrowBindings.ContainsKey(owner.symbol) ||
                    !ClosedCalls(owner, out var calls) || calls.Count == 0) return false;
                int position = Array.IndexOf(List(owner.children).ToArray(), declaration);
                if (position < 0) return false;
                foreach (int site in calls)
                {
                    int actual = List(N(site).children).Skip(position).FirstOrDefault();
                    if (actual == 0) return false;
                    ArrayInput(actual);
                }
            }
            else
            {
                if (binding.IsVar || binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 })
                    return false;
                ArrayInput(binding.Source.left);
            }
            foreach (int use in names[symbol]) arrayWork.Enqueue(use);
            return true;

            void ArrayInput(int value)
            {
                arrayFlow.Add((value, declaration));
                arrayWork.Enqueue(value);
            }
        }

        static HashSet<int> Reachable(ICollection<int> roots, List<(int From, int To)> edges)
        {
            var reached = new HashSet<int>(roots);
            if (reached.Count == 0) return reached;
            var successors = edges.ToLookup(edge => edge.From, edge => edge.To);
            var work = new Queue<int>(reached);
            while (work.TryDequeue(out int id))
                foreach (int successor in successors[id])
                    if (reached.Add(successor)) work.Enqueue(successor);
            return reached;
        }

        bool BindArgument(int invocation, int value, MlirPlainClasses.Field[] layout = null)
        {
            if (N(N(invocation).left).kind == NodeKind.Property && !PlainClasses.Calls.ContainsKey(invocation))
            {
                waitingArguments.Enqueue((invocation, value, layout));
                methodArguments.Add((invocation, value, layout));
                return true;
            }
            return BindKnownArgument(invocation, value, layout);
        }

        bool BindKnownArgument(int invocation, int value, MlirPlainClasses.Field[] layout)
        {
            if (!ClosedParameter(invocation, value, out int symbol, out var supplied)) return false;
            if (layout != null)
            {
                if (!BindRecord(symbol, layout)) return false;
                int parameter = declarations[symbol].Single().Key;
                foreach (int actual in supplied)
                {
                    requiredRecords.Add((actual, layout));
                    recordFlow.Add((actual, parameter));
                }
                return true;
            }
            if (supplied.Any(StringArgument)) return BindUnionParameter(symbol, supplied);
            requiredValues.UnionWith(supplied);
            if (!Bind(symbol, staticBinding: false)) return false;
            int declaration = declarations[symbol].Single().Key;
            foreach (int actual in supplied) regexFlow.Add((actual, declaration));
            return true;
        }

        bool StringPatternArgument(Node call, int argument)
        {
            int receiver = StringPatternReceiver(call, argument, allowSplit: true);
            if (receiver == 0) return false;
            if (TypedString(receiver)) return true;
            int invocation = Parent(argument);
            if (PlainClasses.Calls.ContainsKey(invocation) || PlainClasses.StaticMethodCalls.ContainsKey(invocation) ||
                recordMethodCalls.ContainsKey(invocation)) return false;
            // A closed record can prove a string even when the source field is typed as any.
            var field = recordReads.GetValueOrDefault(receiver) ?? PlainClasses.Reads.GetValueOrDefault(receiver);
            if (field is { Storage: "!tsnet.string" or "!tsnet.optional_string", Optional: false, OwnKeyFlag: 0,
                    MethodSymbol: 0, StoredClosure: 0, Alternative: null } &&
                !PlainClasses.InstanceGetterReads.ContainsKey(receiver) && !PlainClasses.StaticGetterReads.ContainsKey(receiver) &&
                !PlainClasses.RecordVariantReads.ContainsKey(receiver)) return true;
            return RequireMatchCapture(receiver);
        }

        int StringPatternReceiver(Node call, int argument, bool allowSplit)
        {
            if (call.children != argument || call.right != 0 || call.third != 0 || call.fourth != 0 ||
                List(call.children).Any(id => N(id).kind == NodeKind.Spread)) return 0;
            var method = N(call.left);
            return method is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                (is_text(method.name, "replace", c) || allowSplit && is_text(method.name, "split", c)) ? method.left : 0;
        }

        bool DeferStringReplacement(int call, int argument)
        {
            int receiver = StringPatternReceiver(N(call), argument, allowSplit: false);
            if (!values.Contains(argument) || incoming[call] != 1 || incoming[receiver] != 1 ||
                N(receiver) is not { kind: NodeKind.Property, type: not 0, left: not 0, right: 0,
                    third: 0, fourth: 0, children: 0 } field ||
                get_type(field.type, c).kind != TypeKind.Any || MlirPlainClasses.RecordReadName(field, c) == 0 ||
                !replacementsNeedingStringFields.TryAdd(call, receiver)) return false;
            needsPresent.Add(argument);
            return true;
        }

        bool TruthOnlyStringMatch(int id, int argument)
        {
            var call = N(id);
            int receiver = MethodReceiver(call, "match", c);
            if (receiver == 0 || incoming[id] != 1 || call.children != argument || N(argument).next != 0 ||
                !TypedString(receiver) || !Constructor(argument) || !BooleanUse(id, uniquePath: true))
                return false;
            int pattern = N(argument).children;
            if (pattern == 0 || N(pattern).kind != NodeKind.String) return false;
            return HasNoGlobalOrStickyFlag(argument);
        }

        bool StringMatchCall(int id, int argument)
        {
            var call = N(id);
            return call.children == argument && N(argument).next == 0 && incoming[id] == 1 &&
                TypedString(MethodReceiver(call, "match", c));
        }

        bool MatchInputsHavePlainFlags()
        {
            if (stringMatches.Count == 0) return true;
            ILookup<int, int> predecessors = null;
            HashSet<int> writtenFields = null;
            var active = new HashSet<(int, RegExpFieldPath)>();
            var complete = new HashSet<(int, RegExpFieldPath)>();
            return stringMatches.All(call => Check(N(call).children, null, 64));

            bool Check(int syntax, RegExpFieldPath path, int budget)
            {
                if (budget == 0 || syntax == 0) return false;
                var key = (syntax, path);
                if (complete.Contains(key)) return true;
                if (!active.Add(key)) return false;
                bool result = Resolve(syntax, path, budget);
                active.Remove(key);
                if (result) complete.Add(key);
                return result;
            }

            bool Resolve(int syntax, RegExpFieldPath path, int budget)
            {
                var node = N(syntax);
                // The class field holds the whole record. Continue through its store
                // without consuming any of the fields in the path.
                if (regexRecordRootStores.TryGetValue(syntax, out int store))
                    return path != null && Check(N(store).right, path, budget - 1);
                if (path == null && !recordReads.ContainsKey(syntax))
                {
                    int origin = RegExpConstructionOrigin(syntax, c, declarations, recordReads, recordLiterals,
                        recordInitializers, UnwrittenField, StaticRecordReads, StaticRecordWrites);
                    // A global match produces a list of whole matches rather than a single capture set.
                    return origin != 0 && Constructor(origin) && HasNoGlobalOrStickyFlag(origin);
                }
                if (recordReads.TryGetValue(syntax, out var read))
                {
                    if (!UnwrittenField(read) || (path == null ? read.Storage != RegExpStorage : read.Nested == null))
                        return false;
                    return Check(node.left, new(read.Name, path), budget - 1);
                }
                if (node.kind == NodeKind.Object)
                {
                    if (!recordLiterals.TryGetValue(syntax, out var fields) ||
                        recordInitializers.TryGetValue(syntax, out var steps) && steps.Any(step => step.SpreadSource != 0))
                        return false;
                    var field = fields.FirstOrDefault(candidate => candidate.Name == path.Name);
                    return field != null && UnwrittenField(field) &&
                        (path.Next == null ? field.Storage == RegExpStorage : field.Nested != null) &&
                        Check(field.Initializer, path.Next, budget - 1);
                }
                if (PreservesRecord(node)) return Check(node.left, path, budget - 1);
                if (node.kind is not (NodeKind.Name or NodeKind.Variable) ||
                    !recordBindings.ContainsKey(node.symbol)) return false;
                predecessors ??= recordFlow.ToLookup(edge => edge.To, edge => edge.From);
                var inputs = predecessors[syntax].Distinct().ToArray();
                return inputs.Length != 0 && inputs.All(input => Check(input, path, budget - 1));
            }

            bool UnwrittenField(MlirPlainClasses.Field field)
            {
                writtenFields ??= recordWrites.Values.Concat(PlainClasses.Writes.Values).Select(value => value.Name).ToHashSet();
                return field is { Alternative: null, Optional: false, OwnKeyFlag: 0, MethodSymbol: 0, StoredClosure: 0 } &&
                    !writtenFields.Contains(field.Name);
            }
        }

        bool HasNoGlobalOrStickyFlag(int regex)
        {
            int flags = N(N(regex).children).next;
            if (flags == 0) return true;
            if (N(flags).kind != NodeKind.String) return false;
            int text = get_token(N(flags).token, c).text;
            return Enumerable.Range(0, text_size(text, c))
                .All(index => text_byte(text, index, c) is not ((byte)'g' or (byte)'y'));
        }

        bool RequireMatchCapture(int id)
        {
            var index = N(id);
            if (index is not { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                !Scalar(index.right, TypeKind.Number)) return false;
            var receiver = N(index.left);
            if (receiver.kind != NodeKind.Name || declarations[receiver.symbol].Count() != 1) return false;
            var binding = declarations[receiver.symbol].Single().Value;
            if (binding.IsVar || binding.IsParameter || binding.Source is not
                { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 }) return false;
            if (binding.Source.constant ? !ExecSource(binding.Source.left) :
                AssignedMatchLocal(receiver.symbol) is not {} local || !local.Writes.All(write => ExecSource(N(write).right)))
                return false;
            requiredMatchCaptures.Add(id);
            return true;

            bool ExecSource(int source)
            {
                int arm = MatchArmOfNullChoice(source);
                var call = N(arm == 0 ? source : arm);
                var method = N(call.left);
                return call is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } &&
                    method is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    is_text(method.name, "exec", c);
            }
        }

        int MatchArmOfNullChoice(int id)
        {
            if (N(id) is not { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0,
                    fourth: 0, children: 0 } choice ||
                incoming[id] != 1 || incoming[choice.right] != 1 || incoming[choice.third] != 1) return 0;
            bool firstNull = PlainNull(choice.right), secondNull = PlainNull(choice.third);
            return firstNull == secondNull ? 0 : firstNull ? choice.third : choice.right;

            bool PlainNull(int arm) => N(arm) is { kind: NodeKind.Null, left: 0, right: 0, third: 0, fourth: 0, children: 0 };
        }

        MatchLocalAssignments AssignedMatchLocal(int symbol)
        {
            guardedMatchAssignments ??= [];
            if (guardedMatchAssignments.TryGetValue(symbol, out var assignment)) return assignment;
            assignment = FindAssignments();
            guardedMatchAssignments.Add(symbol, assignment);
            return assignment;

            MatchLocalAssignments FindAssignments()
            {
                if (Captured.Contains(symbol) || declarations[symbol].Count() != 1) return null;
                var (declaration, binding) = declarations[symbol].Single();
                if (binding is not { Scope: > 0, IsParameter: false, IsVar: false,
                    Source: { kind: NodeKind.Variable, constant: false, left: not 0, right: 0, third: 0, fourth: 0 } source } ||
                    N(source.left) is not { kind: NodeKind.Undefined, constant: true, left: 0 } initializer ||
                    !Op(initializer, "undefined")) return null;
                var writes = new HashSet<int>();
                var reads = new HashSet<int>();
                foreach (int use in names[symbol])
                {
                    if (incoming[use] != 1) return null;
                    int consumer = Parent(use);
                    var node = N(consumer);
                    if (node.kind == NodeKind.Assign && node.left == use)
                    {
                        if (incoming[consumer] != 1 || !PlainAssignment(node, c) ||
                            !SupportedMatchStore(consumer)) return null;
                        writes.Add(consumer);
                    }
                    else reads.Add(use);
                }
                return writes.Count != 0 && ReadsHaveValue(declaration, initializer: false, reads, writes, c, incoming,
                    assignedOnOutcome: condition => AssignsOnOutcome(condition, 64)) ? new(writes, reads) : null;

                bool SupportedMatchStore(int store)
                {
                    if (DiscardedAssignment(store, c, incoming)) return true;
                    for (int child = store, parent = Parent(child); parent != 0; child = parent, parent = Parent(parent))
                    {
                        if (incoming[parent] != 1) return false;
                        var node = N(parent);
                        if (node.kind is NodeKind.If or NodeKind.While) return node.left == child;
                        if (node.kind == NodeKind.Binary && (Op(node, "&&") || Op(node, "||")) &&
                            (node.left == child || node.right == child)) continue;
                        if (node.kind != NodeKind.Unary || !Op(node, "!") || node.left != child) return false;
                    }
                    return false;
                }

                (bool WhenTrue, bool WhenFalse) AssignsOnOutcome(int test, int remaining)
                {
                    if (test == 0 || remaining == 0 || incoming[test] != 1) return default;
                    if (writes.Contains(test)) return (true, true);
                    var node = N(test);
                    if (node.kind == NodeKind.Unary && Op(node, "!"))
                    {
                        var inner = AssignsOnOutcome(node.left, remaining - 1);
                        return (inner.WhenFalse, inner.WhenTrue);
                    }
                    if (node.kind != NodeKind.Binary || !Op(node, "&&") && !Op(node, "||")) return default;
                    var left = AssignsOnOutcome(node.left, remaining - 1);
                    var right = AssignsOnOutcome(node.right, remaining - 1);
                    return Op(node, "&&")
                        ? (left.WhenTrue || right.WhenTrue, left.WhenFalse && (left.WhenTrue || right.WhenFalse))
                        : (left.WhenTrue && (left.WhenFalse || right.WhenTrue), left.WhenFalse || right.WhenFalse);
                }
            }
        }

        bool StringArgument(int id) => N(id) is { kind: not NodeKind.Undefined, type: not 0 } value &&
            get_type(value.type, c).kind == TypeKind.String;

        bool BindUnionParameter(int symbol, List<int> supplied)
        {
            if (declarations[symbol].Count() != 1 || Captured.Contains(symbol) || bindings.Contains(symbol) || arrayBindings.Contains(symbol) ||
                recordBindings.ContainsKey(symbol) || PlainClasses.Instances.ContainsKey(symbol) ||
                PlainClasses.LocalInstances.ContainsKey(symbol)) return false;
            var parameter = declarations[symbol].Single().Value.Storage;
            if (get_type(parameter.type, c).kind is not (TypeKind.Any or TypeKind.Unknown)) return false;
            requiredValues.UnionWith(supplied.Where(id => !StringArgument(id)));
            needsPresent.UnionWith(supplied.Where(id => !StringArgument(id)));
            if (!unionParameters.Add(symbol)) return true;
            foreach (int read in names[symbol])
            {
                if (incoming[read] != 1) return false;
                var parent = N(Parent(read));
                if (parent.kind == NodeKind.TypeOf && parent.left == read) continue;
                if (!GuardedUnionArm(read, symbol, out bool text))
                {
                    if (parent.kind == NodeKind.Call && StringPatternArgument(parent, read)) continue;
                    return false;
                }
                if (text && !MlirPlainClasses.ReadOnlyUse(read, c, Parents)) return false;
                unionReads.Add(read, text);
                if (!text) pending.Enqueue(read);
            }
            return true;
        }

        bool GuardedUnionArm(int read, int symbol, out bool text)
        {
            text = false;
            for (int child = read, ancestor = Parent(read); ancestor != 0; child = ancestor, ancestor = Parent(ancestor))
            {
                var branch = N(ancestor);
                if (branch.kind == NodeKind.Function) break;
                if (branch.kind is not (NodeKind.If or NodeKind.Conditional) ||
                    child != branch.right && child != branch.third) continue;
                var test = N(branch.left);
                if (test.kind != NodeKind.Binary || !Op(test, "===") && !Op(test, "!==")) continue;
                var left = N(test.left);
                var right = N(test.right);
                if (right.kind == NodeKind.TypeOf) (left, right) = (right, left);
                if (left.kind != NodeKind.TypeOf || right.kind != NodeKind.String || !Op(right, "string") ||
                    N(left.left) is not { kind: NodeKind.Name } target || target.symbol != symbol) continue;
                text = (child == branch.right) == Op(test, "===");
                return true;
            }
            return false;
        }

        bool ClosedParameter(int invocation, int argument, out int symbol, out List<int> supplied)
        {
            symbol = 0;
            supplied = [];
            var call = N(invocation);
            Node function;
            IEnumerable<int> calls;
            if (PlainClasses.Calls.TryGetValue(invocation, out int method) && PlainClasses.ClosureMethods.ContainsKey(method))
            {
                function = N(get_symbol(method, c).function);
                calls = closureCalls[method];
            }
            else if (recordMethodCalls.TryGetValue(invocation, out method))
            {
                function = N(get_symbol(method, c).function);
                calls = recordMethodSites[method];
            }
            else
            {
                if (N(call.left) is not { kind: NodeKind.Name } target) return false;
                if (ModuleArrows.TryGetValue(target.symbol, out var arrow))
                {
                    function = arrow.Function;
                    calls = arrow.Calls.Where(LiveSyntax);
                }
                else
                {
                    if (!RootFunctions.TryGetValue(target.symbol, out function) || !ClosedCalls(function, out var directCalls)) return false;
                    calls = directCalls;
                }
            }
            int position = Array.IndexOf(List(call.children).ToArray(), argument);
            var parameters = List(function.children).ToArray();
            if (position < 0 || position >= parameters.Length || !OrdinaryForwardingParameter(N(parameters[position]))) return false;
            foreach (int site in calls)
            {
                int actual = List(N(site).children).Skip(position).FirstOrDefault();
                if (actual == 0) return false;
                supplied.Add(actual);
            }
            symbol = N(parameters[position]).symbol;
            return supplied.Count != 0;
        }

        bool ClosedCalls(Node function, out List<int> calls)
        {
            if (ModuleArrowBindings.TryGetValue(function.symbol, out int binding))
            {
                calls = [..ModuleArrows[binding].Calls.Where(LiveSyntax)];
                return true;
            }
            calls = [];
            if (function.right != 0 || function.fourth != 0 || function.internal_continuation ||
                Captured.Contains(function.symbol) || functionValues.Contains(function.symbol) ||
                declarations.Contains(function.symbol)) return false;
            foreach (int read in names[function.symbol])
            {
                int call = Parent(read);
                var invocation = N(call);
                if (invocation is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } || invocation.left != read ||
                    incoming[read] != 1 || List(invocation.children).Any(id => N(id).kind == NodeKind.Spread)) return false;
                calls.Add(call);
            }
            return true;
        }

        int EnclosingFunction(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        bool LiveSyntax(int id)
        {
            if (PlainClasses.UnusedStaticMembers.Count == 0 && replayUnusedFunctionBodies is not { Count: > 0 } &&
                provisionalUnusedGetters is not { Count: > 0 }) return true;
            var node = N(id);
            if (replayUnusedFunctionBodies is { Count: > 0 } omitted &&
                (replayUnusedFunctionSyntax(id) || node.kind == NodeKind.FunctionValue && omitted.Contains(node.left)))
                return false;
            if (node.kind == NodeKind.FunctionValue && PlainClasses.UnusedStaticMembers.Contains(node.symbol)) return false;
            int owner = EnclosingFunction(id);
            int symbol = N(owner).symbol;
            if (PlainClasses.UnusedStaticMembers.Contains(symbol)) return false;
            if (provisionalEdges == null) return true;
            if (node.kind == NodeKind.FunctionValue && provisionalEdges[id] == 1 &&
                provisionalUnusedGetters.Contains(node.symbol)) return false;
            if (!provisionalUnusedGetters.Contains(symbol)) return true;
            for (int current = id; current != owner; current = Parent(current))
                if (provisionalEdges[current] != 1) return true;
            return false;
        }

        bool ReturnedValues(int owner, out int[] expressions)
        {
            expressions = [];
            if (!MlirPlainClasses.AlwaysReturnsOrThrows(N(owner).left, c)) return false;

            var resultExpressions = new List<int>();
            foreach (int site in returns[owner])
            {
                var statement = N(site);
                if (statement.left == 0) return false;
                for (int ancestor = Parent(site); ancestor != owner; ancestor = Parent(ancestor))
                    if (N(ancestor).kind == NodeKind.Try) return false;
                resultExpressions.Add(statement.left);
            }
            expressions = resultExpressions.ToArray();
            return true;
        }

        bool BindReturn(int id)
        {
            int owner = EnclosingFunction(id);
            if (owner == 0) return false;
            var function = N(owner);
            if (!functionResults.Add(function.symbol)) return true;
            if (PlainClasses.RecordResults.ContainsKey(function.symbol) || !ReturnedValues(owner, out var expressions)) return false;
            foreach (int expression in expressions)
            {
                requiredValues.Add(expression);
                regexFlow.Add((expression, owner));
            }
            if (PlainClasses.StaticGettersNeedingReturnTypes.Contains(function.symbol))
            {
                foreach (int read in staticGetterSites[function.symbol]) AddCall(read);
                return true;
            }
            if (PlainClasses.ClosureMethods.ContainsKey(function.symbol))
            {
                foreach (int call in closureCalls[function.symbol]) AddCall(call);
                return true;
            }
            if (returnedClosures.TryGetValue(function.symbol, out var closure))
            {
                foreach (int call in closure.Calls) AddCall(call);
                if (storedClosureSites.TryGetValue(function.symbol, out var sites))
                    foreach (int call in sites) AddCall(call);
                return true;
            }
            if (callbackTargets.Contains(function.symbol))
            {
                if (callbackTargets[function.symbol].Count() != 1) return false;
                var group = callbackTargets[function.symbol].Single();
                selectedCallbacks.Add(group);
                foreach (int call in group.Calls) AddCall(call);
                return true;
            }
            if (recordCallbackCalls.TryGetValue(function.symbol, out var recordCalls))
            {
                foreach (int call in recordCalls) AddCall(call);
                return true;
            }
            int initializer = Parent(owner);
            int property = Parent(initializer);
            if (N(initializer) is { kind: NodeKind.FunctionValue } method && method.left == owner &&
                N(property) is { kind: NodeKind.Property } member && member.left == initializer &&
                N(Parent(property)).kind == NodeKind.Object)
            {
                if (!AddRecordLiteral(Parent(property)) || !recordMethods.Contains(function.symbol)) return false;
                if (recordMethodSites.TryGetValue(function.symbol, out var sites))
                    foreach (int call in sites) pending.Enqueue(call);
                return true;
            }
            if (!RootFunctions.ContainsKey(function.symbol) && !ModuleArrowBindings.ContainsKey(function.symbol) ||
                !ClosedCalls(function, out var calls)) return false;
            foreach (int call in calls) AddCall(call);
            return true;

            void AddCall(int call)
            {
                if (!LiveSyntax(call)) return;
                regexFlow.Add((owner, call));
                pending.Enqueue(call);
            }
        }

        bool BindRecordReturn(int id, MlirPlainClasses.Field[] layout)
        {
            int owner = EnclosingFunction(id);
            if (owner == 0) return false;
            int symbol = N(owner).symbol;
            if (recordResults.TryGetValue(symbol, out var existing)) return SameFields(existing, layout);
            bool hasStaticGetterSites = staticGetterSites.Contains(symbol);
            bool returnedValues = ReturnedValues(owner, out var expressions);
            if ((!directCallsByFunction.TryGetValue(symbol, out var sites) && !hasStaticGetterSites) || declarations.Contains(symbol) ||
                (PlainClasses.RecordResults.TryGetValue(symbol, out var classLayout) && !SameFields(classLayout, layout)) ||
                !returnedValues) return false;
            recordResults.Add(symbol, layout);
            foreach (int expression in expressions)
            {
                requiredRecords.Add((expression, layout));
                if (N(expression).kind == NodeKind.Object && !AddRecordLiteral(expression)) return false;
            }
            return (sites ?? staticGetterSites[symbol]).All(call => QueueRecord(call, layout));
        }

        bool AddRecordLiteral(int id)
        {
            // Plan the whole enclosing literal so sibling fields retain their
            // original initialization order and share one object allocation.
            while (N(Parent(id)) is { kind: NodeKind.Property } field && field.left == id &&
                N(Parent(Parent(id))).kind == NodeKind.Object) id = Parent(Parent(id));
            if (recordLiterals.ContainsKey(id)) return true;
            var literals = new Dictionary<int, MlirPlainClasses.Field[]>();
            var initializers = new Dictionary<int, MlirPlainClasses.LiteralInitializer[]>();
            var visiting = new HashSet<int>();
            if (DescribeRecord(id, 16) == null) return false;
            foreach (var (literal, layout) in literals)
                if (!recordLiterals.ContainsKey(literal) &&
                    (!AddLiteralFields(literal, layout, initializers) || !QueueRecord(literal, layout))) return false;
            return true;

            MlirPlainClasses.Field[] DescribeRecord(int value, int budget)
            {
                if (budget == 0 || value == 0 || incoming[value] != 1) return null;
                if (recordValues.TryGetValue(value, out var existing) ||
                    recordLiterals.TryGetValue(value, out existing) || literals.TryGetValue(value, out existing))
                    return existing;
                if (!visiting.Add(value)) return null;
                try
                {
                    var node = N(value);
                    if (node.kind == NodeKind.Object)
                    {
                        var layout = MlirPlainClasses.LiteralFields(value, c, allowNested: true, budget: budget,
                            leafStorage: RegexLeaf, literalMethod: LiteralMethod, storedClosure: storedClosures.GetValueOrDefault,
                            recordReference: DescribeRecord, initializers: initializers,
                            describeField: (holder, property) => DescribeVariant(holder, property, budget - 1));
                        if (layout != null) literals.Add(value, layout);
                        return layout;
                    }
                    if (node.kind == NodeKind.Name && declarations[node.symbol].Count() == 1)
                    {
                        var binding = declarations[node.symbol].Single().Value;
                        if (!binding.IsVar && !binding.IsParameter &&
                            binding.Source is { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 })
                            return DescribeRecord(binding.Source.left, budget - 1);
                    }
                    if (PreservesRecord(node)) return DescribeRecord(node.left, budget - 1);
                    if (node is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                        DescribeRecord(node.left, budget - 1)?.FirstOrDefault(field => field.Name == node.name)
                            is { Alternative: null } member)
                        return member.Nested;
                    return null;
                }
                finally { visiting.Remove(value); }
            }

            MlirPlainClasses.Field DescribeVariant(int holder, int property, int budget)
            {
                int declaration = Parent(holder);
                var binding = N(declaration);
                if (budget <= 0 || binding is not { kind: NodeKind.Variable, constant: true, fourth: 0 } ||
                    binding.left != holder || !Declarations.TryGetValue(declaration, out var lexical) ||
                    lexical is not { Scope: > 0, IsParameter: false, IsVar: false } ||
                    declarations[binding.symbol].Count() != 1 || Captured.Contains(binding.symbol) ||
                    List(N(holder).children).Any(child => N(child).kind == NodeKind.Spread)) return null;
                var propertyNode = N(property);
                if (N(propertyNode.left).kind is not (NodeKind.Object or NodeKind.Name or NodeKind.Property or
                    NodeKind.Conditional or NodeKind.Assert)) return null;
                var producers = new List<int> { propertyNode.left };
                if (!CollectVariantProducers(binding.symbol, propertyNode.name, producers)) return null;
                if (producers.Count == 1 && N(producers[0]).kind != NodeKind.Conditional) return null;

                var layouts = new List<MlirPlainClasses.Field[]>();
                var inputs = new Dictionary<int, MlirPlainClasses.Field[]>();
                foreach (int producer in producers)
                foreach (int source in VariantArms(producer))
                {
                    var layout = DescribeRecord(source, budget);
                    if (layout == null || !PresentVariantSource(source, budget)) return null;
                    if (!layouts.Any(previous => MlirPlainClasses.SameFieldLayout(previous, layout)))
                        layouts.Add(layout);
                    inputs.TryAdd(source, layout);
                }
                if (layouts.Count < 2) return null;
                foreach (var (source, layout) in inputs) variantInputLayouts.TryAdd(source, layout);
                var members = List(N(holder).children).Select(id => N(id).name).ToArray();
                MlirPlainClasses.Field alternatives = null;
                for (int index = layouts.Count - 1; index > 0; index--)
                {
                    string label = $"__tsnet_variant_{propertyNode.name}_{index}";
                    while (members.Any(name => name != 0 && is_text(name, label, c))) label += "_";
                    if (!variantNames.TryGetValue(label, out int alternate))
                    {
                        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(label);
                        int start = c.source.length();
                        c.source.append(bytes);
                        variantNames.Add(label, alternate = source_text(start, bytes.Length, c));
                    }
                    alternatives = new(alternate, 0, null, layouts[index], Alternative: alternatives);
                }
                return new(propertyNode.name, propertyNode.left, null, layouts[0], Alternative: alternatives);
            }

            bool PresentVariantSource(int id, int budget)
            {
                if (budget <= 0 || id == 0) return false;
                var value = N(id);
                if (value.kind == NodeKind.Object) return true;
                if (value.kind == NodeKind.Name && declarations[value.symbol].Count() == 1 &&
                    declarations[value.symbol].Single().Value is { IsParameter: false, IsVar: false,
                        Source: { kind: NodeKind.Variable, constant: true, left: not 0 } declaration })
                    return PresentVariantSource(declaration.left, budget - 1);
                if (PreservesRecord(value)) return PresentVariantSource(value.left, budget - 1);
                return value is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    DescribeRecord(value.left, budget - 1)?.FirstOrDefault(field => field.Name == value.name)
                        is { Nested: not null, Alternative: null, Optional: false, OwnKeyFlag: 0 } &&
                    PresentVariantSource(value.left, budget - 1);
            }
        }

        bool CollectVariantProducers(int symbol, int field, List<int> producers)
        {
            var visited = new HashSet<int>();
            var work = new Queue<int>();
            work.Enqueue(symbol);
            while (work.TryDequeue(out int current))
            {
                if (!visited.Add(current)) continue;
                if (declarations[current].Count() != 1 || Captured.Contains(current)) return false;
                var (declaration, binding) = declarations[current].Single();
                if (binding is not { IsVar: false, Scope: > 0 } ||
                    !binding.IsParameter && !binding.Source.constant) return false;
                int function = EnclosingFunction(declaration);
                foreach (int read in names[current])
                {
                    int access = Parent(read);
                    var use = N(access);
                    if (incoming[read] != 1 || incoming[access] != 1 || EnclosingFunction(read) != function ||
                        !binding.IsParameter && !BindingPrecedes(declaration, read, incoming, c)) return false;
                    if (use is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } && use.left == read)
                    {
                        var assignment = N(Parent(access));
                        if (use.name == field && assignment.left == access && OrdinaryRecordAssignment(assignment))
                            producers.Add(assignment.right);
                    }
                    else if (use is { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } &&
                        use.left == read && Declarations.TryGetValue(access, out var alias) &&
                        alias is { IsParameter: false, IsVar: false })
                        work.Enqueue(use.symbol);
                    else if (use.kind == NodeKind.Call && use.left != read &&
                        ClosedParameter(access, read, out int parameter, out _) &&
                        declarations[parameter].Count() == 1 && declarations[parameter].Single().Value.IsParameter)
                        work.Enqueue(parameter);
                    else if (use.right == read && PlainClasses.ProposedRegexRecordStores.ContainsKey(access) &&
                        MlirPlainClasses.IsDiscardedExpression(access, c, this, incoming)) continue;
                    else return false;
                }
            }
            return true;
        }

        IEnumerable<int> VariantArms(int syntax)
        {
            var value = N(syntax);
            return value is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 }
                ? [value.right, value.third] : [syntax];
        }

        bool RequireVariantInput(int syntax, MlirPlainClasses.Field field)
        {
            var slots = MlirPlainClasses.RecordVariantSlots(field).ToArray();
            foreach (int input in VariantArms(syntax))
            {
                if (!variantInputLayouts.TryGetValue(input, out var layout)) return false;
                int slot = Array.FindIndex(slots, item => MlirPlainClasses.SameFieldLayout(item.Nested, layout));
                if (slot < 0 || !variantInputs.TryAdd(input, slot) && variantInputs[input] != slot) return false;
                requiredRecords.Add((input, slots[slot].Nested));
            }
            if (N(syntax).kind == NodeKind.Conditional)
            {
                variantConditionalStores.Add(syntax);
                pendingRecordChoices.Remove(syntax);
            }
            return true;
        }

        bool PreservesRecord(Node node) =>
            node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } &&
            get_type(node.type, c).kind is TypeKind.Any or TypeKind.Unknown or TypeKind.Shape or TypeKind.RegExp;

        int LiteralMethod(int initializer)
        {
            var value = N(initializer);
            if (value is not { kind: NodeKind.FunctionValue, left: not 0, right: 0, third: 0, fourth: 0,
                children: 0, constant: false } || incoming[initializer] != 1 || names.Contains(value.symbol) ||
                functionValues[value.symbol].Count() != 1 || Captured.Contains(value.symbol) ||
                declarations.Contains(value.symbol) || PlainClasses.Methods.Contains(value.symbol) ||
                get_symbol(value.symbol, c).function != value.left || Parent(value.left) != initializer) return 0;
            var method = N(value.left);
            return method is { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                internal_continuation: false } && List(method.children).All(id => OrdinaryForwardingParameter(N(id)))
                ? method.symbol : 0;
        }

        string RegexLeaf(int id)
        {
            var leaf = N(id);
            if (TypedString(id)) return "!tsnet.optional_string";
            if (Constructor(id) || RegExpConstructionOrigin(id, c, declarations, PlainClasses.Reads,
                    PlainClasses.RecordLiterals, PlainClasses.RecordInitializers, staticReads: StaticRecordReads,
                    staticWrites: StaticRecordWrites) != 0)
                return RegExpStorage;
            int call = id;
            if (leaf.kind == NodeKind.Name && declarations[leaf.symbol].Count() == 1)
            {
                var (declaration, binding) = declarations[leaf.symbol].Single();
                if (binding is { IsVar: false, IsParameter: false, Source: { kind: NodeKind.Variable,
                        constant: true, left: not 0, right: 0, third: 0, fourth: 0 } } &&
                    (binding.Scope == 0 ? ModuleBindingPrecedes(declaration, id, incoming, c) :
                        BindingPrecedes(declaration, id, incoming, c)))
                    call = binding.Source.left;
            }
            if (N(call) is { kind: NodeKind.Call, type: not 0 } invocation &&
                get_type(invocation.type, c).kind == TypeKind.RegExp)
            {
                bool closed = PlainClasses.Calls.ContainsKey(call);
                if (!closed && N(invocation.left) is { kind: NodeKind.Name } callee)
                    closed = ModuleArrows.TryGetValue(callee.symbol, out var arrow) && arrow.Calls.Contains(call) ||
                        RootFunctions.TryGetValue(callee.symbol, out var root) &&
                        ClosedCalls(root, out var sites) && sites.Contains(call);
                // This proposes field storage. requiredValues and regexFlow must
                // still prove the entire call and every return before publication.
                if (closed) return RegExpStorage;
            }
            if (leaf.kind == NodeKind.FunctionValue) return null;
            return leaf.type != 0 &&
                get_type(leaf.type, c).kind is TypeKind.Any or TypeKind.Unknown or TypeKind.Shape or TypeKind.RegExp
                ? "!tsnet.value" : null;
        }

        bool AddLiteralFields(int id, MlirPlainClasses.Field[] layout,
            Dictionary<int, MlirPlainClasses.LiteralInitializer[]> initializers)
        {
            if (incoming[id] != 1 || !recordLiterals.TryAdd(id, layout)) return false;
            if (initializers.TryGetValue(id, out var ordered))
            {
                recordInitializers.Add(id, ordered);
                foreach (var step in ordered)
                {
                    if (step.SpreadSource != 0) requiredRecords.Add((step.SpreadSource, step.SpreadFields));
                    else if (!AddField(step.Field)) return false;
                }
            }
            else
                foreach (var field in layout)
                    if (!AddField(field)) return false;
            return true;

            bool AddField(MlirPlainClasses.Field field)
            {
                if (field.Alternative != null) return RequireVariantInput(field.Initializer, field);
                if (field.Nested != null && N(field.Initializer).kind == NodeKind.Object)
                    return AddLiteralFields(field.Initializer, field.Nested, initializers);
                else if (field.Nested != null) requiredRecords.Add((field.Initializer, field.Nested));
                else if (field.MethodSymbol != 0) recordMethods.Add(field.MethodSymbol);
                else if (field.Storage == RegExpStorage)
                {
                    requiredValues.Add(field.Initializer);
                    needsPresent.Add(field.Initializer);
                }
                return true;
            }
        }

        bool QueueRecord(int id, MlirPlainClasses.Field[] layout)
        {
            if (!recordValues.TryAdd(id, layout)) return MlirPlainClasses.SameFieldLayout(recordValues[id], layout);
            recordWork.Enqueue(id);
            return true;
        }

        bool BindRecord(int symbol, MlirPlainClasses.Field[] layout)
        {
            if (declarations[symbol].Count() != 1 || bindings.Contains(symbol) || unionParameters.Contains(symbol) || arrayBindings.Contains(symbol) || PlainClasses.Instances.ContainsKey(symbol) ||
                PlainClasses.LocalInstances.ContainsKey(symbol)) return false;
            var (declaration, binding) = declarations[symbol].Single();
            if (binding.Scope == 0 ? !module.Contains(declaration) : Captured.Contains(symbol)) return false;
            if (!recordBindings.TryAdd(symbol, layout)) return MlirPlainClasses.SameFieldLayout(recordBindings[symbol], layout);
            foreach (int read in names[symbol])
            {
                recordFlow.Add((declaration, read));
                if (!QueueRecord(read, layout)) return false;
            }
            return true;
        }

        bool UseRecord(int id, MlirPlainClasses.Field[] layout)
        {
            if (incoming[id] != 1) return false;
            int parent = Parent(id);
            var consumer = N(parent);
            if (consumer.kind is NodeKind.Property or NodeKind.Spread && consumer.left == id &&
                N(Parent(parent)).kind == NodeKind.Object)
                return AddRecordLiteral(Parent(parent));
            if (consumer.kind == NodeKind.Expression && consumer.left == id || BooleanUse(id, uniquePath: true))
            {
                nullableRecordUses.Add(id);
                return true;
            }
            if (consumer.left == id && PreservesRecord(consumer))
            {
                recordAssertions.Add(parent);
                nullableRecordUses.Add(id);
                recordFlow.Add((id, parent));
                return QueueRecord(parent, layout);
            }
            if (consumer.kind == NodeKind.Return && consumer.left == id) return BindRecordReturn(parent, layout);
            if (consumer.kind == NodeKind.Conditional && (consumer.right == id || consumer.third == id))
            {
                if (variantConditionalStores.Contains(parent)) return true;
                int other = consumer.right == id ? consumer.third : consumer.right;
                if (N(other).kind == NodeKind.Object && !AddRecordLiteral(other)) return false;
                if (!recordValues.TryGetValue(consumer.right, out var first) ||
                    !recordValues.TryGetValue(consumer.third, out var second))
                {
                    pendingRecordChoices.Add(parent);
                    return true;
                }
                pendingRecordChoices.Remove(parent);
                if (MlirPlainClasses.SameFieldLayout(first, second))
                {
                    nullableRecordUses.Add(consumer.right);
                    nullableRecordUses.Add(consumer.third);
                    recordFlow.Add((id, parent));
                    return QueueRecord(parent, first);
                }
                var use = N(Parent(parent));
                int holder = Parent(Parent(parent));
                if (use.kind == NodeKind.Property && use.left == parent && N(holder).kind == NodeKind.Object)
                    return AddRecordLiteral(holder) && variantConditionalStores.Contains(parent);
                if (use.right == parent && OrdinaryRecordAssignment(use))
                {
                    // The receiver audit may still need to register this store.
                    pendingRecordChoices.Add(parent);
                    return true;
                }
                return BindRecordChoice(parent, first, second);
            }
            if (consumer.right == id && OrdinaryRecordAssignment(consumer))
            {
                if (PlainClasses.ProposedRegexRecordStores.TryGetValue(parent, out var target) &&
                    layout.Any(NeedsRegexRecordStore))
                {
                    if (!MlirPlainClasses.IsDiscardedExpression(parent, c, this, incoming) ||
                        !regexRecordStores.TryAdd(parent, layout)) return false;
                    foreach (int root in PlainClasses.ProposedRegexRecordReads[target].Where(LiveSyntax))
                    {
                        if (!regexRecordRootStores.TryAdd(root, parent) || !QueueRecord(root, layout)) return false;
                    }
                    return true;
                }
                recordAssignments.Add(parent);
                return QueueRecord(parent, layout);
            }
            if (consumer is { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } &&
                consumer.left == id && Declarations.TryGetValue(parent, out var declaration) &&
                !declaration.IsVar && !declaration.IsParameter)
            {
                nullableRecordUses.Add(id);
                recordFlow.Add((id, parent));
                return BindRecord(consumer.symbol, layout);
            }
            if (consumer.kind == NodeKind.Call && consumer.left != id)
            {
                nullableRecordUses.Add(id);
                return BindArgument(parent, id, layout);
            }
            // The class pass already checked both constructor inputs and all
            // subsequent field uses. Keep the fallback's original object.
            if (consumer.right == id && PlainClasses.IsProvenOptionFallback(id) &&
                N(Parent(parent)) is { kind: NodeKind.Assign } store && store.right == parent &&
                PlainClasses.Writes.GetValueOrDefault(Parent(parent))?.Nested is {} destination)
                return MlirPlainClasses.CompatiblePayloadCopy(layout, destination);
            if (consumer is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                consumer.left != id || incoming[parent] != 1 ||
                layout.FirstOrDefault(field => field.Name == consumer.name) is not { } field) return false;
            nullableRecordUses.Add(id);
            return UseRecordProperty(parent, field);
        }

        bool BindRecordChoice(int conditional, MlirPlainClasses.Field[] first, MlirPlainClasses.Field[] second)
        {
            int declarationId = Parent(conditional);
            var declaration = N(declarationId);
            if (incoming[conditional] != 1 || N(conditional) is not
                { left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 } || declaration is not
                { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } ||
                declaration.left != conditional || !Declarations.TryGetValue(declarationId, out var binding) ||
                binding is not { IsVar: false, IsParameter: false, Scope: > 0 } ||
                declarations[declaration.symbol].Count() != 1 || Captured.Contains(declaration.symbol) ||
                BindingAlreadyTyped(declaration.symbol) || recordBindings.ContainsKey(declaration.symbol)) return false;
            int function = EnclosingFunction(declarationId);
            if (function == 0 || N(function) is not { right: 0, internal_continuation: false }) return false;
            if (!localRecordChoices.TryAdd(declaration.symbol, new(first, second))) return true;

            foreach (int read in names[declaration.symbol])
            {
                int property = Parent(read);
                var member = N(property);
                if (incoming[read] != 1 || incoming[property] != 1 || EnclosingFunction(read) != function ||
                    !BindingPrecedes(declarationId, read, incoming, c) ||
                    member is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                    member.left != read || !MlirPlainClasses.ReadOnlyUse(property, c, Parents, stopAtOuterProperty: true))
                    return false;
                var left = first.FirstOrDefault(field => field.Name == member.name);
                var right = second.FirstOrDefault(field => field.Name == member.name);
                if (left == null || right == null || left.MethodSymbol != 0 || left.StoredClosure != 0 ||
                    left.Optional || right.Optional || left.OwnKeyFlag != 0 || right.OwnKeyFlag != 0 ||
                    !MlirPlainClasses.CompatiblePayloadCopy([left], [right]) ||
                    !recordChoiceReads.TryAdd(property, new(declaration.symbol, left, right)) ||
                    !UseRecordProperty(property, left)) return false;
            }
            return true;
        }

        bool UseRecordProperty(int property, MlirPlainClasses.Field field)
        {
            int write = Parent(property);
            var assignment = N(write);
            if (field.Alternative != null)
            {
                if (assignment.left == property && OrdinaryRecordAssignment(assignment))
                    return incoming[write] == 1 && MlirPlainClasses.IsDiscardedExpression(write, c, this, incoming) &&
                        !PlainClasses.Writes.ContainsKey(write) &&
                        RequireVariantInput(assignment.right, field) && recordWrites.TryAdd(write, field);
                if (assignment is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                    assignment.left != property || incoming[write] != 1 ||
                    !MlirPlainClasses.ReadOnlyUse(write, c, Parents, stopAtOuterProperty: true)) return false;
                var members = MlirPlainClasses.RecordVariantSlots(field)
                    .Select(slot => slot.Nested.FirstOrDefault(item => item.Name == assignment.name)).ToArray();
                if (members.Any(member => member?.Storage == RegExpStorage) &&
                    members.Any(member => member?.Nested != null) &&
                    members.All(member => member is { Optional: false, OwnKeyFlag: 0, MethodSymbol: 0, StoredClosure: 0,
                        Alternative: null } && (member.Storage == RegExpStorage || member.Nested != null)))
                {
                    var plan = new MlirPlainClasses.RecordVariantRead(field, members);
                    var consumer = N(Parent(write));
                    if (consumer is { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } &&
                        consumer.left == write)
                    {
                        guardedReads.Add(write, plan);
                        pending.Enqueue(write);
                        return true;
                    }
                    return UseVariantRegExpCall(write, plan);
                }
                var first = members[0];
                return members.All(member => member is { Optional: false, MethodSymbol: 0, OwnKeyFlag: 0, StoredClosure: 0 } &&
                        MlirPlainClasses.CompatiblePayloadCopy([first], [member])) &&
                    variantReads.TryAdd(write, new(field, members)) && UseRecordProperty(write, first);
            }
            if (assignment.left == property && OrdinaryRecordAssignment(assignment))
            {
                if (field.Nested == null || incoming[write] != 1 || PlainClasses.Writes.ContainsKey(write) ||
                    !recordWrites.TryAdd(write, field)) return false;
                requiredRecords.Add((assignment.right, field.Nested));
                return N(assignment.right).kind != NodeKind.Object || AddRecordLiteral(assignment.right);
            }
            if (field.MethodSymbol != 0) return UseRecordMethod(property, field.MethodSymbol);
            if (!recordReads.TryAdd(property, field)) return false;
            if (field.StoredClosure != 0) return UseStoredClosure(property, field.StoredClosure);
            if (field.Nested != null) return QueueRecord(property, field.Nested);
            if (field.Storage != RegExpStorage) return MlirPlainClasses.ReadOnlyUse(property, c, Parents);
            pending.Enqueue(property);
            return true;
        }

        // The early proof owns forwarded regexes. A fresh regex can still use
        // the normal class initializer proof without depending on record flow.
        bool NeedsRegexRecordStore(MlirPlainClasses.Field field) =>
            field.Alternative != null || field.StoredClosure != 0 || field.MethodSymbol != 0 ||
            field.Storage == RegExpStorage && !Constructor(field.Initializer) ||
            field.Nested?.Any(NeedsRegexRecordStore) == true;

        bool NullExec(MlirPlainClasses.Field[] fields)
        {
            if (fields?.SingleOrDefault(field => is_text(field.Name, "exec", c)) is not
                { MethodSymbol: not 0, Optional: false, OwnKeyFlag: 0 } exec) return false;
            var function = N(get_symbol(exec.MethodSymbol, c).function);
            return function is { children: 0, right: 0, fourth: 0, internal_continuation: false } &&
                N(MlirPlainClasses.SoleReturn(function, c)) is { kind: NodeKind.Null, left: 0 };
        }

        bool UseVariantRegExpCall(int receiver, MlirPlainClasses.RecordVariantRead plan)
        {
            int methodId = Parent(receiver);
            var method = N(methodId);
            if (method is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                method.left != receiver || incoming[methodId] != 1)
                return false;
            bool exec = is_text(method.name, "exec", c);
            if (!exec && !is_text(method.name, "test", c)) return false;
            foreach (var member in plan.Members)
            {
                if (member.Storage == RegExpStorage) continue;
                // A custom test must retain ordinary object dispatch. The
                // typed verifier also excludes prototype changes.
                if (exec ? !NullExec(member.Nested) : member.Nested.Any(field => field.Name == method.name))
                    return false;
            }
            int id = Parent(methodId);
            var call = N(id);
            return call is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: not 0 } &&
                call.left == methodId && incoming[id] == 1 && N(call.children).next == 0 &&
                (Scalar(call.children, TypeKind.String) || RequireMatchCapture(call.children)) &&
                variantCalls.TryAdd(id, (plan, exec));
        }

        int[] ProveGuardedRegExpRead(int read, MlirPlainClasses.RecordVariantRead closing,
            Dictionary<int, RegExpMatchMember> matchReads)
        {
            int closingHolder = VariantHolder(read);
            foreach (var (call, (opening, exec)) in variantCalls)
            {
                if (!exec || !ReferenceEquals(opening.Slot, closing.Slot) ||
                    !SameHolder(VariantHolder(N(N(call).left).left), closingHolder)) continue;
                var slots = Enumerable.Range(0, opening.Members.Length)
                    .Where(slot => opening.Members[slot].Storage == RegExpStorage).ToArray();
                if (slots.Length == 0 || slots.Any(slot => closing.Members[slot].Storage != RegExpStorage))
                    continue;
                int declaration = Parent(call);
                var binding = N(declaration);
                if (binding is not { kind: NodeKind.Variable, symbol: not 0 } || binding.left != call ||
                    !Stable(N(call).children)) continue;
                foreach (int guard in List(binding.next))
                {
                    var branch = N(guard);
                    if (branch is not { kind: NodeKind.If, left: not 0, right: not 0, third: 0 } ||
                        !OnMissing(branch.left, binding.symbol) ||
                        !MlirPlainClasses.AlwaysReturnsOrThrows(branch.right, c) ||
                        !StableInterval(declaration, guard) || !StableInterval(guard, Parent(read))) continue;
                    if (names[binding.symbol].All(use => MlirPlainClasses.ReadOnlyUse(use, c, Parents,
                        stopAtOuterProperty: true) || BindingPrecedes(guard, use, incoming, c)))
                        return slots;
                }
            }
            return null;

            int VariantHolder(int member) => N(N(member).left).left;

            bool SameHolder(int first, int second)
            {
                var left = N(first);
                var right = N(second);
                if (left.kind == NodeKind.Name && right.kind == NodeKind.Name)
                    return left.symbol == right.symbol && recordBindings.ContainsKey(left.symbol) &&
                        declarations[left.symbol].Count() == 1 && declarations[left.symbol].Single().Value.Source.constant;
                if (!regexRecordRootStores.ContainsKey(first) || !regexRecordRootStores.ContainsKey(second) ||
                    left.kind != NodeKind.Property || right.kind != NodeKind.Property || left.name != right.name)
                    return false;
                var leftThis = N(left.left);
                var rightThis = N(right.left);
                return leftThis is { kind: NodeKind.ResolveThis, constant: false } &&
                    rightThis is { kind: NodeKind.ResolveThis, constant: false } &&
                    N(leftThis.left) is { kind: NodeKind.Name, symbol: not 0 } receiver &&
                    N(rightThis.left) is { kind: NodeKind.Name } other && receiver.symbol == other.symbol;
            }

            bool OnMissing(int condition, int symbol)
            {
                var node = N(condition);
                if (node.kind == NodeKind.Unary && Op(node, "!")) return IsBinding(node.left);
                return node.kind == NodeKind.Binary && Op(node, "===") &&
                    (IsBinding(node.left) && N(node.right).kind == NodeKind.Null ||
                        IsBinding(node.right) && N(node.left).kind == NodeKind.Null);

                bool IsBinding(int id) => N(id) is { kind: NodeKind.Name } name && name.symbol == symbol;
            }

            bool StableInterval(int start, int end)
            {
                if (!BindingPrecedes(start, end, incoming, c)) return false;
                // Check the path into nested blocks one prefix at a time.
                int block = Parent(start);
                while (Parent(end) != block)
                {
                    int parent = Parent(end);
                    var syntax = N(parent);
                    if (syntax.kind == NodeKind.Block)
                    {
                        if (!StablePrefix(syntax.children, end)) return false;
                    }
                    else if (syntax.kind != NodeKind.If || (end != syntax.right && end != syntax.third) ||
                        !Stable(syntax.left))
                        return false;
                    end = parent;
                }
                return StablePrefix(N(start).next, end);
            }

            bool StablePrefix(int first, int end)
            {
                for (int id = first; id != 0; id = N(id).next)
                {
                    if (id == end) return true;
                    if (!Stable(id)) return false;
                }
                return false;
            }

            bool Stable(int id)
            {
                if (id == 0) return true;
                var node = N(id);
                switch (node.kind)
                {
                    case NodeKind.Name: case NodeKind.Number: case NodeKind.String:
                    case NodeKind.Boolean: case NodeKind.Null: case NodeKind.Undefined:
                    case NodeKind.ResolveThis: case NodeKind.Variable: case NodeKind.Assert:
                    case NodeKind.Unary when Op(node, "!") || Op(node, "typeof") || Op(node, "void"):
                    case NodeKind.Conditional:
                    case NodeKind.Array: case NodeKind.Block: case NodeKind.If:
                        return Stable(node.left) && Stable(node.right) && Stable(node.third) &&
                            Stable(node.fourth) && List(node.children).All(Stable);
                    case NodeKind.Binary:
                        return (Op(node, "||") || Op(node, "&&") || Op(node, "??") ||
                            Op(node, "===") || Op(node, "!==") ||
                            NumericExpression(node.left) && NumericExpression(node.right)) &&
                            Stable(node.left) && Stable(node.right);
                    case NodeKind.Spread:
                        return matchReads.TryGetValue(node.left, out var capture) &&
                            capture is RegExpMatchMember.Capture or RegExpMatchMember.OptionalCapture or
                                RegExpMatchMember.Input && Stable(node.left);
                    case NodeKind.Index:
                        return matchReads.ContainsKey(id) && Stable(node.left) && Stable(node.right);
                    case NodeKind.Property:
                        if (variantReads.ContainsKey(id)) return Stable(VariantHolder(id));
                        return (recordReads.ContainsKey(id) || regexRecordRootStores.ContainsKey(id) ||
                            matchReads.ContainsKey(id) || reads.ContainsKey(id) ||
                            is_text(node.name, "length", c) &&
                                (N(node.left).kind == NodeKind.Array || StringArgument(node.left))) && Stable(node.left);
                    case NodeKind.Call:
                        int receiver = N(node.left).left;
                        if (variantCalls.ContainsKey(id)) receiver = VariantHolder(receiver);
                        else if (!execs.Contains(id) && !tests.Contains(id) && !stringMatches.Contains(id) &&
                            !globalMatches.Contains(id)) return false;
                        return Stable(receiver) && List(node.children).All(Stable);
                    default:
                        return false;
                }
            }

            bool NumericExpression(int id) => id != 0 && N(id).type != 0 && get_type(N(id).type, c).kind == TypeKind.Number;
        }

        bool OrdinaryRecordAssignment(Node node) =>
            node is { kind: NodeKind.Assign, right: not 0, third: 0, fourth: 0, children: 0 } && Op(node, "=") &&
            N(node.left) is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 };

        bool UseStoredClosure(int property, int method)
        {
            int invocation = Parent(property);
            var call = N(invocation);
            if (incoming[invocation] != 1 || call is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } ||
                call.left != property || PlainClasses.Calls.ContainsKey(invocation)) return false;
            var function = returnedClosures[method].Function;
            var arguments = List(call.children).ToArray();
            if (arguments.Length != List(function.children).Count() ||
                arguments.Any(id => N(id).kind == NodeKind.Spread)) return false;
            if (!storedClosureSites.TryGetValue(method, out var sites)) storedClosureSites.Add(method, sites = []);
            sites.Add(invocation);
            if (functionResults.Contains(method))
            {
                regexFlow.Add((get_symbol(method, c).function, invocation));
                pending.Enqueue(invocation);
            }
            return true;
        }

        bool UseRecordMethod(int property, int method)
        {
            int invocation = Parent(property);
            var call = N(invocation);
            if (incoming[invocation] != 1 || call is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } ||
                call.left != property || PlainClasses.Calls.ContainsKey(invocation)) return false;
            var function = N(get_symbol(method, c).function);
            int parameter = function.fourth == function.children && function.fourth != 0
                ? N(function.fourth).next : function.children;
            foreach (int arg in List(call.children))
            {
                if (N(arg).kind == NodeKind.Spread) return false;
                if (parameter == 0)
                {
                    if (!MlirPlainClasses.CanDiscardSurplusMethodArguments(function, c)) return false;
                    surplusRecordCalls.Add(invocation);
                }
                else parameter = N(parameter).next;
            }
            if (!List(parameter).All(id => N(id).constant) || !recordMethodCalls.TryAdd(invocation, method)) return false;
            if (!recordMethodSites.TryGetValue(method, out var sites)) recordMethodSites.Add(method, sites = []);
            sites.Add(invocation);
            if (functionResults.Contains(method)) pending.Enqueue(invocation);
            return true;
        }

        bool PlanMatches()
        {
            var matchValues = new HashSet<int>();
            var matchBindings = new HashSet<int>();
            var nullChoices = new HashSet<int>();
            var matchFallbacks = new HashSet<int>();
            var assertions = new HashSet<int>();
            var patterns = new HashSet<int>();
            var comparisons = new Dictionary<int, int>();
            var missingCaptures = new Dictionary<int, int>();
            var members = new Dictionary<int, RegExpMatchMember>();
            var stores = new Dictionary<int, int>();
            var assignedLocals = new Dictionary<int, MatchLocalAssignments>();
            var mutableCaptures = new Dictionary<int, HashSet<uint>>();
            var captureWrites = new Dictionary<int, uint>();
            var matchArguments = new Dictionary<int, int>();
            var matchParameters = new Dictionary<int, List<int>>();
            var matchSources = execs.Concat(variantCalls.Where(call => call.Value.Exec).Select(call => call.Key))
                .Concat(stringMatches).ToHashSet();
            var work = new Queue<int>(matchSources);
            while (work.TryDequeue(out int id))
            {
                if (!matchValues.Add(id)) continue;
                if (incoming[id] != 1) return false;
                int parent = Parent(id);
                var use = N(parent);
                if (MatchArmOfNullChoice(parent) == id)
                {
                    nullChoices.Add(parent);
                    work.Enqueue(parent);
                    continue;
                }
                if (use is { kind: NodeKind.Variable, right: 0, third: 0, fourth: 0 } && use.left == id)
                {
                    bool moduleBinding = module.Contains(parent);
                    if (!Declarations.TryGetValue(parent, out var binding) || binding.IsVar || binding.IsParameter ||
                        declarations[use.symbol].Count() != 1 || binding.Scope == 0 && !moduleBinding ||
                        !moduleBinding && Captured.Contains(use.symbol)) return false;
                    if (matchBindings.Add(use.symbol))
                        foreach (int read in names[use.symbol]) work.Enqueue(read);
                    continue;
                }
                if (use.kind == NodeKind.Assign && Op(use, "=") && N(use.left).kind == NodeKind.Name)
                {
                    int symbol = N(use.left).symbol;
                    if (AssignedMatchLocal(symbol) is {} local && local.Writes.Contains(parent) && matchBindings.Add(symbol))
                    {
                        assignedLocals.Add(symbol, local);
                        foreach (int read in local.Reads) work.Enqueue(read);
                    }
                    stores.TryAdd(parent, symbol);
                    work.Enqueue(parent);
                    continue;
                }
                if (use.kind == NodeKind.Assert && use.left == id && use.right == 0 && use.third == 0 && use.fourth == 0)
                {
                    // Scalar assertions are checked conversions, even though
                    // non-null and structural assertions are transparent here.
                    if (get_type(use.type, c).kind is not (TypeKind.Any or TypeKind.Unknown or TypeKind.Shape or TypeKind.Array))
                        return false;
                    assertions.Add(parent);
                    work.Enqueue(parent);
                    continue;
                }
                if (use.kind == NodeKind.Binary && (use.left == id || use.right == id) &&
                    N(use.left == id ? use.right : use.left).kind == NodeKind.Null &&
                    (Op(use, "===") || Op(use, "!==") || Op(use, "==") || Op(use, "!=")))
                {
                    comparisons.Add(parent, id);
                    continue;
                }
                if (BooleanUse(id) || use.kind == NodeKind.Expression && use.left == id) continue;
                if (use.kind == NodeKind.Call && use.left != id && PassMatchArgument(parent, id)) continue;
                if (use is { left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    (use.left == id || use.right == id) && incoming[parent] == 1 &&
                    (use.kind == NodeKind.Nullish || use.kind == NodeKind.Binary && Op(use, "||")))
                {
                    matchFallbacks.Add(parent);
                    work.Enqueue(parent);
                    continue;
                }
                if (use.kind == NodeKind.Destructure && use.left == id)
                {
                    if (!MatchPattern(parent, use)) return false;
                    patterns.Add(parent);
                    continue;
                }
                bool optionalCapture = use is
                    { kind: NodeKind.OptionalChain, constant: false, right: 0, children: not 0 } &&
                    incoming[use.children] == 1 && N(use.children) is
                    { kind: NodeKind.ChainIndex, constant: true, left: 0, right: not 0, third: 0, fourth: 0, children: 0, next: 0 } step &&
                    Scalar(step.right, TypeKind.Number);
                if (use is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    use.left == id && incoming[parent] == 1 && RegExpCaptureIndex(use.right, c) is uint index &&
                    N(id) is { kind: NodeKind.Name, symbol: not 0 } target)
                {
                    int write = Parent(parent);
                    var assignment = N(write);
                    if (assignment is { kind: NodeKind.Assign, right: not 0, third: 0, fourth: 0, children: 0 } &&
                        assignment.left == parent && incoming[write] == 1 && Op(assignment, "="))
                    {
                        if (!mutableCaptures.TryGetValue(target.symbol, out var indices))
                            mutableCaptures.Add(target.symbol, indices = []);
                        indices.Add(index);
                        captureWrites.Add(write, index);
                        continue;
                    }
                }
                if (use.left != id || use.third != 0 || use.fourth != 0 || use.children != 0 && !optionalCapture ||
                    incoming[parent] != 1 || !MlirPlainClasses.ReadOnlyUse(parent, c, Parents)) return false;
                if (optionalCapture || use.kind == NodeKind.Index && use.right != 0 && Scalar(use.right, TypeKind.Number))
                {
                    members.Add(parent, optionalCapture ? RegExpMatchMember.OptionalCapture : RegExpMatchMember.Capture);
                    int comparison = Parent(parent);
                    var test = N(comparison);
                    if (test.kind == NodeKind.Binary && (test.left == parent || test.right == parent) &&
                        (Op(test, "===") || Op(test, "!==")) &&
                        N(test.left == parent ? test.right : test.left) is { kind: NodeKind.Undefined, left: 0 })
                        missingCaptures.Add(comparison, parent);
                }
                else if (use.kind == NodeKind.Property && use.right == 0)
                {
                    if (is_text(use.name, "index", c)) members.Add(parent, RegExpMatchMember.Index);
                    else if (is_text(use.name, "length", c)) members.Add(parent, RegExpMatchMember.Length);
                    else if (is_text(use.name, "input", c)) members.Add(parent, RegExpMatchMember.Input);
                    else return false;
                }
                else return false;
            }
            if (stores.Any(pair => !matchBindings.Contains(pair.Value) || !matchValues.Contains(N(pair.Key).right)) ||
                assignedLocals.Any(entry => entry.Value.Writes.Any(write => stores.GetValueOrDefault(write) != entry.Key)) ||
                matchFallbacks.Any(id => !matchValues.Contains(N(id).left) || !matchValues.Contains(N(id).right)) ||
                matchParameters.Any(parameter => parameter.Value.Any(input =>
                    matchArguments.GetValueOrDefault(input) != parameter.Key || !matchValues.Contains(input))) ||
                mutableCaptures.Keys.Any(matchParameters.ContainsKey) ||
                requiredMatchCaptures.Any(id => !members.TryGetValue(id, out var member) || member != RegExpMatchMember.Capture))
                return false;
            var forwardedCaptures = ForwardedCaptureIndices();
            if (mutableCaptures.Count != 0 && (MayExposeObjectPrototype(c, PlainClasses.ProposedPrototypeMethodReads) ||
                !mutableCaptures.Keys.All(symbol => UseCaptureOverrides(symbol, parameter: false)) ||
                !forwardedCaptures.Keys.All(symbol => UseCaptureOverrides(symbol, parameter: true)))) return false;
            foreach (var (read, plan) in guardedReads)
            {
                var slots = ProveGuardedRegExpRead(read, plan, members);
                if (slots == null) return false;
                guardedSlots.Add(read, slots);
            }
            RegExpMatchBindings.UnionWith(matchBindings);
            NullableRegExpMatchChoices.UnionWith(nullChoices);
            foreach (var (symbol, indices) in mutableCaptures) MutableRegExpCaptures.Add(symbol, indices.Order().ToArray());
            foreach (var (symbol, indices) in forwardedCaptures) ForwardedRegExpCaptures.Add(symbol, indices.Order().ToArray());
            foreach (var (write, index) in captureWrites) RegExpCaptureWrites.Add(write, index);
            RegExpMatchAssertions.UnionWith(assertions);
            RegExpMatchPatterns.UnionWith(patterns);
            foreach (var (id, operand) in comparisons) RegExpNullComparisons.Add(id, operand);
            foreach (var (id, operand) in missingCaptures) RegExpMissingCaptures.Add(id, operand);
            foreach (var (id, member) in members) RegExpMatchReads.Add(id, member);
            return true;

            bool PassMatchArgument(int call, int actual)
            {
                // These helpers have no adapter or indirect caller using the source signature.
                if (N(N(call).left) is not { kind: NodeKind.Name, symbol: not 0 } callee ||
                    !RootFunctions.ContainsKey(callee.symbol) || ModuleArrowBindings.ContainsKey(callee.symbol) ||
                    !ClosedParameter(call, actual, out int formal, out var supplied) ||
                    declarations[formal].Count() != 1 || Captured.Contains(formal)) return false;
                matchArguments.Add(actual, formal);
                if (matchParameters.TryAdd(formal, supplied))
                {
                    if (!matchBindings.Add(formal)) return false;
                    foreach (int read in names[formal]) work.Enqueue(read);
                }
                return true;
            }

            Dictionary<int, HashSet<uint>> ForwardedCaptureIndices()
            {
                var forwarded = new Dictionary<int, HashSet<uint>>();
                if (mutableCaptures.Count == 0 || matchArguments.Count == 0) return forwarded;
                var targets = matchArguments.Where(entry => N(entry.Key).kind == NodeKind.Name)
                    .ToLookup(entry => N(entry.Key).symbol, entry => entry.Value);
                var pending = new Queue<(int Symbol, uint Index)>(mutableCaptures.SelectMany(entry =>
                    entry.Value.Select(index => (entry.Key, index))));
                while (pending.TryDequeue(out var item))
                    foreach (int target in targets[item.Symbol])
                    {
                        if (!forwarded.TryGetValue(target, out var indices)) forwarded.Add(target, indices = []);
                        if (indices.Add(item.Index)) pending.Enqueue((target, item.Index));
                    }
                return forwarded;
            }

            bool UseCaptureOverrides(int symbol, bool parameter)
            {
                if (declarations[symbol].Count() != 1 || !matchBindings.Contains(symbol) || Captured.Contains(symbol) ||
                    declarations[symbol].Single().Value.Scope <= 0) return false;
                // Another reference to the match could observe the original
                // capture. Audit every use before keeping it in a local slot.
                var local = parameter ? null : AssignedMatchLocal(symbol);
                if (!parameter)
                {
                    if (local == null ? !FreshMatch(declarations[symbol].Single().Value.Source.left, 64) :
                        !local.Writes.All(write => FreshMatch(N(write).right, 64))) return false;
                }
                foreach (int read in names[symbol])
                {
                    int parent = Parent(read);
                    var use = N(parent);
                    if (local?.Writes.Contains(parent) == true && use.left == read) continue;
                    if (members.TryGetValue(parent, out var member))
                    {
                        int key = member == RegExpMatchMember.OptionalCapture ? N(use.children).right : use.right;
                        if ((member is RegExpMatchMember.Capture or RegExpMatchMember.OptionalCapture) &&
                            N(key).kind != NodeKind.Number) return false;
                        continue;
                    }
                    int write = Parent(parent);
                    bool captureWrite = captureWrites.ContainsKey(write) && N(write).left == parent;
                    if (captureWrite || matchArguments.ContainsKey(read) || comparisons.ContainsKey(parent) ||
                        BooleanUse(read) || use.kind == NodeKind.Expression && use.left == read) continue;
                    return false;
                }
                return true;
            }

            bool FreshMatch(int expression, int remaining)
            {
                if (remaining == 0 || !matchValues.Contains(expression)) return false;
                if (matchSources.Contains(expression)) return true;
                var value = N(expression);
                if (assertions.Contains(expression)) return FreshMatch(value.left, remaining - 1);
                if (nullChoices.Contains(expression))
                    return FreshMatch(MatchArmOfNullChoice(expression), remaining - 1);
                return matchFallbacks.Contains(expression) &&
                    FreshMatch(value.left, remaining - 1) && FreshMatch(value.right, remaining - 1);
            }

            bool MatchPattern(int patternId, Node pattern)
            {
                if (pattern is not { constant: false, right: 0, third: 0, fourth: 0 } ||
                    incoming[patternId] != 1 || N(Parent(patternId)).kind != NodeKind.Block) return false;
                foreach (int child in List(pattern.children))
                {
                    var binding = N(child);
                    if (incoming[child] != 1) return false;
                    if (binding is { kind: NodeKind.Undefined, constant: true, left: 0 } && Op(binding, "hole"))
                        continue;
                    if (binding is not { kind: NodeKind.Binding, constant: false, symbol: not 0,
                        right: 0, third: 0, fourth: 0, children: 0 } ||
                        !Declarations.TryGetValue(child, out var declaration) ||
                        declaration is not { Scope: > 0, IsParameter: false, IsVar: false } ||
                        declarations[binding.symbol].Count() != 1 || Captured.Contains(binding.symbol) ||
                        !Scalar(child, TypeKind.String) || binding.left != 0 && !Scalar(binding.left, TypeKind.String))
                        return false;
                }
                return true;
            }
        }

        bool BooleanUse(int id, bool uniquePath = false)
        {
            for (int parent = Parent(id); parent != 0; id = parent, parent = Parent(parent))
            {
                var node = N(parent);
                if (node.kind == NodeKind.Binary && (Op(node, "&&") || Op(node, "||")))
                {
                    if (uniquePath && incoming[parent] != 1) return false;
                    continue;
                }
                return node.left == id && (node.kind is NodeKind.If or NodeKind.While or NodeKind.Do or NodeKind.Conditional ||
                    node.kind == NodeKind.Unary && Op(node, "!")) ||
                    node.right == id && node.kind == NodeKind.For;
            }
            return false;
        }
        return true;
    }
}
