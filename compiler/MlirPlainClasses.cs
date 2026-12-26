using System.Text;
using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed class RawStringArrayStorageChoice
    {
        internal bool Selected;
    }

    internal readonly record struct PrototypeMethodComparison(int Class, int Prototype, int InstanceMethod,
        int Receiver, int Name, bool PrototypeFirst);
    readonly Dictionary<int, PrototypeMethodComparison> prototypeMethodCandidates = [];
    readonly HashSet<(int Class, int Name)> classFieldPrototypeMethods = [];
    internal readonly HashSet<int> ProposedPrototypeMethodReads = [];
    internal readonly HashSet<int> ProvedPrototypeMethodReads = [];
    internal readonly Dictionary<int, PrototypeMethodComparison> PrototypeMethodComparisons = [];
    internal sealed record Field(int Name, int Initializer, string Storage, Field[] Nested = null, int FactoryParameter = 0,
        int MethodSymbol = 0, Node CallbackSignature = default, int StoredClosure = 0, Field[] RowLayout = null,
        bool SharedCell = false, int ArraySlot = 0, bool Optional = false, int PayloadSlot = 0, int RecordSnapshot = 0,
        int OwnKeyFlag = 0, Field Alternative = null, RawStringArrayStorageChoice RawStringArraySlot = null)
    {
        internal int CallbackSignatureType { get; init; }
    }
    internal sealed record Assignment(int Field, int Argument);
    internal sealed record Construction(int ClassSymbol, Field[] Fields, Assignment[] Assignments, int Body = 0,
        int CallbackFirstOptions = 0);
    internal sealed record FactoryArgument(int Parameter, string Storage, int Expression);
    internal sealed record ArrayField(string Storage, int Initializer, int[] Reads, int[] Writes);
    internal sealed record RecordChoice(Field[] First, Field[] Second);
    internal readonly record struct RecordChoiceRead(int Symbol, Field First, Field Second);
    internal readonly Dictionary<int, RecordChoice> LocalRecordChoices = [];
    internal readonly Dictionary<int, RecordChoiceRead> RecordChoiceReads = [];
    internal readonly record struct RecordVariantRead(Field Slot, Field[] Members);
    internal readonly Dictionary<int, RecordVariantRead> RecordVariantReads = [];
    internal readonly Dictionary<int, int> RecordVariantInputs = [];
    internal readonly HashSet<Field> ConstructorInitializedLinkedFields = new(ReferenceEqualityComparer.Instance);
    internal readonly HashSet<int> ConstructorInitializedLinkedReads = [];

    internal static IEnumerable<Field> RecordVariantSlots(Field field)
    {
        for (; field != null; field = field.Alternative)
            yield return field.Alternative == null ? field : field with { Alternative = null };
    }
    readonly record struct RetainedOptions(int Parameter, int Position, int Reference, int Source, int Fallback, Field[] Layout);
    readonly HashSet<int> sharedPayloadBindings = [];
    readonly HashSet<int> requiredSharedFallbackReads = [];
    readonly HashSet<int> provedSharedFallbackReads = [];
    readonly HashSet<int> sharedPayloadFactories = [];
    readonly HashSet<int> requiredPayloadFactoryCalls = [];
    readonly HashSet<int> provedPayloadFactoryCalls = [];
    readonly Dictionary<int, int> requiredPayloadCopies = [];
    sealed record ClassDefinition(int Factory, int Fields, int Statics, Node Binding, Node Class,
        int StaticRead, int ResultRead, HashSet<int> Brands);
    internal readonly HashSet<int> ErasedFunctions = [];
    internal readonly HashSet<int> UnusedStaticMembers = [];
    internal readonly HashSet<int> ProvisionalUnusedStaticGetters = [];
    internal readonly HashSet<int> UnusedInstanceBodies = [];
    internal readonly Dictionary<int, Field> PayloadArrayInitializers = [];
    internal readonly Dictionary<int, string> PayloadArraySlots = [];
    internal readonly HashSet<(int Left, int Right)> EquivalentPayloadArraySlots = [];
    internal readonly HashSet<int> RawPayloadArraySlots = [];
    internal readonly Dictionary<int, Field[]> PayloadConstructorArguments = [];
    internal readonly HashSet<int> PayloadRegExpInputs = [];
    int nextPayloadSlot;
    internal readonly Dictionary<int, int> ClassDeclarations = [];
    internal readonly Dictionary<int, FactoryArgument[]> ClassFactoryArguments = [];
    internal readonly Dictionary<int, int> CallbackParameterSignatures = [];
    internal readonly Dictionary<int, Construction> Constructions = [];
    readonly HashSet<int> unclaimedClassFieldConstructions = [];
    readonly Dictionary<int, Dictionary<int, int>> publicInstanceMethods = [];
    internal readonly Dictionary<int, Field[]> Instances = [];
    internal readonly Dictionary<int, Field[]> LocalInstances = [];
    internal readonly Dictionary<int, Field[]> Lists = [];
    internal readonly Dictionary<int, Field[]> ListLiterals = [];
    internal readonly Dictionary<int, Field[]> ListResults = [];
    internal readonly HashSet<int> ListLengths = [];
    internal readonly HashSet<int> ListPushes = [];
    internal readonly Dictionary<int, Field[]> ListReads = [];
    internal readonly Dictionary<int, Field[]> Receivers = [];
    internal readonly HashSet<int> Methods = [];
    internal readonly HashSet<int> Constructors = [];
    internal readonly HashSet<int> VoidFunctions = [];
    internal readonly Dictionary<int, Field> PayloadArrayAccesses = [];
    static readonly string[] NumericFieldAssignments = ["+=", "-=", "*=", "/=", "%=", "**=", "&=", "|=", "^=", "<<=", ">>=", ">>>="];

    internal static bool CanOmitMethodParameter(Node parameter, Compiler c) =>
        parameter is { kind: NodeKind.Variable, constant: true, type: not 0 } &&
        (ScalarLiteralDefault(parameter, c) || OrdinaryForwardingParameter(parameter) &&
            get_type(parameter.type, c).kind is TypeKind.Number or TypeKind.Boolean);

    internal static bool DefaultMethodOptions(Node parameter, Compiler c) =>
        parameter.type != 0 && get_type(parameter.type, c).kind is TypeKind.Any or TypeKind.Shape &&
        MlirCapturePlan.EmptyOptionDefault(parameter, c);

    internal static bool MethodArgumentsFit(Node[] parameters, int supplied, Compiler c,
        Func<Node, bool> classDefault = null, bool allowSurplus = false) =>
        (supplied <= parameters.Length || allowSurplus) && parameters.Skip(supplied)
            .All(parameter => CanOmitMethodParameter(parameter, c) || OptionalRecordCandidate(parameter, c) ||
                DefaultMethodOptions(parameter, c) || EmptyArrayDefault(parameter, c) || classDefault?.Invoke(parameter) == true);
    internal static bool CanDiscardSurplusMethodArguments(Node method, Compiler c)
    {
        if (method.right != 0 || method.internal_continuation) return false;
        var receiver = method.fourth == 0 ? default : get_node(method.fourth, c);
        return receiver.name == 0 && CallbackNodes(c, method.fourth == 0 ? method.children : receiver.next)
            .All(parameter => get_node(parameter, c).third == 0);
    }
    internal readonly HashSet<int> ConstructorRoutingStatements = [];
    internal readonly HashSet<int> ConstructorRoutingNames = [];
    internal readonly HashSet<int> ConstructorEmptyOptions = [];
    internal readonly HashSet<int> ConstructorRecordParameters = [];
    internal readonly HashSet<int> FieldGetters = [];
    internal readonly Dictionary<int, Field> Reads = [];
    internal readonly HashSet<int> RecordAssertions = [];
    internal readonly Dictionary<int, int> ConstantFieldReads = [];
    internal readonly Dictionary<int, Field> Writes = [];
    internal readonly Dictionary<int, int> Calls = [];
    internal readonly HashSet<int> ClassMethodCalls = [];
    internal readonly HashSet<int> RecordCallsWithSurplus = [];
    internal readonly Dictionary<int, int> ClassListRowStores = [];
    internal bool HasClassArrayMethods { get; private set; }
    internal readonly Dictionary<int, int> SuperReceivers = [];
    internal readonly Dictionary<int, int> InstanceGetterReads = [];
    internal readonly Dictionary<int, int[]> FixedFunctionFieldReferences = [];
    internal readonly Dictionary<int, Node[]> ArrayCallbackCalls = [];
    internal readonly Dictionary<int, Node> FixedCallbackCalls = [];
    internal readonly Dictionary<int, string> ArrayReplacementParameters = [];
    internal readonly HashSet<int> ArrayReplacementReads = [];
    internal readonly HashSet<int> ArrayLengthParameters = [];
    internal readonly Dictionary<int, ArrayField> ArrayFields = [];
    internal readonly Dictionary<int, (int ClassSymbol, int GetterSymbol)> StaticGetterReads = [];
    internal readonly Dictionary<int, (int ClassSymbol, int MethodSymbol)> StaticMethodCalls = [];
    internal readonly HashSet<int> ConstructorCallbackFallbacks = [];
    internal readonly Dictionary<int, int> StaticMethodAliasClasses = [];
    internal readonly Dictionary<int, (int ClassSymbol, int MethodSymbol)> StaticMethodValueReads = [];
    internal readonly Dictionary<int, (int ClassSymbol, Node Method)> StaticMethodValueMethods = [];
    internal readonly Dictionary<int, (int ClassSymbol, int MethodSymbol)> StaticMethodValueAliases = [];
    readonly Dictionary<int, int> staticMethodAliasCalls = [];
    internal bool HasClassCallSites => ClassMethodCalls.Count != 0 ||
        StaticMethodCalls.Count != 0 || staticMethodAliasCalls.Count != 0;

    internal IEnumerable<KeyValuePair<int, int>> StaticCallTargets() =>
        StaticMethodCalls.Select(call => KeyValuePair.Create(call.Key, call.Value.MethodSymbol))
            .Concat(staticMethodAliasCalls);
    internal readonly HashSet<int> StaticGettersNeedingReturnTypes = [];
    internal readonly HashSet<int> StaticMethodsNeedingReturnTypes = [];

    internal bool IsProvenOptionFallback(int read) => provedSharedFallbackReads.Contains(read);

    internal void ValidateClassFieldConstructions(Compiler c, MlirCapturePlan captures)
    {
        string SymbolName(int symbol)
        {
            if (symbol == 0) return "<unknown>";
            int text = get_symbol(symbol, c).name;
            byte[] bytes = new byte[text_size(text, c)];
            for (int index = 0; index < bytes.Length; index++) bytes[index] = text_byte(text, index, c);
            return Encoding.UTF8.GetString(bytes);
        }
        if (unclaimedClassFieldConstructions.Count != 0)
            throw new MlirTypedRejectionException("Dynamic code is disabled. A class field needs a proven class layout.");
        if (!requiredSharedFallbackReads.IsSubsetOf(provedSharedFallbackReads))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A shared options record needs a proven layout at every use.");
        if (!requiredPayloadFactoryCalls.IsSubsetOf(provedPayloadFactoryCalls))
            throw new MlirTypedRejectionException("Dynamic code is disabled. An options factory needs a proven result layout at every call.");
        foreach (var (write, read) in requiredPayloadCopies)
            if (Reads.GetValueOrDefault(read)?.Nested is not {} source ||
                Writes.GetValueOrDefault(write)?.Nested is not {} destination ||
                !CompatiblePayloadCopy(source, destination))
            {
                Token readToken = get_token(get_node(read, c).token, c);
                Token writeToken = get_token(get_node(write, c).token, c);
                string sourceProof = Reads.TryGetValue(read, out Field sourceField) && sourceField.Nested != null
                    ? "a nested source layout" : "no nested source layout";
                string destinationProof = Writes.TryGetValue(write, out Field destinationField) && destinationField.Nested != null
                    ? "a nested destination layout" : "no nested destination layout";
                throw new MlirTypedRejectionException(
                    $"Dynamic code is disabled. The record copy at {writeToken.line}:{writeToken.column} " +
                    $"needs matching layouts; its read at {readToken.line}:{readToken.column} has {sourceProof}, " +
                    $"and its write has {destinationProof}.");
            }
        if (StaticMethodsNeedingReturnTypes.Any(method => !captures.ClosedScalarReturns.ContainsKey(method) && !ListResults.ContainsKey(method)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A static method needs a proven return type.");
        if (!requiredLinkedClasses.SetEquals(LinkedClassLayouts.Values) ||
            !requiredLinkedReads.All(Reads.ContainsKey) || !requiredLinkedWrites.All(Writes.ContainsKey) ||
            !requiredLinkedWrites.IsSubsetOf(provedLinkedWriteValues) ||
            !requiredLinkedConstructions.All(Constructions.ContainsKey) || !requiredClassDefaultReads.All(Reads.ContainsKey))
        {
            int missingClass = requiredLinkedClasses.Except(LinkedClassLayouts.Values).FirstOrDefault();
            if (missingClass != 0)
                throw new MlirTypedRejectionException(
                    $"Dynamic code is disabled. Linked class '{SymbolName(missingClass)}' has no complete class layout proof.");
            int unexpectedClass = LinkedClassLayouts.Values.Except(requiredLinkedClasses).FirstOrDefault();
            if (unexpectedClass != 0)
                throw new MlirTypedRejectionException(
                    $"Dynamic code is disabled. Linked class '{SymbolName(unexpectedClass)}' has no matching class field proof.");
            int missingRead = requiredLinkedReads.FirstOrDefault(read => !Reads.ContainsKey(read));
            if (missingRead != 0)
            {
                Token token = get_token(get_node(missingRead, c).token, c);
                throw new MlirTypedRejectionException(
                    $"Dynamic code is disabled. A linked class field read needs a proven class layout at {token.line}:{token.column}.");
            }
            int missingWrite = requiredLinkedWrites.FirstOrDefault(write => !Writes.ContainsKey(write));
            if (missingWrite != 0)
            {
                Token token = get_token(get_node(missingWrite, c).token, c);
                throw new MlirTypedRejectionException(
                    $"Dynamic code is disabled. A linked class field write needs a proven class layout at {token.line}:{token.column}.");
            }
            if (!requiredLinkedWrites.IsSubsetOf(provedLinkedWriteValues))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A linked class field write does not preserve its declared value.");
            if (!requiredLinkedConstructions.All(Constructions.ContainsKey))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A linked class construction needs a proven class layout.");
            if (!requiredClassDefaultReads.All(Reads.ContainsKey))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A linked class default needs a proven field layout.");
            throw new MlirTypedRejectionException("Dynamic code is disabled. A linked class field needs a proven class layout.");
        }
        if (!requiredExternalRecordStores.All(Writes.ContainsKey))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A linked class record field needs a proven layout at every store.");
        if (!RegexRecordStores.Keys.All(Writes.ContainsKey) ||
            RegexRecordRootStores.Any(entry => !RecursiveRecordReads.Contains(entry.Key) ||
                !Reads.TryGetValue(entry.Key, out var read) || !Writes.TryGetValue(entry.Value, out var store) ||
                !ReferenceEquals(read, store)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. An attached regex record needs a proven class field.");
        if (requiredMethodArgumentSites.Count != 0)
        {
            var incoming = RecordIncomingEdges(c);
            var methodCalls = ClassMethodCalls.ToLookup(call => Calls[call]);
            foreach (var (method, auditedCalls) in requiredMethodArgumentSites)
                if (!Methods.Contains(method) || !auditedCalls.Where(Live).ToHashSet().SetEquals(methodCalls[method].Where(Live)))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A class method argument needs a proven class layout at every call.");

            bool Live(int call)
            {
                int callee = get_node(call, c).left;
                return !captures.IsOmittedStackCaptureRead(callee) && !captures.InEarlyDeadBranch(callee, c, incoming);
            }
        }
    }

    internal static bool CompatiblePayloadCopy(Field[] source, Field[] destination)
    {
        if (!SameFieldLayout(source, destination)) return false;
        foreach (var field in source)
        {
            var other = destination.First(member => member.Name == field.Name);
            // Array views also carry per-slot proofs, which would need to be joined.
            if (field.Optional != other.Optional || field.Alternative != null || PayloadArray(field) ||
                field.PayloadSlot != 0 || other.PayloadSlot != 0 ||
                field.Nested != null && !CompatiblePayloadCopy(field.Nested, other.Nested)) return false;
        }
        return true;
    }
    internal static bool ReadOnlyUse(int id, Compiler c, Vector<int> parents, bool stopAtOuterProperty = false)
    {
        for (int child = id, outer = parents.at(child); outer != 0; child = outer, outer = parents.at(child))
        {
            var node = get_node(outer, c);
            if (node.kind == NodeKind.Function) break;
            // Writing an indexed slot still reads its key.
            if (node.kind == NodeKind.Index && node.right == child && node.left != child) break;
            // A receiver is evaluated even when the outer access is a write.
            if (stopAtOuterProperty && node.kind is NodeKind.Property or NodeKind.Index) break;
            if (node.kind == NodeKind.Destructure || node.left == child &&
                (node.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForIn or NodeKind.ForOf ||
                 node.kind == NodeKind.Unary && is_text(get_token(node.token, c).text, "delete", c))) return false;
        }
        return true;
    }

    internal static Func<int, int> UniqueSyntaxOwners(Compiler c, Vector<int> parents, int[] syntaxIncoming)
    {
        var moduleRoots = CallbackNodes(c, c.statements).ToHashSet();
        return access =>
        {
            for (int id = access; id != 0 && !moduleRoots.Contains(id); id = parents.at(id))
            {
                if (get_node(id, c).kind == NodeKind.Function) return syntaxIncoming[id] <= 1 ? id : 0;
                if (syntaxIncoming[id] != 1) break;
            }
            return 0;
        };
    }

    internal static Func<int, bool> DefinedRecordNumbers(Compiler c, MlirCapturePlan captures, ILookup<int, int> names,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming, bool hasEval)
    {
        Node N(int id) => get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        var countedLoops = new Dictionary<int, int>();
        return id =>
        {
            int budget = 64;
            return DefinitelyNumber(id, ref budget);
        };

        bool DefinitelyNumber(int id, ref int budget)
        {
            if (id == 0 || budget <= 0) return false;
            var value = N(id);
            if (value.type == 0 || get_type(value.type, c).kind != TypeKind.Number) return false;
            if (value is { kind: NodeKind.Unary, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(value.token, c).text, text_plus, c))
            {
                budget--;
                // Unary plus always yields a number or throws, even when its
                // operand is a missing value or requires numeric coercion.
                return true;
            }
            if (value is { kind: NodeKind.Conditional, right: not 0, third: not 0, fourth: 0, children: 0 })
            {
                budget--;
                return DefinitelyNumber(value.right, ref budget) && DefinitelyNumber(value.third, ref budget);
            }
            return scalar_numeric_expression(id, CounterRead, c, ref budget);
        }

        bool CounterRead(int id)
        {
            var read = N(id);
            if (hasEval || read.kind != NodeKind.Name || !captures.Bindings.TryGetValue(read.symbol, out var binding) ||
                binding.Scope <= 0 || binding.IsParameter || binding.IsVar || captures.Captured.Contains(read.symbol) ||
                declarations[read.symbol].Count() != 1) return false;
            int loopId = binding.Scope;
            var loop = N(loopId);
            if (loop.kind != NodeKind.For) return false;
            int child = id;
            for (int parent = Parent(child); parent != loopId; parent = Parent(child))
            {
                if (parent == 0 || incoming[child] != 1 || N(parent).kind == NodeKind.Function) return false;
                child = parent;
            }
            if (child != loop.fourth || incoming[child] != 1) return false;
            if (!countedLoops.TryGetValue(loopId, out int counter))
            {
                counter = CountedLoopCounter(loopId, c, captures.Parents,
                    symbol => symbol == read.symbol && get_type(binding.Storage.type, c).kind == TypeKind.Number,
                    _ => false, allowLength: true);
                // The loop proof checks direct assignments and increments.
                // Destructuring and iteration targets can write the counter too.
                if (counter != 0 && !names[counter].All(reference => Parent(reference) == loop.third || ReadOnlyUse(reference, c, captures.Parents)))
                    counter = 0;
                countedLoops.Add(loopId, counter);
            }
            return counter != 0 && read.symbol == counter;
        }
    }

    internal void Select(Compiler c, MlirCapturePlan captures, bool beforeRegExp = false, bool ownedArrayLayoutsOnly = false,
        List<MlirFunctionVariants.ClassMethodVariant> variants = null)
    {
        Node N(int id) => get_node(id, c);
        bool IsFieldName(int id)
        {
            int length = text_size(id, c);
            for (int i = 0; i < length; i++)
                if (text_byte(id, i, c) == 0) return false;
            return length != 0;
        }
        bool HasOp(Node n, string op) => is_text(get_token(n.token, c).text, op, c);
        bool IsName(int id, int symbol) => id != 0 && N(id).kind == NodeKind.Name && N(id).symbol == symbol;
        IEnumerable<int> List(int first)
        {
            for (int id = first; id != 0; id = N(id).next) yield return id;
        }
        IEnumerable<int> ModuleStatements(int first)
        {
            foreach (int id in List(first))
                if (N(id).kind == NodeKind.Block && N(id).name == 0)
                    foreach (int child in ModuleStatements(N(id).children)) yield return child;
                else yield return id;
        }
        var root = ModuleStatements(c.statements).Select((id, order) => (id, order)).ToDictionary(x => x.id, x => x.order);
        int ReturnedClassDefinition(int functionId)
        {
            if (functionId == 0 || N(functionId) is not { kind: NodeKind.Function, left: not 0 } function) return 0;
            var body = N(function.left);
            var statement = body.kind == NodeKind.Block && body.children != 0 ? N(body.children) : body;
            if (statement is not { kind: NodeKind.Return, left: not 0, next: 0 }) return 0;
            var call = N(statement.left);
            return call.kind == NodeKind.Call && HasOp(call, "class definition") ? statement.left : 0;
        }
        var candidates = root.Keys.Where(id => N(id).kind == NodeKind.Variable && N(id).left != 0 &&
            N(N(id).left) is { kind: NodeKind.Call, left: not 0 } call &&
            (HasOp(call, "class definition") ||
             N(call.left) is { kind: NodeKind.Name, symbol: not 0 } target &&
             captures.RootFunctions.ContainsKey(target.symbol) &&
             ReturnedClassDefinition(get_symbol(target.symbol, c).function) != 0)).ToArray();
        if (candidates.Length == 0 || ownedArrayLayoutsOnly &&
            c.ArrayParameterHints.Count == 0 && c.ClassArrayFieldHints.Count == 0 && !c.HasOptionalArrayFields) return;
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        var functionValues = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
            .ToLookup(id => N(id).symbol);
        var incoming = RecordIncomingEdges(c);
        var declarations = captures.Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        ILookup<int, (RootCallSites Sites, int Index)> closedHelperSites = null;
        ILookup<int, int> classListReturnStatements = null;
        HashSet<int> nestedFunctionOwners = null;
        Func<int, int> syntaxOwner = null;
        bool HasNestedFunctions(int method) => (nestedFunctionOwners ??= List(c.functions)
            .Concat(functionValues.SelectMany(group => group))
            .Select(function => CallbackOwner(captures.Parents.at(function), c, captures)).ToHashSet()).Contains(method);
        HashSet<int> functionsWithVar = null;
        bool HasVar(int method) => (functionsWithVar ??= captures.Declarations.Where(entry => entry.Value.IsVar)
            .Select(entry => CallbackOwner(entry.Key, c, captures)).ToHashSet()).Contains(method);
        ILookup<int, (RootCallSites Sites, int Index)> ClosedHelperSites() =>
            closedHelperSites ??= FindRootCallSites(c, captures, names, functionValues, incoming)
                .Where(sites => captures.RootFunctions.ContainsKey(sites.Function.symbol) ||
                    captures.ModuleArrowBindings.ContainsKey(sites.Function.symbol))
                .SelectMany(sites => sites.Calls.Select((call, index) => (call, sites, index)))
                .ToLookup(entry => entry.call, entry => (entry.sites, entry.index));
        int Parent(int id) => captures.Parents.at(id);
        ILookup<int, int> memberAccesses = null;
        IEnumerable<int> MemberAccesses(int name) => (memberAccesses ??= Enumerable.Range(1, c.node_store.count())
            .Where(id => N(id) is { kind: NodeKind.Property, name: not 0 } && N(Parent(id)).kind != NodeKind.ClassValue)
            .ToLookup(id => N(id).name))[name];
        bool Binding(int id) => root.ContainsKey(id) && captures.Declarations.TryGetValue(id, out var declaration) &&
            declaration.Scope == 0 && declarations[declaration.Storage.symbol].Count() == 1;
        bool Marker(int id, string op) => id != 0 && HasOp(N(id), op) && N(id).left == 0 &&
            N(id).right == 0 && N(id).third == 0 && N(id).fourth == 0 && N(id).children == 0;
        int SoleFunction(int reference)
        {
            int function = scalar_field_function(reference, c);
            return function != 0 && incoming[reference] == 1 && functionValues[N(function).symbol].Count() == 1
                ? function : 0;
        }
        bool ReadOnly(int id) => ReadOnlyUse(id, c, captures.Parents);
        bool StaticDelegateSignature(Node method, int signatureType)
        {
            if (method.type == 0 || signatureType == 0 ||
                get_type(signatureType, c) is not { kind: TypeKind.CallbackSignature } signature)
                return false;
            var result = (signature.flags & 1) != 0 ? TypeKind.Void :
                signature.element == 0 ? TypeKind.Unknown : get_type(signature.element, c).kind;
            if (get_type(method.type, c).kind != result) return false;
            var parameters = List(method.children).Select(N).ToArray();
            int declared = signature.fields;
            if (parameters.Length > 16) return false;
            foreach (var parameter in parameters)
            {
                if (declared == 0 || parameter.constant || parameter.left != 0 || parameter.third != 0 ||
                    parameter.type == 0 || !OrdinaryForwardingParameter(parameter) ||
                    get_type(parameter.type, c).kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean) ||
                    get_type(get_field(declared, c).type, c).kind != get_type(parameter.type, c).kind)
                    return false;
                declared = get_field(declared, c).next;
            }
            return declared == 0;
        }
        bool LocalConstant(int id)
        {
            if (!captures.Declarations.TryGetValue(id, out var binding) || binding.Scope <= 0 || binding.IsParameter ||
                binding.IsVar || declarations[binding.Storage.symbol].Count() != 1 ||
                captures.Captured.Contains(binding.Storage.symbol)) return false;
            var node = N(id);
            return node.kind == NodeKind.Variable && node.constant && node.fourth == 0;
        }

        bool hasEval = names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c));
        var hasDefinedNumber = DefinedRecordNumbers(c, captures, names, declarations, incoming, hasEval);
        HashSet<int> valueReturningFunctions = null;
        var erasedFunctionInitializers = new Dictionary<int, HashSet<int>>();
        var candidateIds = candidates.ToHashSet();
        var attempted = new HashSet<int>();
        bool? exposesObjectPrototype = null;
        LinkedClassPlan proposedLinks = null;
        LinkedClassPlan ProposedLinks() => proposedLinks ??= BuildLinkedPlan();
        int ConstantInitializer(int symbol) => declarations[symbol].Count() == 1 &&
            declarations[symbol].Single().Value is { IsVar: false, IsParameter: false,
                Source: { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } source }
            ? source.left : 0;

        Dictionary<int, ClassDefinition> classDefinitions = null;
        Dictionary<int, ClassDefinition> ClassDefinitions()
        {
            if (classDefinitions != null) return classDefinitions;
            var definitions = new Dictionary<int, ClassDefinition>();
            foreach (int id in candidates)
            {
                var binding = N(id);
                var call = N(binding.left);
                if (Binding(id) && HasOp(call, "class definition") &&
                    ReadClassDefinition(call) is { Class: { third: 0 } } definition)
                    definitions.Add(binding.symbol, definition);
            }
            return classDefinitions = definitions;
        }

        LinkedClassPlan BuildLinkedPlan() =>
            FindClassUses(c, captures, ClassDefinitions(), SoleFunction, names, incoming, variants, ConstantInitializer,
                LinkedClassParameters, proposeRegexStores: beforeRegExp);

        void FindPrototypeMethodComparisons()
        {
            foreach (var (symbol, definition) in ClassDefinitions())
            {
                var methods = List(definition.Class.children).Select(N).Where(member => member is
                    { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0,
                        fourth: 0, children: 0, constant: false }).Select(member => member.name).ToHashSet();
                if (methods.Count == 0) continue;
                foreach (int reference in names[symbol])
                {
                    int prototype = Parent(reference);
                    int method = Parent(prototype);
                    int comparison = Parent(method);
                    if (incoming[reference] != 1 || !PlainProperty(prototype, reference) ||
                        !is_text(N(prototype).name, "prototype", c) || !PlainProperty(method, prototype) ||
                        !methods.Contains(N(method).name) || incoming[comparison] != 1) continue;
                    var test = N(comparison);
                    if (test is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                        !HasOp(test, "===") && !HasOp(test, "!==")) continue;
                    bool prototypeFirst = test.left == method;
                    if (!prototypeFirst && test.right != method) continue;
                    int instance = prototypeFirst ? test.right : test.left;
                    var property = N(instance);
                    if (!PlainProperty(instance, property.left) || property.name != N(method).name) continue;
                    prototypeMethodCandidates.TryAdd(comparison,
                        new(symbol, prototype, instance, property.left, property.name, prototypeFirst));
                    ProposedPrototypeMethodReads.Add(prototype);
                }
            }

            bool PlainProperty(int id, int receiver) => incoming[id] == 1 && N(id) is
                { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } property &&
                property.left == receiver && receiver != 0;
        }
        bool? exposesOtherPrototypes = null;
        bool CanComparePrototypeMethods() => !hasEval && ProposedPrototypeMethodReads.Count != 0 &&
            !(exposesOtherPrototypes ??= MlirCapturePlan.MayExposeObjectPrototype(c, ProposedPrototypeMethodReads));
        var linked = new LinkedClassPlan();
        if (beforeRegExp && !hasEval && candidates.Length != 0)
        {
            FindPrototypeMethodComparisons();
            if (captures.Declarations.Values.Any(binding => binding.IsParameter && MlirCapturePlan.StringDefault(binding.Source, c)))
                SelectMethodStringDefaults(ProposedLinks());
            if (Enumerable.Range(1, incoming.Length - 1).Any(id => PayloadRegExpStorage(id, c, captures) != null))
            {
                var proposals = ProposedLinks();
                foreach (var group in proposals.ExternalRecordCandidates.GroupBy(site => site.Value))
                    if (group.Count() == 1)
                    {
                        var site = group.Single();
                        ProposedRegexRecordStores.Add(site.Key, site.Value);
                    }
                ProposedRegexRecordReads = proposals.ExternalRecordCandidateReads;
            }
        }
        if (!beforeRegExp && !ownedArrayLayoutsOnly && !hasEval)
        {
            linked = ProposedLinks();
            SelectMethodStringDefaults(linked);
            requiredLinkedClasses.UnionWith(linked.Classes);
            requiredLinkedWrites.UnionWith(linked.Writes.Keys);
            requiredLinkedConstructions.UnionWith(linked.OptionConstructions.Keys);
            requiredExternalRecordStores.UnionWith(linked.ExternalRecordStores);
            foreach (var (write, read) in linked.PayloadCopies) requiredPayloadCopies.Add(write, read);
        }
        ILookup<int, (RootCallSites Sites, int Index)> classMethodSites = null;
        ILookup<int, (RootCallSites Sites, int Index)> ClassMethodSites() =>
            classMethodSites ??= linked.MethodSites
                .SelectMany(sites => sites.Calls.Select((call, index) => (call, sites, index)))
                .ToLookup(entry => entry.call, entry => (entry.sites, entry.index));
        var methodSites = linked.MethodSites.ToDictionary(sites => sites.Function.symbol);
        var linkedOptions = linked.Options.ToLookup(option => option.Key.Owner, option => option.Value);
        bool HasClassDefault(Node parameter) => linked.Defaults.ContainsKey(parameter.symbol) ||
            captures.StringDefaultParameters.Contains(parameter.symbol);
        int ClosureFactorySymbol(int symbol) => captures.ModuleArrows.TryGetValue(symbol, out var arrow)
            ? arrow.Function.symbol
            : captures.ModuleFunctionAliases.TryGetValue(symbol, out var alias) ? alias.symbol : symbol;

        void SelectMethodStringDefaults(LinkedClassPlan plan)
        {
            foreach (var sites in plan.MethodSites)
                if (captures.SelectStringDefaults(c, sites.Function, sites.Calls, names, incoming))
                    requiredMethodArgumentSites.TryAdd(sites.Function.symbol, sites.Calls);
        }
        void SelectCandidate(int id)
        {
            if (attempted.Add(id)) SelectClass(id);
        }

        ClassDefinition ReadClassDefinition(Node call)
        {
            if (call.children != 0) return null;
            int factoryId = SoleFunction(call.left);
            if (factoryId == 0) return null;
            var factory = N(factoryId);
            if (factory.children != 0 || factory.left == 0 || N(factory.left).kind != NodeKind.Block) return null;
            int innerId = N(factory.left).children;
            var brands = new HashSet<int>();
            while (innerId != 0 && N(innerId).kind == NodeKind.Variable &&
                is_text(get_symbol(N(innerId).symbol, c).name, "$private", c))
            {
                var brand = N(innerId);
                if (brand.symbol == 0 || brand.right != 0 || brand.third != 0 || brand.fourth != 0 ||
                    !Marker(brand.left, "undefined") || !brands.Add(brand.symbol)) return null;
                innerId = brand.next;
            }
            if (innerId == 0) return null;
            var inner = N(innerId);
            if (inner.kind != NodeKind.Variable || inner.left == 0 || inner.next == 0) return null;
            var klass = N(inner.left);
            if (klass.kind != NodeKind.ClassValue || klass.left == 0 || !Marker(klass.fourth, "instance")) return null;
            var staticInit = N(inner.next);
            if (staticInit.kind != NodeKind.ClassStatic || !IsName(staticInit.left, inner.symbol) ||
                staticInit.right == 0 || staticInit.next == 0) return null;
            var returned = N(staticInit.next);
            if (returned.kind != NodeKind.Return || !IsName(returned.left, inner.symbol) || returned.next != 0) return null;
            int fields = SoleFunction(klass.left), statics = SoleFunction(staticInit.right);
            if (fields == 0 || statics == 0 || N(fields).left == 0 || N(statics).left == 0) return null;
            if (N(N(fields).left).kind != NodeKind.Block || N(N(statics).left) is not { kind: NodeKind.Block, children: 0 })
                return null;
            return new(factoryId, fields, statics, inner, klass, staticInit.left, returned.left, brands);
        }

        ClassDefinition ReadBase(int reference, int derivedDeclaration, out int declaration)
        {
            declaration = 0;
            if (hasEval || N(reference) is not { kind: NodeKind.Name, symbol: not 0 } read ||
                incoming[reference] != 1 || !names[read.symbol].SequenceEqual([reference]) ||
                declarations[read.symbol].Count() != 1) return null;
            int site = declarations[read.symbol].Single().Key;
            if (!Binding(site) || captures.Declarations[site].IsVar || root[site] >= root[derivedDeclaration] ||
                ClassDeclarations.ContainsKey(site) || N(site) is not { kind: NodeKind.Variable, left: not 0 } binding)
                return null;
            var call = N(binding.left);
            if (call is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } || !HasOp(call, "class definition") ||
                ReadClassDefinition(call) is not {} definition || definition.Class.third != 0 || definition.Class.right != 0 ||
                definition.Brands.Count != 0 || N(N(definition.Fields).left).children != 0 ||
                names[definition.Binding.symbol].Any(read => read != definition.StaticRead && read != definition.ResultRead))
                return null;
            declaration = site;
            return definition;
        }

        void ProposeUnusedStaticGetters(int symbol, ClassDefinition definition)
        {
            var getters = List(definition.Class.children).Select(N).Where(property => property is
                { kind: NodeKind.Property, constant: true, name: not 0, left: not 0, right: 0, fourth: 0, children: 0 } &&
                Marker(property.third, "accessor") && N(property.third).constant).ToArray();
            if (getters.Length == 0) return;
            var referenced = new HashSet<int>();
            foreach (int read in names[symbol].Concat(names[definition.Binding.symbol]
                .Where(read => read != definition.StaticRead && read != definition.ResultRead)))
            {
                int parent = Parent(read);
                var use = N(parent);
                if (incoming[read] != 1 || incoming[parent] != 1 || use.left != read) return;
                if (use.kind == NodeKind.Construct) continue;
                if (use is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 })
                    return;
                referenced.Add(use.name);
            }
            foreach (var property in getters)
            {
                if (referenced.Contains(property.name)) continue;
                int method = SoleFunction(property.left);
                var function = N(method);
                if (method == 0 || function.symbol == 0 || function.children != 0 || function.fourth != 0 ||
                    get_type(function.type, c).kind is not (TypeKind.Shape or TypeKind.Any or TypeKind.Unknown) ||
                    names.Contains(function.symbol) || HasNestedFunctions(method)) continue;
                ProvisionalUnusedStaticGetters.Add(function.symbol);
            }
        }

        void SelectClass(int id)
        {
            var declaration = N(id);
            var call = N(declaration.left);
            if (!Binding(id) || call.left == 0 || ClassDeclarations.ContainsKey(id)) return;
            var classSites = new Dictionary<int, FactoryArgument[]>();
            var factoryParameters = new Dictionary<int, string>();
            var parameterReads = new HashSet<int>();
            int returningFactory = 0;
            if (HasOp(call, "class definition"))
                classSites.Add(id, []);
            else
            {
                int symbol = N(call.left).symbol;
                returningFactory = get_symbol(symbol, c).function;
                var function = N(returningFactory);
                if (hasEval || declarations.Contains(symbol) || captures.Captured.Contains(symbol) ||
                    captures.WrittenFunctions.Contains(symbol) || functionValues.Contains(symbol) ||
                    function.right != 0 || function.third != 0 && !Marker(function.third, "function prototype") ||
                    function.fourth != 0 || function.internal_continuation)
                    return;
                foreach (int parameter in List(function.children))
                {
                    var node = N(parameter);
                    if (!OrdinaryForwardingParameter(node) || node.constant || node.type == 0) return;
                    string storage = get_type(node.type, c).kind switch {
                        TypeKind.Number => "!tsnet.number",
                        TypeKind.Boolean => "!tsnet.optional_boolean",
                        TypeKind.String => "!tsnet.optional_string",
                        _ => null
                    };
                    if (storage == null || !factoryParameters.TryAdd(node.symbol, storage)) return;
                }
                foreach (int reference in names[symbol])
                {
                    int site = Parent(reference);
                    int variable = site != 0 ? Parent(site) : 0;
                    if (variable == 0 || !Binding(variable) || incoming[reference] != 1 || incoming[site] != 1 ||
                        N(site) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } invocation || invocation.left != reference ||
                        N(variable) is not { kind: NodeKind.Variable, constant: true, fourth: 0 } binding ||
                        binding.left != site || captures.Declarations[variable].IsVar ||
                        ClassDeclarations.ContainsKey(variable))
                        return;
                    var arguments = List(invocation.children).ToArray();
                    if (arguments.Length != factoryParameters.Count) return;
                    var capturesAtSite = new FactoryArgument[arguments.Length];
                    int position = 0;
                    foreach (int parameter in List(function.children))
                    {
                        var param = N(parameter);
                        int argument = arguments[position];
                        var value = N(argument);
                        if (value.kind == NodeKind.Spread || value.kind != NodeKind.Undefined &&
                            (value.type == 0 || get_type(value.type, c).kind != get_type(param.type, c).kind)) return;
                        capturesAtSite[position++] = new(param.symbol, factoryParameters[param.symbol], argument);
                    }
                    if (!classSites.TryAdd(variable, capturesAtSite)) return;
                }
                if (classSites.Count == 0 || id != classSites.Keys.MinBy(site => root[site])) return;
                var firstArguments = classSites[id];
                for (int position = 0; position < firstArguments.Length; position++)
                {
                    var argument = firstArguments[position];
                    if (argument.Storage != "!tsnet.number" ||
                        !classSites.Values.All(arguments => hasDefinedNumber(arguments[position].Expression)))
                        continue;
                    factoryParameters[argument.Parameter] = "f64";
                    foreach (var arguments in classSites.Values)
                        arguments[position] = arguments[position] with { Storage = "f64" };
                }
                call = N(ReturnedClassDefinition(returningFactory));
            }
            if (ReadClassDefinition(call) is not {} definition) return;
            var (factoryId, fieldsId, staticsId, inner, klass, staticRead, resultRead, brands) = definition;
            int nominalSymbol = N(id).symbol;
            int declaredInstanceType = N(klass.fourth).type;
            var staticMethodValues = new Dictionary<int, (int ClassSymbol, Node Method)>();
            Node StaticMethodValueTarget(int syntax)
            {
                var read = N(syntax);
                if (read is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0,
                        third: 0, fourth: 0, children: 0 } ||
                    N(read.left) is not { kind: NodeKind.Name, symbol: not 0 } receiver ||
                    receiver.symbol != inner.symbol) return default;
                foreach (int memberId in List(klass.children))
                {
                    var member = N(memberId);
                    if (member.kind != NodeKind.Property || !member.constant || member.name != read.name ||
                        member.left == 0 || member.third != 0 || member.fourth != 0) continue;
                    int function = SoleFunction(member.left);
                    if (function != 0) return N(function);
                }
                return default;
            }
            int StaticMethodValueSignature(int syntax, Node method)
            {
                var use = N(syntax);
                int consumer = Parent(syntax);
                int signature = use.type != 0 && get_type(use.type, c).kind == TypeKind.CallbackSignature
                    ? use.type
                    : N(consumer) is { kind: NodeKind.Variable } valueBinding && valueBinding.type != 0 &&
                        get_type(valueBinding.type, c).kind == TypeKind.CallbackSignature
                        ? valueBinding.type : 0;
                if (signature == 0 && N(consumer) is { kind: NodeKind.Assign, left: not 0, right: var source } assignment &&
                    source == syntax && N(assignment.left) is { kind: NodeKind.Property, left: not 0 } destination &&
                    N(destination.left) is { kind: NodeKind.ResolveThis, constant: false, left: not 0 } resolved &&
                    CallbackOwner(consumer, c, captures) == SoleFunction(klass.right) &&
                    N(N(SoleFunction(klass.right)).fourth).symbol == N(resolved.left).symbol)
                {
                    int member = CompilerFunctions.field(declaredInstanceType, destination.name, c);
                    if (member != 0) signature = get_field(member, c).callbackSignature;
                }
                return StaticDelegateSignature(method, signature) ? signature : 0;
            }
            if (beforeRegExp && returningFactory == 0 && klass.third == 0 && !hasEval)
                ProposeUnusedStaticGetters(nominalSymbol, definition);
            bool nominal = linked.Classes.Contains(nominalSymbol);
            // A generic declaration has T in its field and constructor types.
            // A closed set of constructions can instead provide one concrete
            // instance layout without changing the runtime class identity.
            int closedInstanceType = ClosedInstanceType();
            int ClosedInstanceType()
            {
                if (returningFactory != 0 || classSites.Count != 1 || nominal || hasEval ||
                    klass.fourth == 0 || N(klass.fourth).type == 0) return 0;
                var declared = get_type(N(klass.fourth).type, c);
                if (declared.kind != TypeKind.Shape || declared.name == 0) return 0;
                int witness = 0;
                foreach (int reference in names[nominalSymbol])
                {
                    int useId = Parent(reference);
                    if (useId == 0 || N(useId) is not { kind: NodeKind.Construct, left: var target, type: not 0 } use ||
                        target != reference) return 0;
                    var constructed = get_type(use.type, c);
                    if (constructed.kind != TypeKind.Shape || constructed.name != declared.name ||
                        witness != 0 && witness != use.type) return 0;
                    witness = use.type;
                }
                if (witness == 0 || witness == N(klass.fourth).type) return 0;
                for (int member = declared.fields; member != 0; member = get_field(member, c).next)
                {
                    var field = get_field(member, c);
                    int replacement = CompilerFunctions.field(witness, field.name, c);
                    if (replacement == 0) continue;
                    var originalType = get_type(field.type, c);
                    var replacementType = get_type(get_field(replacement, c).type, c);
                    if (originalType.kind == TypeKind.Any && replacementType.kind is
                        TypeKind.Number or TypeKind.Boolean or TypeKind.String) return witness;
                    if (originalType is { kind: TypeKind.Array, element: not 0 } &&
                        get_type(originalType.element, c).kind == TypeKind.Any &&
                        replacementType is { kind: TypeKind.Array, element: not 0 } &&
                        get_type(replacementType.element, c).kind is TypeKind.Number or TypeKind.String)
                        return witness;
                }
                return 0;
            }
            var classOptions = linkedOptions[nominalSymbol];
            int baseDeclaration = 0;
            ClassDefinition baseDefinition = null;
            if (klass.third != 0)
            {
                if (beforeRegExp || ownedArrayLayoutsOnly || returningFactory != 0 || klass.right != 0) return;
                baseDefinition = ReadBase(klass.third, id, out baseDeclaration);
                if (baseDefinition == null) return;
            }
            if (beforeRegExp && (returningFactory != 0 || !List(klass.children).Any(member =>
            {
                var property = N(member);
                if (!property.constant || property.left == 0 || !Marker(property.third, "accessor") ||
                    !N(property.third).constant) return false;
                int method = SoleFunction(property.left);
                return method != 0 && get_type(N(method).type, c).kind is TypeKind.Shape or TypeKind.Any or TypeKind.Unknown;
            }))) return;
            var fieldBody = N(N(fieldsId).left);
            int fieldReceiver = N(fieldsId).fourth;
            if (fieldReceiver == 0) return;
            int receiverSymbol = N(fieldReceiver).symbol;
            var fields = new Dictionary<int, Field>();
            var publicMethods = new Dictionary<int, int>();
            var functionInitializers = new List<int>();
            var payloadLiterals = new Dictionary<int, Field[]>();
            var payloadRegExpInputs = new HashSet<int>();
            var payloadBindings = new Dictionary<int, (MlirLexicalBinding Binding, Field[] Layout)>();
            var constructorRecordParameterLayouts = new Dictionary<int, Field[]>();
            var payloadInputs = new Dictionary<int, Field[]>();
            var staticConstructorOptions = new HashSet<int>();
            var payloadFactories = new Dictionary<int, (RootCallSites Sites, Field[] Layout)>();
            var payloadFactoryCalls = new HashSet<int>();
            var payloadArrayInitializers = new Dictionary<int, Field>();
            var payloadSlots = new Dictionary<int, string>();
            var equivalentPayloadSlots = new HashSet<(int, int)>();
            var rawPayloadSlots = new HashSet<int>();
            var payloadConstructorArguments = new Dictionary<int, Field[]>();
            var payloadUses = new Queue<(int Syntax, Field[] Layout)>();
            var voidFunctions = new HashSet<int>();
            var retainedOptions = new Dictionary<int, RetainedOptions>();
            var assertions = new HashSet<int>();
            var emptyRecordAssertions = new HashSet<int>();
            var optionalPayloadParameters = new HashSet<int>();
            var nullablePayloadBindings = new HashSet<int>();
            var nullablePayloadReads = new HashSet<int>();
            var optionalPayloadScalarReads = new Dictionary<int, Field>();
            var listRowStores = new Dictionary<int, (int List, Field[] Layout)>();
            var deferredPayloadUses = new List<(int Syntax, Field[] Layout)>();
            var sharedFallbackReads = new HashSet<int>();
            var initialBrands = new HashSet<int>();
            var uninitializedFields = new HashSet<int>();
            var arrayFields = new List<Field>();
            var ordinaryArrayLiterals = new List<(int Literal, string Storage)>();
            var arrayReplacementParameters = new Dictionary<int, string>();
            var arrayReplacementReads = new HashSet<int>();
            var arrayLengthParameters = new HashSet<int>();
            var constructorArrayStores = new HashSet<int>();
            var callbackFields = new Dictionary<int, (int Argument, int Store, int Parameter, bool Optional)>();
            var staticCallbackFields = new Dictionary<int, (int Read, Node Method, int Signature)>();
            var presentCallbackFields = new HashSet<int>();
            var constructorRecordFields = new Dictionary<int, int>();
            // Zero denotes initialization at the field declaration.
            var recordListInitializers = new Dictionary<int, int>();
            var constructorListAttachments = new Dictionary<int, ListAttachment>();
            var classFields = new Dictionary<int, int>();
            var callbackParameters = new Dictionary<int, Node>();
            var missingCallbackValues = new Dictionary<int, Node>();
            var recordParameters = new HashSet<int>();
            var callbackTargets = new HashSet<int>();
            var typedCallbackArrayParameters = new HashSet<int>();
            var ignoredCallbackParameterTypes = new Dictionary<int, int[]>();
            var voidCallbackTargets = new HashSet<int>();
            var callbackCalls = new Dictionary<int, Node>();
            var callbackSignatureCalls = new Dictionary<int, int>();
            var callbackNameValues = new Dictionary<int, Node>();
            var fixedCallbackCalls = new Dictionary<int, Node>();
            var fixedCallbackFields = new Dictionary<int, Node>();
            var arrayCallbackFields = new Dictionary<int, Node[]>();
            var arrayCallbackCalls = new Dictionary<int, Node[]>();
            var unusedMethods = new HashSet<int>();
            var unusedMethodBodies = new HashSet<int>();
            var privateBrandMarkers = brands.Count == 0 ? null : List(fieldBody.children)
                .Select(N).Where(field => brands.Contains(field.symbol)).Select(field => field.fourth)
                .Concat(List(klass.children).Select(N).Where(PrivateMethod).Select(method => method.right))
                .ToHashSet();
            bool canOmitMembers = !beforeRegExp && !ownedArrayLayoutsOnly && !hasEval &&
                returningFactory == 0 && baseDefinition == null;
            var classMemberNames = canOmitMembers ? List(klass.children).Select(member => N(member).name).ToHashSet() : null;
            if (canOmitMembers)
            {
                // The class and receiver use checks below still have to rule
                // out computed access, reflection and escaping instances.
                var fieldNames = List(fieldBody.children).Select(field => N(field).name).ToHashSet();
                var methodCandidates = new List<(int Name, int Brand, int[] Bodies)>();
                HashSet<int> inlineFunctions = null;
                ILookup<int, int> nestedBodies = null;
                foreach (int member in List(klass.children))
                {
                    var property = N(member);
                    if (property is not { kind: NodeKind.Property, constant: false, name: not 0, left: not 0,
                        third: 0, children: 0 }) continue;
                    bool isPrivate = PrivateMethod(property);
                    if (!isPrivate && (property.right != 0 || property.fourth != 0 || property.symbol != 0 ||
                        fieldNames.Contains(property.name))) continue;
                    int method = SoleFunction(property.left);
                    if (method != 0 && N(method) is { right: 0, internal_continuation: false } function &&
                        !names.Contains(function.symbol) && OmissionBodies(method) is {} bodies)
                        methodCandidates.Add((property.name, property.symbol, bodies));
                }
                var owners = methodCandidates.SelectMany(candidate => candidate.Bodies.Select(body => (body, candidate.Bodies[0])))
                    .ToDictionary(pair => pair.body, pair => pair.Item2);
                var callees = methodCandidates.SelectMany(candidate => (candidate.Brand == 0
                        ? MemberAccesses(candidate.Name).Where(CanCallMethod)
                        : names[candidate.Brand].Where(reference => !PrivateBrandDeclaration(reference)))
                    .Select(access => (Caller: owners.GetValueOrDefault(UniqueEnclosingFunction(access)), Callee: candidate.Bodies[0])))
                    .ToLookup(use => use.Caller, use => use.Callee);
                var reachable = new HashSet<int>();
                var pending = new Queue<int>(callees[0]);
                while (pending.TryDequeue(out int method))
                    if (reachable.Add(method))
                        foreach (int callee in callees[method]) pending.Enqueue(callee);
                foreach (var candidate in methodCandidates.Where(candidate => !reachable.Contains(candidate.Bodies[0])))
                {
                    unusedMethods.Add(candidate.Bodies[0]);
                    if (candidate.Brand != 0 || candidate.Bodies.Length > 1)
                        unusedMethodBodies.UnionWith(candidate.Bodies);
                }

                // Ordinary methods can only be bound as direct callees. The
                // receiver audit still rejects other observations of a method.
                bool CanCallMethod(int access) => incoming[access] != 1 ||
                    N(Parent(access)) is { kind: NodeKind.Call } call && call.left == access;

                int[] OmissionBodies(int method)
                {
                    if (incoming[method] != 1) return null;
                    if (!HasNestedFunctions(method)) return [method];
                    inlineFunctions ??= MlirCapturePlan.ClosedInlineFunctions(c, names, functionValues, incoming);
                    nestedBodies ??= List(c.functions)
                        .Concat(functionValues.SelectMany(group => group).Select(value => N(value).left))
                        .Where(id => id != 0 && N(id).kind == NodeKind.Function).Distinct()
                        .ToLookup(id => CallbackOwner(Parent(id), c, captures));

                    var bodies = new List<int> { method };
                    for (int index = 0; index < bodies.Count; index++)
                        foreach (int child in nestedBodies[bodies[index]])
                        {
                            int value = Parent(child);
                            if (!inlineFunctions.Contains(child) ||
                                N(value) is not { kind: NodeKind.FunctionValue } creation || creation.left != child ||
                                UniqueEnclosingFunction(value) != bodies[index]) return null;
                            bodies.Add(child);
                        }
                    return bodies.Count > 1 ? bodies.ToArray() : null;
                }
            }
            int UniqueEnclosingFunction(int access)
            {
                syntaxOwner ??= UniqueSyntaxOwners(c, captures.Parents, incoming);
                return syntaxOwner(access);
            }
            bool PrivateMethod(Node property) => brands.Contains(property.symbol) &&
                IsName(property.right, property.symbol) && Marker(property.fourth, "1");
            bool PrivateBrandDeclaration(int reference) =>
                incoming[reference] == 1 && privateBrandMarkers?.Contains(reference) == true;
            foreach (int fieldId in List(fieldBody.children))
            {
                var field = N(fieldId);
                if (field.kind != NodeKind.ClassField || !IsName(field.left, receiverSymbol) ||
                    field.right == 0 && !(klass.right != 0 || nominal && (linked.Fields.ContainsKey((nominalSymbol, field.name)) ||
                        linked.ExternalRecordFields.ContainsKey((nominalSymbol, field.name))))) return;
                if (field.fourth != 0)
                {
                    if (!brands.Contains(field.symbol) || !IsName(field.fourth, field.symbol) || !Marker(field.third, "1") ||
                        !Marker(field.right, "undefined") || !initialBrands.Add(field.symbol)) return;
                    continue;
                }
                if (field.third != 0 || field.name == 0 || publicMethods.ContainsKey(field.name)) return;
                if (nominal && linked.Fields.TryGetValue((nominalSymbol, field.name), out var link))
                {
                    if (!IsFieldName(field.name) || field.right != 0 && UsesFieldReceiver(field.right) ||
                        !fields.TryAdd(field.name, link.Field)) return;
                    continue;
                }
                if (linked.ExternalRecordFields.TryGetValue((nominalSymbol, field.name), out var external))
                {
                    if (!IsFieldName(field.name) || !fields.TryAdd(field.name, external)) return;
                    continue;
                }
                var initializer = N(field.right);
                if (initializer.kind == NodeKind.Construct && N(initializer.left) is { kind: NodeKind.Name } targetClass &&
                    declarations[targetClass.symbol].Count() == 1)
                {
                    int dependency = declarations[targetClass.symbol].Single().Key;
                    if (candidateIds.Contains(dependency)) SelectCandidate(dependency);
                    if (unclaimedClassFieldConstructions.Contains(field.right) &&
                        Constructions.TryGetValue(field.right, out var child) &&
                        publicInstanceMethods.ContainsKey(child.ClassSymbol))
                    {
                        if (!IsFieldName(field.name) || UsesFieldReceiver(field.right) ||
                            !fields.TryAdd(field.name, new(field.name, field.right, null, Nested: child.Fields)))
                            return;
                        classFields.Add(field.name, child.ClassSymbol);
                        continue;
                    }
                }
                if (!beforeRegExp && !ownedArrayLayoutsOnly && !hasEval &&
                    initializer.kind == NodeKind.Name && captures.RootFunctions.TryGetValue(initializer.symbol, out var target))
                {
                    if (target is not { left: not 0, right: 0, fourth: 0, internal_continuation: false } ||
                        captures.WrittenFunctions.Contains(target.symbol) || declarations.Contains(target.symbol) ||
                        functionValues.Contains(target.symbol) || incoming[field.right] != 1 || Parent(field.right) != fieldId ||
                        !IsFieldName(field.name) || InheritedObjectProperty(field.name, c) || fields.ContainsKey(field.name) ||
                        !List(target.children).Select(N).All(OrdinaryForwardingParameter)) return;
                    publicMethods.Add(field.name, get_symbol(target.symbol, c).function);
                    functionInitializers.Add(field.right);
                    continue;
                }
                if (c.ClassArrayFieldHints.TryGetValue(fieldId, out var family))
                {
                    if (!ownedArrayLayoutsOnly || hasEval || !IsFieldName(field.name) ||
                        !Marker(field.right, "undefined") && !PureArrayInitializer(initializer)) return;
                    var arrayField = new Field(field.name, field.right, MlirCapturePlan.OwnedArrayStorage(family), ArraySlot: fieldId);
                    if (!fields.TryAdd(field.name, arrayField)) return;
                    arrayFields.Add(arrayField);
                    continue;
                }
                if (!beforeRegExp && !ownedArrayLayoutsOnly && !hasEval &&
                    initializer is { kind: NodeKind.Array, left: 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    incoming[field.right] == 1 && Parent(field.right) == fieldId && IsFieldName(field.name))
                {
                    int member = CompilerFunctions.field(closedInstanceType != 0
                        ? closedInstanceType : N(klass.fourth).type, field.name, c);
                    if (member != 0 && get_type(get_field(member, c).type, c) is
                        { kind: TypeKind.Array, element: not 0 } arrayType)
                    {
                        string arrayStorage = get_type(arrayType.element, c).kind switch
                        {
                            TypeKind.Number => MlirCapturePlan.NumericArrayStorage,
                            TypeKind.String => MlirCapturePlan.StringArrayStorage,
                            _ => null
                        };
                        if (arrayStorage != null)
                        {
                            if (!fields.TryAdd(field.name, new(field.name, field.right, arrayStorage))) return;
                            ordinaryArrayLiterals.Add((field.right, arrayStorage));
                            continue;
                        }
                    }
                }
                if (!beforeRegExp && !ownedArrayLayoutsOnly && !hasEval && EmptyRecordListLiteral(initializer) &&
                    incoming[field.right] == 1 && Parent(field.right) == fieldId && IsDeclaredRecordList(field.name))
                {
                    if (!IsFieldName(field.name) || !fields.TryAdd(field.name, new(field.name, field.right, "!tsnet.clr_record_list")))
                        return;
                    recordListInitializers.Add(field.name, 0);
                    continue;
                }
                if (!hasEval && (field.right == 0 || initializer.kind == NodeKind.Undefined && Marker(field.right, "undefined")))
                {
                    if (canOmitMembers && IsFieldName(field.name) && !classMemberNames.Contains(field.name) &&
                        MemberAccesses(field.name).All(access =>
                        {
                            int owner = UniqueEnclosingFunction(access);
                            return unusedMethods.Contains(owner) || unusedMethodBodies.Contains(owner);
                        }))
                        continue;
                    int declaredField = declaredInstanceType == 0 ? 0 : CompilerFunctions.field(declaredInstanceType, field.name, c);
                    int callbackSignature = declaredField == 0 ? 0 : get_field(declaredField, c).callbackSignature;
                    if (declaredField != 0 && get_field(declaredField, c).optional)
                    {
                        var declaredFieldType = get_type(get_field(declaredField, c).type, c);
                        string optionalStorage = callbackSignature != 0 ? "!tsnet.clr_delegate" :
                            declaredFieldType.kind switch
                            {
                                TypeKind.Number => "!tsnet.number",
                                TypeKind.Boolean => "!tsnet.optional_boolean",
                                TypeKind.String => "!tsnet.optional_string",
                                TypeKind.Any when (declaredFieldType.flags & TypeFlags.OptionalString) != 0 => "!tsnet.optional_string",
                                TypeKind.Any or TypeKind.Unknown or TypeKind.Shape or TypeKind.Array or TypeKind.RecordUnion => "!tsnet.value",
                                _ => null
                            };
                        if (optionalStorage != null)
                        {
                            if (!IsFieldName(field.name) || !fields.TryAdd(field.name,
                                new(field.name, field.right, optionalStorage, Optional: true)
                                {
                                    CallbackSignatureType = callbackSignature
                                })) return;
                            continue;
                        }
                    }
                    if (declaredField != 0 && !get_field(declaredField, c).optional)
                    {
                        var declaredFieldType = get_type(get_field(declaredField, c).type, c);
                        string undefinedStorage = declaredFieldType.kind switch
                        {
                            TypeKind.Number => "!tsnet.number",
                            TypeKind.Boolean => "!tsnet.optional_boolean",
                            TypeKind.String => "!tsnet.optional_string",
                            _ => null
                        };
                        if (undefinedStorage != null)
                        {
                            if (!IsFieldName(field.name) || !fields.TryAdd(field.name,
                                new(field.name, field.right, undefinedStorage))) return;
                            continue;
                        }
                    }
                    if (callbackSignature != 0 && get_field(declaredField, c).optional == false)
                    {
                        if (!IsFieldName(field.name) || !fields.TryAdd(field.name,
                            new(field.name, 0, "!tsnet.clr_delegate") { CallbackSignatureType = callbackSignature })) return;
                        continue;
                    }
                    if (!IsFieldName(field.name) || !fields.TryAdd(field.name, new(field.name, field.right, null))) return;
                    uninitializedFields.Add(field.name);
                    continue;
                }
                if (initializer.kind == NodeKind.Name && factoryParameters.TryGetValue(initializer.symbol, out string capturedStorage))
                {
                    if (!IsFieldName(field.name) || incoming[field.right] != 1 || !parameterReads.Add(field.right) ||
                        !fields.TryAdd(field.name, new(field.name, field.right, capturedStorage, FactoryParameter: initializer.symbol)))
                        return;
                    continue;
                }
                if (!beforeRegExp && !ownedArrayLayoutsOnly && !hasEval && initializer.kind == NodeKind.Call &&
                    initializer.left != 0 && N(initializer.left) is { kind: NodeKind.Name } closureFactory &&
                    RecordResults.TryGetValue(ClosureFactorySymbol(closureFactory.symbol), out var closureRecord) &&
                    closureRecord.Any(member => member.MethodSymbol != 0) && incoming[field.right] == 1 &&
                    Parent(field.right) == fieldId)
                {
                    if (!IsFieldName(field.name) || !fields.TryAdd(field.name,
                        new(field.name, field.right, null, Nested: closureRecord))) return;
                    continue;
                }
                if (captures.TextDecoderConstructions.Contains(field.right))
                {
                    if (!IsFieldName(field.name) || incoming[field.right] != 1 ||
                        !fields.TryAdd(field.name, new(field.name, field.right, MlirCapturePlan.TextDecoderStorage)))
                        return;
                    continue;
                }
                string storage = get_type(initializer.type, c).kind switch
                {
                    TypeKind.Number => "f64", TypeKind.Boolean => "i1", TypeKind.String => "!tsnet.string", _ => null
                };
                Field[] nested = initializer.kind == NodeKind.Object ? LiteralFields(field.right, c, allowNested: true,
                    leafStorage: LateRegExpStorage, recordReference: (reference, remaining) =>
                    {
                        var source = N(reference);
                        if (remaining <= 0 || source.kind != NodeKind.Name ||
                            !captures.StaticRecordBindings.TryGetValue(source.symbol, out var record)) return null;
                        foreach (var member in record.Where(member => member.Storage == MlirCapturePlan.RegExpStorage))
                            payloadRegExpInputs.Add(member.Initializer);
                        return record;
                    }) :
                    initializer.kind == NodeKind.Name && captures.StaticRecordBindings.TryGetValue(initializer.symbol, out var staticRecord)
                        ? staticRecord : null;
                if (initializer.kind == NodeKind.Name && nested != null)
                    foreach (var member in nested.Where(member => member.Storage == MlirCapturePlan.RegExpStorage))
                        payloadRegExpInputs.Add(member.Initializer);
                if (!IsFieldName(field.name) || (nested == null
                    ? storage == null || !scalar_class_literal(field.right, get_type(initializer.type, c).kind, c)
                    : initializer.kind == NodeKind.Object && !RegisterPayloadLiteral(field.right, nested))) return;
                if (!fields.TryAdd(field.name, new(field.name, field.right, storage, nested))) return;
            }
            if (!initialBrands.SetEquals(brands)) return;
            if (factoryParameters.Keys.Any(symbol => !names[symbol].All(parameterReads.Contains))) return;
            int constructorId = 0, argumentCount = 0, requiredArgumentCount = 0, constructorBody = 0, constructorReceiver = 0;
            CallbackRouting? routing = null;
            var assignments = new List<Assignment>();
            var provedCallbackFallbacks = new HashSet<int>();
            var closedScalarParameters = new Dictionary<int, TypeKind>();
            var linkedConstructorWrites = new HashSet<int>();
            if (klass.right != 0)
            {
                constructorId = SoleFunction(klass.right);
                if (constructorId == 0) return;
                var constructor = N(constructorId);
                if (constructor.fourth == 0 || constructor.fourth != constructor.children || constructor.third != 0 ||
                    N(constructor.fourth).name != 0 || constructor.left == 0 || N(constructor.left).kind != NodeKind.Block) return;
                int thisSymbol = N(constructor.fourth).symbol;
                routing = FindConstructorCallbackRouting(c, constructor, incoming);
                var constructorStatements = List(N(constructor.left).children).ToArray();
                var retainedOptionReads = new HashSet<int>();
                foreach (int statement in constructorStatements)
                {
                    var expression = N(statement);
                    if (expression.kind != NodeKind.Expression) continue;
                    var assignment = N(expression.left);
                    if (!MlirCapturePlan.PlainAssignment(assignment, c)) continue;
                    var target = N(assignment.left);
                    if (target is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                        !uninitializedFields.Contains(target.name) ||
                        N(target.left) is not { kind: NodeKind.ResolveThis, constant: false } receiver ||
                        !IsName(receiver.left, thisSymbol)) continue;
                    int reference = RetainedOptionReference(assignment.right);
                    if (reference != 0) retainedOptionReads.Add(N(reference).symbol);
                }
                var parameters = new Dictionary<int, (int Position, string Storage, bool Optional)>();
                bool hasOptionalParameters = false;
                foreach (int parameter in List(N(constructor.fourth).next))
                {
                    var param = N(parameter);
                    int linkedClass = LinkedClassParameters.GetValueOrDefault(param.symbol);
                    TypeKind? closedCopy = get_type(param.type, c).kind == TypeKind.Any
                        ? ClosedCopyKind(param.symbol) : null;
                    string storage = linkedClass != 0 ? LinkedClassStorage(linkedClass) :
                        c.ArrayParameterHints.TryGetValue(parameter, out var arrayFamily)
                        ? MlirCapturePlan.OwnedArrayStorage(arrayFamily) : closedCopy is {} copyKind
                        ? copyKind switch { TypeKind.Number => "!tsnet.number", TypeKind.Boolean => "!tsnet.optional_boolean",
                            TypeKind.String => "!tsnet.optional_string", _ => null }
                        : get_type(param.type, c).kind switch
                    {
                        TypeKind.Number => "!tsnet.number", TypeKind.Boolean => "!tsnet.optional_boolean",
                        TypeKind.String => "!tsnet.optional_string",
                        TypeKind.Shape or TypeKind.Any => RecordParameter(param.symbol) ||
                            ConstructorRecordParameter(param.symbol) || retainedOptionReads.Contains(param.symbol)
                            ? "!tsnet.clr_record" : "!tsnet.clr_delegate",
                        _ => null
                    };
                    if (param.kind != NodeKind.Variable || param.right != 0 || param.third != 0 || param.fourth != 0 ||
                        param.constant && storage is not ("!tsnet.number" or "!tsnet.optional_boolean" or "!tsnet.clr_record") &&
                            (storage != "!tsnet.clr_delegate" || param.left != 0) ||
                        !param.constant && param.left != 0 ||
                        storage == null || !parameters.TryAdd(param.symbol, (argumentCount++, storage, param.constant)))
                        return;
                    if (storage == "!tsnet.clr_record") recordParameters.Add(param.symbol);
                    if (closedCopy is {} inferred && linkedClass == 0 && !c.ArrayParameterHints.ContainsKey(parameter))
                        closedScalarParameters[argumentCount - 1] = inferred;
                    if (param.constant) hasOptionalParameters = true;
                    else requiredArgumentCount = argumentCount;
                }
                TypeKind? ClosedCopyKind(int symbol)
                {
                    if (closedInstanceType == 0 || names[symbol].Count() != 1 ||
                        captures.Captured.Contains(symbol)) return null;
                    int reference = names[symbol].Single();
                    int useId = Parent(reference);
                    if (useId == 0 || N(useId) is not { kind: NodeKind.Assign, left: not 0 } assignment ||
                        !HasOp(assignment, "=") || assignment.right != reference ||
                        N(assignment.left) is not { kind: NodeKind.Property, left: not 0 } target ||
                        N(target.left) is not { kind: NodeKind.ResolveThis, constant: false } receiver ||
                        !IsName(receiver.left, thisSymbol)) return null;
                    int member = CompilerFunctions.field(closedInstanceType, target.name, c);
                    if (member == 0) return null;
                    TypeKind kind = get_type(get_field(member, c).type, c).kind;
                    return kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String ? kind : null;
                }
                var copies = new List<(int Field, int Argument, string Storage, int Store, int Parameter, bool Optional)>();
                bool onlyCopies = true;
                foreach (int statement in constructorStatements) onlyCopies &= FindCopy(statement);
                if (staticCallbackFields.Count != 0 && !onlyCopies) return;
                if (closedScalarParameters.Count != 0 &&
                    (arrayFields.Count != 0 || recordParameters.Count != 0 || hasOptionalParameters || !onlyCopies)) return;
                if (arrayFields.Count == 0 && recordParameters.Count == 0 && !hasOptionalParameters && onlyCopies)
                {
                    foreach (var (name, argument, parameterStorage, _, _, optionalParameter) in copies)
                    {
                        var field = fields[name];
                        bool uninitialized = uninitializedFields.Remove(name);
                        if (parameterStorage == "!tsnet.clr_delegate")
                        {
                            if ((!uninitialized && field.CallbackSignatureType == 0) ||
                                !callbackFields.TryAdd(name, (argument, 0, 0, optionalParameter || field.Optional))) return;
                        }
                        else if (!uninitialized && OptionalClassScalar(field.Storage) != parameterStorage) return;
                        fields[name] = field with { Storage = parameterStorage, Optional = optionalParameter || field.Optional };
                        assignments.Add(new(name, argument));
                    }
                }
                else
                {
                    if (hasEval) return;
                    valueReturningFunctions ??= ValueReturningFunctions(c, captures);
                    if (valueReturningFunctions.Contains(constructorId)) return;
                    foreach (var (name, argument, storage, store, parameter, optional) in copies)
                    {
                        if (storage != "!tsnet.clr_delegate") continue;
                        int copiedRead = captures.ConstructorCallbackFallbacks.TryGetValue(N(store).right, out var fallback)
                            ? fallback.ParameterRead : N(store).right;
                        if (!names[parameter].Where(read => routing?.Names.Contains(read) != true &&
                            !captures.InDeadBranch(read, c, incoming)).SequenceEqual([copiedRead]) ||
                            captures.Captured.Contains(parameter) || captures.TypedCallbackBindings.ContainsKey(parameter) ||
                            !(uninitializedFields.Remove(name) || fields[name].CallbackSignatureType != 0) ||
                            !callbackFields.TryAdd(name, (argument, store, parameter, optional)))
                            return;
                        fields[name] = fields[name] with { Storage = storage, Optional = optional || fields[name].Optional };
                    }
                    foreach (var (name, field) in fields.ToArray())
                    {
                        if (nominal && linked.Fields.ContainsKey((nominalSymbol, name))) continue;
                        string storage = field.Storage;
                        if (uninitializedFields.Remove(name))
                        {
                            int member = CompilerFunctions.field(closedInstanceType != 0
                                ? closedInstanceType : N(klass.fourth).type, name, c);
                            if (member == 0) return;
                            storage = get_type(get_field(member, c).type, c).kind switch
                            {
                                TypeKind.Number => "f64", TypeKind.Boolean => "i1", TypeKind.String => "!tsnet.string", _ => null
                            };
                            if (storage == null)
                            {
                                if (klass.third == 0 && get_type(get_field(member, c).type, c) is
                                    { kind: TypeKind.Array, element: not 0 } declaredArray &&
                                    ConstructorFieldWrites(name).ToArray() is [int arrayWrite] &&
                                    constructorStatements.Length != 0 &&
                                    ConstructorOnlyHasSafeWritesBefore(arrayWrite, name) &&
                                    N(arrayWrite).right is int arrayLiteral and not 0 &&
                                    N(arrayLiteral) is { kind: NodeKind.Array, left: 0, right: 0,
                                        third: 0, fourth: 0, children: 0, constant: false } &&
                                    incoming[arrayLiteral] == 1 && Parent(arrayLiteral) == arrayWrite)
                                {
                                    string arrayStorage = get_type(declaredArray.element, c).kind switch
                                    {
                                        TypeKind.Number => MlirCapturePlan.NumericArrayStorage,
                                        TypeKind.String => MlirCapturePlan.StringArrayStorage,
                                        _ => null
                                    };
                                    if (arrayStorage != null)
                                    {
                                        fields[name] = field with { Storage = arrayStorage };
                                        constructorArrayStores.Add(arrayWrite);
                                        ordinaryArrayLiterals.Add((arrayLiteral, arrayStorage));
                                        continue;
                                    }
                                }
                                foreach (int candidate in ConstructorFieldWrites(name))
                                {
                                    if (FindClassListAttachment(candidate, name) is not {} attachment) continue;
                                    recordListInitializers.Add(name, candidate);
                                    constructorListAttachments.Add(name, attachment);
                                    fields[name] = field with { Storage = AttachedListType(-N(candidate).right) };
                                    break;
                                }
                                if (constructorListAttachments.ContainsKey(name)) continue;
                                if (IsDeclaredRecordList(name) &&
                                    ConstructorFieldWrites(name).FirstOrDefault(EmptyRecordListStore) is not 0 and var listWrite)
                                {
                                    recordListInitializers.Add(name, listWrite);
                                    fields[name] = field with { Storage = "!tsnet.clr_record_list" };
                                    continue;
                                }
                                var (nested, write) = ConstructorRecordField(name, get_field(member, c).type);
                                if (nested == null) return;
                                fields[name] = field with { Nested = nested };
                                constructorRecordFields.Add(name, write);
                                uninitializedFields.Remove(name);
                                continue;
                            }
                        }
                        if (field.Nested == null)
                            fields[name] = field with { Storage = DefinedConstructorScalar(name, storage)
                                ? storage : OptionalClassScalar(storage) };
                    }
                    constructorBody = constructor.symbol;
                    constructorReceiver = thisSymbol;
                }
                if (parameters.Values.Any(parameter => parameter.Storage == "!tsnet.clr_delegate" &&
                    !callbackFields.Values.Any(callback => callback.Argument == parameter.Position))) return;
                if (routing is {} route && (!recordParameters.Contains(route.OptionsParameter) ||
                    !callbackFields.Values.Any(callback => callback.Parameter == route.CallbackParameter))) return;
                bool FindCopy(int statement)
                {
                    var expression = N(statement);
                    if (expression.kind != NodeKind.Expression || expression.left == 0) return false;
                    var assignment = N(expression.left);
                    if (assignment.kind != NodeKind.Assign || !HasOp(assignment, "=") || assignment.left == 0 || assignment.right == 0)
                        return false;
                    var left = N(assignment.left);
                    int copiedRead = assignment.right;
                    bool fallback = captures.ConstructorCallbackFallbacks.TryGetValue(assignment.right, out var candidate);
                    if (fallback)
                    {
                        if (candidate.Declaration != id || candidate.Store != expression.left ||
                            candidate.FieldName != left.name) return false;
                        copiedRead = candidate.ParameterRead;
                    }
                    var right = N(copiedRead);
                    if (left.kind != NodeKind.Property || left.left == 0 || left.right != 0 || left.fourth != 0 ||
                        !fields.ContainsKey(left.name)) return false;
                    var staticTarget = StaticMethodValueTarget(copiedRead);
                    int staticSignature = CompilerFunctions.field(declaredInstanceType, left.name, c) is var staticMember &&
                        staticMember != 0 ? get_field(staticMember, c).callbackSignature : 0;
                    bool staticFieldLayoutMatches = staticSignature != 0 &&
                        (uninitializedFields.Contains(left.name) || fields[left.name].CallbackSignatureType == staticSignature);
                    if (staticTarget.symbol != 0 && staticSignature != 0 &&
                        StaticDelegateSignature(staticTarget, staticSignature) &&
                        staticMethodValues.TryAdd(copiedRead, (nominalSymbol, staticTarget)) &&
                        staticCallbackFields.TryAdd(left.name, (copiedRead, staticTarget, staticSignature)) &&
                        callbackFields.TryAdd(left.name, (-1, expression.left, 0, false)) &&
                        staticFieldLayoutMatches &&
                        N(left.left) is { kind: NodeKind.ResolveThis, constant: false, left: not 0 } methodValueReceiver &&
                        IsName(methodValueReceiver.left, thisSymbol))
                    {
                        fields[left.name] = fields[left.name] with
                        {
                            Initializer = copiedRead,
                            Storage = "!tsnet.clr_delegate",
                            CallbackSignature = staticTarget,
                            CallbackSignatureType = staticSignature
                        };
                        uninitializedFields.Remove(left.name);
                        return true;
                    }
                    if (staticMethodValues.TryGetValue(copiedRead, out var staticValue) &&
                        staticValue.ClassSymbol == nominalSymbol &&
                        N(left.left) is { kind: NodeKind.ResolveThis, constant: false, left: not 0 } staticReceiver &&
                        IsName(staticReceiver.left, thisSymbol) &&
                        CompilerFunctions.field(declaredInstanceType, left.name, c) is var declaredField && declaredField != 0 &&
                        get_field(declaredField, c).callbackSignature is var signature &&
                        StaticDelegateSignature(staticValue.Method, signature) &&
                        (uninitializedFields.Contains(left.name) || fields[left.name].CallbackSignatureType == signature) &&
                        staticCallbackFields.TryAdd(left.name, (copiedRead, staticValue.Method, signature)) &&
                        callbackFields.TryAdd(left.name, (-1, expression.left, 0, false)))
                    {
                        fields[left.name] = fields[left.name] with
                        {
                            Initializer = copiedRead,
                            Storage = "!tsnet.clr_delegate",
                            CallbackSignature = staticValue.Method,
                            CallbackSignatureType = signature
                        };
                        return true;
                    }
                    if (right.kind != NodeKind.Name || !parameters.TryGetValue(right.symbol, out var parameter)) return false;
                    if (fallback && (parameter.Storage != "!tsnet.clr_delegate" || parameter.Optional)) return false;
                    var resolve = N(left.left);
                    if (resolve.kind != NodeKind.ResolveThis || resolve.constant || !IsName(resolve.left, thisSymbol)) return false;
                    if (fallback) provedCallbackFallbacks.Add(assignment.right);
                    copies.Add((left.name, parameter.Position, parameter.Storage, expression.left, right.symbol, parameter.Optional));
                    if (parameter.Storage.StartsWith("!tsnet.clr_class<", StringComparison.Ordinal))
                        linkedConstructorWrites.Add(expression.left);
                    return true;
                }

                IEnumerable<int> ConstructorFieldWrites(int name)
                {
                    foreach (int statement in constructorStatements)
                    {
                        var expression = N(statement);
                        if (expression.kind != NodeKind.Expression || incoming[expression.left] != 1) continue;
                        var assignment = N(expression.left);
                        if (!MlirCapturePlan.PlainAssignment(assignment, c) ||
                            N(assignment.left) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } property ||
                            property.name != name ||
                            N(property.left) is not { kind: NodeKind.ResolveThis, constant: false } receiver ||
                            !IsName(receiver.left, thisSymbol)) continue;
                        yield return expression.left;
                    }
                }

                bool ConstructorOnlyHasSafeWritesBefore(int write, int fieldName)
                {
                    int position = Array.IndexOf(constructorStatements, Parent(write));
                    if (position < 0) return false;
                    return constructorStatements.Take(position).All(statement =>
                    {
                        if (captures.ConstructorGuardStatements.Contains(statement)) return true;
                        Node expression = N(statement);
                        if (expression.kind != NodeKind.Expression || expression.left == 0) return false;
                        Node assignment = N(expression.left);
                        if (!MlirCapturePlan.PlainAssignment(assignment, c) || !HasOp(assignment, "=") ||
                            assignment.left == 0 || assignment.right == 0 ||
                            N(assignment.left) is not { kind: NodeKind.Property, left: not 0,
                                right: 0, third: 0, fourth: 0, children: 0 } target ||
                            target.name == fieldName || !fields.ContainsKey(target.name) ||
                            N(target.left) is not { kind: NodeKind.ResolveThis, constant: false } receiver ||
                            !IsName(receiver.left, thisSymbol)) return false;
                        if (copies.Any(copy => copy.Store == expression.left)) return true;
                        Node value = N(assignment.right);
                        if (value is { kind: NodeKind.Array, left: 0, right: 0, third: 0,
                            fourth: 0, children: 0 }) return true;
                        if (value.type == 0) return false;
                        TypeKind literalKind = get_type(value.type, c).kind;
                        return literalKind is (TypeKind.Number or TypeKind.Boolean or TypeKind.String) &&
                            scalar_class_literal(assignment.right, literalKind, c);
                    });
                }

                bool DefinedConstructorScalar(int name, string storage)
                {
                    if (klass.third != 0 || storage != "f64" ||
                        List(fieldBody.children).Any(id => N(id).right != 0 &&
                            !Marker(N(id).right, "undefined")) ||
                        ConstructorFieldWrites(name).ToArray() is not [int write]) return false;
                    int position = Array.IndexOf(constructorStatements, Parent(write));
                    int valueId = N(write).right;
                    if (position < 0 || valueId == 0) return false;
                    if (!scalar_class_literal(valueId, TypeKind.Number, c)) return false;
                    return constructorStatements.Take(position).All(statement =>
                    {
                        var expression = N(statement);
                        if (expression.kind != NodeKind.Expression || expression.left == 0) return false;
                        var assignment = N(expression.left);
                        if (!MlirCapturePlan.PlainAssignment(assignment, c) || !HasOp(assignment, "=") ||
                            assignment.right == 0 || assignment.left == 0 ||
                            N(assignment.left) is not { kind: NodeKind.Property, left: not 0,
                                right: 0, third: 0, fourth: 0, children: 0 } target ||
                            target.name == name || !fields.ContainsKey(target.name) ||
                            N(target.left) is not { kind: NodeKind.ResolveThis, constant: false } receiver ||
                            !IsName(receiver.left, thisSymbol)) return false;
                        var rhs = N(assignment.right);
                        if (rhs is { kind: NodeKind.Array, left: 0, right: 0, third: 0,
                            fourth: 0, children: 0 }) return true;
                        return rhs.type != 0 && scalar_class_literal(assignment.right,
                            get_type(rhs.type, c).kind, c);
                    });
                }

                (Field[] Layout, int Write) ConstructorRecordField(int name, int declaredType)
                {
                    foreach (int write in ConstructorFieldWrites(name))
                    {
                        var assignment = N(write);
                        if (assignment.right != 0 && N(assignment.right) is { kind: NodeKind.Call, left: not 0 } closureCall &&
                            N(closureCall.left) is { kind: NodeKind.Name } closureFactory &&
                            baseDefinition == null && klass.third == 0 &&
                            RecordResults.TryGetValue(ClosureFactorySymbol(closureFactory.symbol), out var closureLayout) &&
                            closureLayout.Any(member => member.MethodSymbol != 0) &&
                            closureLayout.Where(member => member.MethodSymbol != 0).All(member =>
                                ClosedClosureObjectMethods.Contains(member.MethodSymbol)))
                        {
                            if (closureCall.type == declaredType)
                                return (closureLayout, write);
                        }
                        if (N(assignment.right).kind == NodeKind.Object)
                            return (ConstructorPayloadLayout(assignment.right, declaredType, name), write);
                        if (N(assignment.right) is { kind: NodeKind.Name } recordParameter &&
                            parameters.TryGetValue(recordParameter.symbol, out var recordArgument) &&
                            recordArgument.Storage == "!tsnet.clr_record" && !recordArgument.Optional &&
                            ConstructorRecordParameterLayout(recordParameter.symbol, declaredType, name) is {} parameterLayout)
                        {
                            return (parameterLayout, write);
                        }
                        int reference = RetainedOptionReference(assignment.right);
                        if (reference == 0) continue;
                        int symbol = N(reference).symbol;
                        if (!parameters.TryGetValue(symbol, out var parameter) ||
                            parameter.Storage != "!tsnet.clr_record" || !parameter.Optional ||
                            declarations[symbol].Count() != 1 || captures.Captured.Contains(symbol) ||
                            !names[symbol].Where(read => routing?.Names.Contains(read) != true).SequenceEqual([reference]))
                            return default;
                        var fallback = N(assignment.right);
                        var layout = ConstructorPayloadLayout(fallback.right, declaredType, name);
                        if (layout == null) return default;
                        retainedOptions.Add(assignment.right,
                            new(declarations[symbol].Single().Key, parameter.Position, reference, fallback.left, fallback.right, layout));
                        return (layout, write);
                    }
                    return default;
                }

                bool ConstructorRecordParameter(int symbol)
                {
                    foreach (int read in names[symbol])
                    {
                        int writeId = Parent(read);
                        var write = N(writeId);
                        if (write is not { kind: NodeKind.Assign, right: var source, left: not 0 } || source != read ||
                            !MlirCapturePlan.PlainAssignment(write, c) || incoming[writeId] != 1 ||
                            CallbackOwner(writeId, c, captures) != constructorId ||
                            N(write.left) is not { kind: NodeKind.Property, name: not 0, left: not 0,
                                right: 0, third: 0, fourth: 0, children: 0 } target) continue;
                        if (uninitializedFields.Contains(target.name) &&
                            N(target.left) is { kind: NodeKind.ResolveThis, constant: false, left: not 0 } receiver &&
                            IsName(receiver.left, thisSymbol))
                        {
                            int member = CompilerFunctions.field(N(klass.fourth).type, target.name, c);
                            if (member != 0 && get_type(get_field(member, c).type, c).kind == TypeKind.Shape)
                                return true;
                        }

                        if (N(target.left) is not { kind: NodeKind.Property, type: not 0 } nestedReceiver ||
                            !linked.Reads.TryGetValue(target.left, out var nestedClass) ||
                            !linked.ExternalRecordStores.Contains(writeId) ||
                            !linked.ExternalRecordFields.TryGetValue((nestedClass.Target, target.name), out var external) ||
                            external.Nested is not {} externalLayout) continue;
                        int nestedField = CompilerFunctions.field(nestedReceiver.type, target.name, c);
                        if (nestedField == 0 || get_type(get_field(nestedField, c).type, c).kind != TypeKind.Shape)
                            continue;
                        if (ConstructorRecordParameterLayout(symbol, get_field(nestedField, c).type, target.name) is {} parameterLayout &&
                            SameClosedRecordLayout(externalLayout, parameterLayout)) return true;
                    }
                    return false;
                }

                Field[] ConstructorRecordParameterLayout(int symbol, int declaredType, int ownerField)
                {
                    if (names[symbol].Count() != 1 || captures.Captured.Contains(symbol)) return null;
                    if (constructorId == 0 || N(constructorId).fourth == 0) return null;
                    int firstParameter = N(N(constructorId).fourth).next;
                    int position = Array.FindIndex(CallbackNodes(c, firstParameter).ToArray(),
                        parameter => N(parameter).symbol == symbol);
                    if (position < 0) return null;
                    Field[] layout = null;
                    var constructionSites = new List<int>();
                    foreach (int reference in names[nominalSymbol])
                    {
                        int use = Parent(reference);
                        if (use == 0 || N(use) is not { kind: NodeKind.Construct, left: var target } || target != reference)
                            return null;
                        constructionSites.Add(use);
                    }
                    if (constructionSites.Count == 0) return null;
                    foreach (int site in constructionSites)
                    {
                        var arguments = List(N(site).children).ToArray();
                        if (position >= arguments.Length || arguments[position] == 0 ||
                            N(arguments[position]).kind == NodeKind.Spread || N(arguments[position]).type == 0 ||
                            get_type(N(arguments[position]).type, c).kind != TypeKind.Shape) return null;
                        var input = ConstructorPayloadLayout(arguments[position], declaredType, ownerField);
                        if (input == null || layout != null && !SameClosedRecordLayout(layout, input)) return null;
                        layout ??= input;
                    }
                    if (layout == null) return null;
                    foreach (int site in constructionSites)
                    {
                        int argument = List(N(site).children).ElementAt(position);
                        if (!AcceptPayloadInput(argument, layout)) return null;
                    }
                    constructorRecordParameterLayouts[symbol] = layout;
                    return layout;
                }

                ListAttachment FindClassListAttachment(int write, int fieldName)
                {
                    int literal = EmptyAttachedListLiteral(N(write).right, c, incoming);
                    int statement = N(Parent(write)).next;
                    if (literal == 0 || statement == 0 || N(statement) is not { kind: NodeKind.Expression, left: not 0 } followed ||
                        incoming[statement] != 1 || incoming[followed.left] != 1 ||
                        !MlirCapturePlan.PlainAssignment(N(followed.left), c)) return null;
                    var assignment = N(followed.left);
                    var member = N(assignment.left);
                    if (member is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0,
                            fourth: 0, children: 0, constant: false } ||
                        !SafeAttachmentName(member.name, c) || incoming[assignment.left] != 1 || incoming[member.left] != 1 ||
                        N(member.left) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0,
                            fourth: 0, children: 0 } list || list.name != fieldName ||
                        N(list.left) is not { kind: NodeKind.ResolveThis, constant: false } receiver ||
                        !IsName(receiver.left, thisSymbol) ||
                        NullPrototypeRecordMapCall(assignment.right, c, ref incoming) == 0)
                        return null;
                    return new(literal, followed.left, assignment.left, []);
                }
            }
            if (uninitializedFields.Count != 0) return;
            var privateMethods = new Dictionary<int, int>();
            var staticGetters = new Dictionary<int, int>();
            var gettersRequiringErasure = new HashSet<int>();
            var staticMethods = new Dictionary<int, int>();
            var unsupportedStaticParameters = new HashSet<int>();
            var staticMethodsNeedingTypes = new HashSet<int>();
            var gettersNeedingTypes = new HashSet<int>();
            var methodReceivers = new Dictionary<int, int>();
            var baseMethods = new Dictionary<int, int>();
            var baseMethodSymbols = new HashSet<int>();
            var instanceGetters = new HashSet<int>();
            bool hasArrayMethodParameter = false;
            if (constructorBody != 0) methodReceivers.Add(constructorBody, constructorReceiver);
            var namedMembers = List(klass.children).Select(member => (member, inherited: false))
                .Concat(List(baseDefinition?.Class.children ?? 0).Select(member => (member, inherited: true)));
            foreach (var (methodId, inherited) in namedMembers)
            {
                var property = N(methodId);
                if (property.kind != NodeKind.Property || property.name == 0 ||
                    property.left == 0 || property.children != 0) return;
                int functionId = SoleFunction(property.left);
                if (functionId == 0) return;
                var fn = N(functionId);
                if (unusedMethods.Contains(functionId))
                {
                    if (PrivateMethod(property))
                    {
                        if (!privateMethods.TryAdd(property.symbol, functionId)) return;
                    }
                    else if (!publicMethods.TryAdd(property.name, functionId)) return;
                    continue;
                }
                int receiver = fn.fourth == 0 ? 0 : N(fn.fourth).symbol;
                var resultKind = get_type(fn.type, c).kind;
                bool scalar = resultKind is TypeKind.Number or TypeKind.Boolean or TypeKind.String;
                if (fn.third != 0 || fn.fourth != 0 && (fn.fourth != fn.children || N(fn.fourth).name != 0 || receiver == 0) ||
                    !methodReceivers.TryAdd(fn.symbol, receiver)) return;
                if (inherited && (property.constant || property.fourth != 0 || fn.right != 0 || fn.internal_continuation)) return;
                if (property.constant)
                {
                    if (returningFactory != 0 || hasEval || property.right != 0 || property.fourth != 0 ||
                        property.symbol != 0 || fn.fourth != 0 || fn.right != 0 || fn.internal_continuation ||
                        staticGetters.ContainsKey(property.name) || staticMethods.ContainsKey(property.name)) return;
                    if (property.third == 0)
                    {
                        var parameters = List(fn.children).ToArray();
                        if (baseDefinition != null) return;
                        if (!parameters.All(StaticParameter)) unsupportedStaticParameters.Add(functionId);
                        if (!scalar)
                        {
                            if (resultKind is not (TypeKind.Array or TypeKind.Any or TypeKind.Unknown)) return;
                            staticMethodsNeedingTypes.Add(fn.symbol);
                        }
                        if (ownedArrayLayoutsOnly && parameters.Any(c.ArrayParameterHints.ContainsKey))
                            hasArrayMethodParameter = true;
                        staticMethods.Add(property.name, functionId);
                        continue;
                    }
                    if (!Marker(property.third, "accessor") || !N(property.third).constant || fn.children != 0 ||
                        !staticGetters.TryAdd(property.name, fn.symbol)) return;
                    if (!scalar)
                    {
                        if (beforeRegExp && resultKind is TypeKind.Shape or TypeKind.Any or TypeKind.Unknown)
                            gettersNeedingTypes.Add(fn.symbol);
                        else
                            gettersRequiringErasure.Add(functionId);
                    }
                    continue;
                }
                int firstParameter = fn.fourth == 0 ? fn.children : N(fn.fourth).next;
                if (property.third != 0)
                {
                    if (hasEval || property.fourth != 0 || property.symbol != 0 || firstParameter != 0 ||
                        !Marker(property.third, "accessor") || !N(property.third).constant ||
                        !scalar || fn.right != 0 || fn.internal_continuation) return;
                    instanceGetters.Add(functionId);
                }
                bool structured = resultKind is TypeKind.Array or TypeKind.Shape;
                if (structured && (fn.right != 0 || fn.internal_continuation)) return;
                if (!scalar && !structured)
                {
                    // The frontend also uses Any for TypeScript's void annotation.
                    if (resultKind is not (TypeKind.Void or TypeKind.Any or TypeKind.Unknown) ||
                        fn.right != 0 || fn.internal_continuation) return;
                    valueReturningFunctions ??= ValueReturningFunctions(c, captures);
                    if (!valueReturningFunctions.Contains(functionId))
                        voidFunctions.Add(fn.symbol);
                }
                if (List(firstParameter).Select(N).Any(param => !RecordPatternParameter(param, c) &&
                    !HasClassDefault(param) && !ScalarLiteralDefault(param, c) && (param.kind != NodeKind.Variable ||
                    param.right != 0 || param.third != 0 ||
                    (param.left != 0 || param.constant && !CanOmitMethodParameter(param, c) &&
                        !OptionalRecordCandidate(param, c)) && !DefaultMethodOptions(param, c) && !EmptyArrayDefault(param, c))))
                    return;
                if (ownedArrayLayoutsOnly && !hasArrayMethodParameter && property.third == 0 &&
                    List(firstParameter).Any(c.ArrayParameterHints.ContainsKey) &&
                    List(firstParameter).Select(N).All(OrdinaryForwardingParameter))
                    hasArrayMethodParameter = true;
                if (property.fourth == 0)
                {
                    if (property.right != 0) return;
                    if (inherited)
                    {
                        if (!baseMethods.TryAdd(property.name, functionId)) return;
                        baseMethodSymbols.Add(fn.symbol);
                        if (!fields.ContainsKey(property.name)) publicMethods.TryAdd(property.name, functionId);
                    }
                    else if (fields.ContainsKey(property.name) ||
                        !publicMethods.TryAdd(property.name, functionId)) return;
                }
                else if (!brands.Contains(property.symbol) || !IsName(property.right, property.symbol) ||
                    !Marker(property.fourth, "1") || !privateMethods.TryAdd(property.symbol, functionId)) return;
            }
            if (!brands.SetEquals(privateMethods.Keys)) return;

            bool StaticParameter(int id)
            {
                var parameter = N(id);
                return OptionalRecordCandidate(parameter, c) || EmptyArrayDefault(parameter, c) || ScalarLiteralDefault(parameter, c) ||
                    OrdinaryForwardingParameter(parameter) && !parameter.constant && parameter.type != 0 &&
                    (get_type(parameter.type, c).kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String or TypeKind.Array ||
                     c.ArrayParameterHints.ContainsKey(id));
            }

            int[] innerConstructorReferences = [];
            if (staticGetters.Count != 0 || staticMethods.Count != 0)
            {
                // These methods are entered only after the outer class slot is initialized.
                innerConstructorReferences = names[inner.symbol].Where(read => read != staticRead && read != resultRead &&
                    !captures.ConstructorGuardReads.Contains(read) &&
                    !captures.InDeadBranch(read, c, incoming)).ToArray();
                if (innerConstructorReferences.Any(read =>
                {
                    if (N(Parent(read)) is { kind: NodeKind.Construct } invocation && invocation.left == read &&
                        staticMethods.ContainsValue(CallbackOwner(read, c, captures))) return false;
                    int access = Parent(read);
                    var method = StaticMethodValueTarget(access);
                    int signature = method.symbol == 0 ? 0 : StaticMethodValueSignature(access, method);
                    return signature == 0;
                })) return;
            }
            if (constructorRecordFields.Count > 1 && !ShareRecordResetLayouts()) return;

            bool ShareRecordResetLayouts()
            {
                // An assignment chain stores one record in each field. Give the
                // participating fields a common layout before validating their inputs.
                var groups = new List<HashSet<int>>();
                foreach (int receiver in methodReceivers.Values)
                {
                    if (receiver == 0) continue;
                    foreach (int reference in names[receiver])
                    {
                        int resolve = Parent(reference);
                        int property = resolve == 0 ? 0 : Parent(resolve);
                        int assignment = property == 0 ? 0 : Parent(property);
                        if (assignment == 0 || !ResetStore(assignment, receiver)) continue;
                        var members = new HashSet<int>();
                        int value = assignment;
                        while (ResetStore(value, receiver))
                        {
                            members.Add(N(N(value).left).name);
                            value = N(value).right;
                        }
                        if (members.Count < 2) continue;
                        bool asserted = IsEmptyRecordAssertion(value);
                        if (!asserted && !EmptyPayloadLiteral(value)) continue;
                        if (asserted) emptyRecordAssertions.Add(value);
                        foreach (var group in groups.Where(members.Overlaps).ToArray())
                        {
                            members.UnionWith(group);
                            groups.Remove(group);
                        }
                        groups.Add(members);
                    }
                }
                foreach (var group in groups)
                {
                    var merged = new Dictionary<int, Field>();
                    foreach (int member in group.Order())
                    {
                        foreach (var field in fields[member].Nested)
                        {
                            if (field.Nested != null ||
                                !(PayloadArray(field) || field.Storage is "!tsnet.number" or "!tsnet.optional_boolean" or "!tsnet.optional_string"))
                                return false;
                            if (merged.TryGetValue(field.Name, out var previous))
                            {
                                if (!SameField(field, previous)) return false;
                                MatchPayloadSlot(field, previous);
                            }
                            merged[field.Name] = field with { Initializer = 0, Optional = true };
                        }
                    }
                    var layout = merged.Values.ToArray();
                    foreach (int member in group)
                    {
                        fields[member] = fields[member] with { Nested = layout };
                        int initial = N(constructorRecordFields[member]).right;
                        if (retainedOptions.TryGetValue(initial, out var option))
                            retainedOptions[initial] = option with { Layout = layout };
                    }
                }
                return true;
            }

            bool ResetStore(int syntax, int receiver)
            {
                var store = N(syntax);
                if (incoming[syntax] != 1 || !MlirCapturePlan.PlainAssignment(store, c)) return false;
                var target = N(store.left);
                return target is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    constructorRecordFields.ContainsKey(target.name) && incoming[store.left] == 1 &&
                    N(target.left) is { kind: NodeKind.ResolveThis, constant: false } resolved &&
                    incoming[target.left] == 1 && IsName(resolved.left, receiver);
            }

            bool IsEmptyRecordAssertion(int syntax)
            {
                var assertion = N(syntax);
                return assertion is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } &&
                    HasOp(assertion, "as") && get_type(assertion.type, c).kind is TypeKind.Shape or TypeKind.Any &&
                    incoming[syntax] == 1 && EmptyPayloadLiteral(assertion.left);
            }

            var instanceSymbols = new HashSet<int>();
            var localInstances = new HashSet<int>();
            var constructions = new HashSet<int>();
            var constructionClasses = new Dictionary<int, int>();
            var callbackFirstConstructions = new HashSet<int>();
            var boundConstructions = new HashSet<int>();
            var fieldConstructions = new HashSet<int>();
            var staticReads = new Dictionary<int, (int ClassSymbol, int GetterSymbol)>();
            var methodComparisons = new Dictionary<int, PrototypeMethodComparison>();
            var staticCalls = new Dictionary<int, (int ClassSymbol, int MethodSymbol)>();
            var staticAliases = new Dictionary<int, (int ClassSymbol, Node Method)>();
            var staticMethodValueAliases = new Dictionary<int, (int ClassSymbol, Node Method)>();
            var constructorSites = new List<(int ClassSite, int Use)>();
            if (declaredInstanceType == 0) return;
            foreach (int classSite in classSites.Keys)
            foreach (int reference in classSite == id
                ? names[N(classSite).symbol].Concat(innerConstructorReferences) : names[N(classSite).symbol])
            {
                int useId = Parent(reference);
                if (useId == 0 || incoming[reference] != 1 || incoming[useId] != 1) return;
                var use = N(useId);
                if (ProposedPrototypeMethodReads.Contains(useId) && classSite == id && CanComparePrototypeMethods())
                    continue;
                if (use is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } &&
                    use.left == reference)
                {
                    if (staticGetters.TryGetValue(use.name, out int getter) && ReadOnly(useId))
                    {
                        staticReads.Add(useId, (N(classSite).symbol, getter));
                        continue;
                    }
                    if (staticMethods.TryGetValue(use.name, out int method))
                    {
                        int classSymbol = N(classSite).symbol;
                        var target = N(method);
                        var parameters = List(target.children).Select(N).ToArray();
                        int consumer = Parent(useId);
                        if (DirectStaticCall(useId, parameters))
                        {
                            staticCalls.Add(consumer, (classSymbol, target.symbol));
                            continue;
                        }
                        int signatureType = StaticMethodValueSignature(useId, target);
                        if (returningFactory == 0 && captures.Declarations.TryGetValue(id, out var classBinding) &&
                            classBinding.Scope == 0 && signatureType != 0 && ReadOnly(useId))
                        {
                            if (staticMethodValues.TryGetValue(useId, out var knownValue)
                                ? knownValue.ClassSymbol != classSymbol || knownValue.Method.symbol != target.symbol
                                : !staticMethodValues.TryAdd(useId, (classSymbol, target))) return;
                            if (N(consumer) is { kind: NodeKind.Variable, constant: true, left: var initializer } valueAlias &&
                                initializer == useId && captures.Declarations[consumer].Scope == 0 &&
                                !captures.Declarations[consumer].IsVar &&
                                StaticDelegateSignature(target, valueAlias.type) &&
                                !captures.Captured.Contains(valueAlias.symbol) &&
                                !captures.HasStaticBinding(valueAlias.symbol) &&
                                !captures.ModuleFunctionAliases.ContainsKey(valueAlias.symbol))
                            {
                                if (!names[valueAlias.symbol].All(read => ReadOnly(read)) ||
                                    !staticMethodValueAliases.TryAdd(valueAlias.symbol, (classSymbol, target))) return;
                            }
                            continue;
                        }
                        if (!Binding(consumer) || N(consumer) is not
                            { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } alias ||
                            alias.left != useId || captures.Declarations[consumer].IsVar ||
                            captures.HasStaticBinding(alias.symbol) ||
                            captures.ModuleFunctionAliases.ContainsKey(alias.symbol) ||
                            !names[alias.symbol].All(read => DirectStaticCall(read, parameters)) ||
                            !staticAliases.TryAdd(alias.symbol, (classSymbol, target))) return;
                        continue;
                    }
                }
                if (use.kind != NodeKind.Construct || use.left != reference || use.type == 0) return;
                constructorSites.Add((classSite, useId));
            }

            // All class-name uses have been checked. Unreferenced static
            // members cannot run, so their bodies need no typed layout.
            var referencedStatics = staticCalls.Values.Select(call => call.MethodSymbol)
                .Concat(staticAliases.Values.Select(alias => alias.Method.symbol))
                .Concat(staticReads.Values.Select(read => read.GetterSymbol))
                .Concat(staticMethodValues.Values.Select(value => value.Method.symbol))
                .Concat(staticMethodValueAliases.Values.Select(value => value.Method.symbol)).ToHashSet();
            var unusedStatics = staticMethods.Values
                .Concat(staticGetters.Values.Select(getter => get_symbol(getter, c).function))
                .Where(method => !referencedStatics.Contains(N(method).symbol) && !names.Contains(N(method).symbol) &&
                    !HasNestedFunctions(method)).ToHashSet();
            if (!unsupportedStaticParameters.IsSubsetOf(unusedStatics)) return;
            if (!gettersRequiringErasure.IsSubsetOf(unusedStatics)) return;
            foreach (var (classSite, useId) in constructorSites)
            {
                if (unusedStatics.Count != 0 && unusedStatics.Contains(CallbackOwner(useId, c, captures))) continue;
                var use = N(useId);
                int instanceId = Parent(useId);
                if (use.type != declaredInstanceType)
                {
                    // The exact constructor binding fixes the class. Generic
                    // instantiations share its fields and implementation.
                    var declared = get_type(declaredInstanceType, c);
                    var constructed = get_type(use.type, c);
                    if (declared.kind != TypeKind.Shape || declared.name == 0 ||
                        constructed.kind != TypeKind.Shape || constructed.name != declared.name)
                        return;
                }
                int suppliedArguments = List(use.children).Count();
                if (suppliedArguments < requiredArgumentCount || suppliedArguments > argumentCount ||
                    List(use.children).Any(arg => N(arg).kind == NodeKind.Spread)) return;
                var supplied = List(use.children).ToArray();
                if (closedScalarParameters.Any(parameter => parameter.Key >= supplied.Length ||
                    N(supplied[parameter.Key]).type == 0 ||
                    get_type(N(supplied[parameter.Key]).type, c).kind != parameter.Value)) return;
                if (routing.HasValue && suppliedArguments != 0)
                {
                    int first = use.children;
                    if (suppliedArguments == 1 && N(first).kind == NodeKind.FunctionValue)
                        callbackFirstConstructions.Add(useId);
                    else if (!KnownConstructorOptions(first) && !MlirCapturePlan.IsExplicitUndefined(first, c))
                        return;
                }
                constructions.Add(useId);
                constructionClasses.Add(useId, N(classSite).symbol);
                if (instanceId != 0 && N(instanceId).kind == NodeKind.Variable && N(instanceId).left == useId)
                {
                    var instance = N(instanceId);
                    if (!instance.constant) return;
                    if (Binding(instanceId)) instanceSymbols.Add(instance.symbol);
                    else if (LocalConstant(instanceId)) localInstances.Add(instance.symbol);
                    else return;
                    boundConstructions.Add(useId);
                }
                else if (!hasEval && instanceId != 0 && N(instanceId) is { kind: NodeKind.ClassField } field && field.right == useId)
                    fieldConstructions.Add(useId);
            }

            bool DirectStaticCall(int reference, Node[] parameters)
            {
                int callId = Parent(reference);
                return incoming[reference] == 1 && callId != 0 && incoming[callId] == 1 &&
                    N(callId) is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call &&
                    call.left == reference && MethodArgumentsFit(parameters, List(call.children).Count(), c) &&
                    !List(call.children).Any(argument => N(argument).kind == NodeKind.Spread);
            }
            if (constructions.Count != 0)
            {
                var arguments = constructions.Select(site => ConstructorArguments(c, N(site).children,
                    callbackFirstConstructions.Contains(site) ? routing.Value.EmptyOptions : 0)).ToArray();
                foreach (var option in retainedOptions.Values)
                {
                    int symbol = N(option.Reference).symbol;
                    if (LocalInstances.ContainsKey(symbol) ||
                        !payloadBindings.TryAdd(symbol, (captures.Declarations[option.Parameter], option.Layout))) return;
                    foreach (var actuals in arguments)
                    {
                        int actual = option.Position < actuals.Length ? actuals[option.Position] : 0;
                        if (!AcceptConstructorOptions(actual, option.Layout)) return;
                    }
                }
                foreach (var (field, callback) in callbackFields)
                {
                    if (callback.Argument < 0)
                    {
                        if (!staticCallbackFields.TryGetValue(field, out var staticValue) ||
                            staticValue.Method.symbol == 0 || staticValue.Signature == 0 ||
                            fields[field].CallbackSignature.symbol != staticValue.Method.symbol ||
                            fields[field].CallbackSignatureType != staticValue.Signature) return;
                        callbackTargets.Add(staticValue.Method.symbol);
                        if (get_type(staticValue.Method.type, c).kind == TypeKind.Void)
                            voidCallbackTargets.Add(staticValue.Method.symbol);
                        presentCallbackFields.Add(field);
                        continue;
                    }
                    Node signature = default;
                    (int Type, OwnedArrayFamily Family)[] parameterKinds = null;
                    TypeKind? resultKind = null;
                    int declaredCallbackSignature = fields[field].CallbackSignatureType;
                    var fieldTargets = new List<Node>();
                    var missing = new List<int>();
                    bool hasOmittedArgument = false;
                    foreach (int actual in arguments.Select(actuals =>
                        callback.Argument < actuals.Length ? actuals[callback.Argument] : 0).SelectMany(CallbackAlternatives))
                    {
                        if (actual == 0)
                        {
                            if (!callback.Optional) return;
                            hasOmittedArgument = true;
                            continue;
                        }
                        if (incoming[actual] != 1 || captures.ProjectedCallbackOptionValues.ContainsKey(actual)) return;
                        if (callback.Optional && MlirCapturePlan.IsExplicitUndefined(actual, c))
                        {
                            missing.Add(actual);
                            continue;
                        }
                        Node target;
                        if (declaredCallbackSignature != 0)
                        {
                            if (!ClassCallbackTarget(actual, declaredCallbackSignature, out target,
                                out int[] ignoredParameterTypes, out int[] arrayParameterSymbols)) return;
                            typedCallbackArrayParameters.UnionWith(arrayParameterSymbols);
                            if (ignoredParameterTypes.Length != 0 &&
                                (!ignoredCallbackParameterTypes.TryAdd(target.symbol, ignoredParameterTypes) &&
                                 !ignoredCallbackParameterTypes[target.symbol].SequenceEqual(ignoredParameterTypes))) return;
                        }
                        else target = InlineCallback(actual, c, names, functionValues, incoming);
                        if (target is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                            internal_continuation: false } || target.type == 0 ||
                            captures.TypedCallbackTargets.Contains(target.symbol) ||
                            captures.TypedClosures.ContainsKey(target.symbol) ||
                            captures.LoopClosureSnapshots.ContainsKey(target.symbol)) return;
                        var output = get_type(target.type, c).kind;
                        if (output is TypeKind.Void or TypeKind.Any)
                        {
                            valueReturningFunctions ??= ValueReturningFunctions(c, captures);
                            bool declaredVoidCallback = declaredCallbackSignature != 0 &&
                                (get_type(declaredCallbackSignature, c).flags & 1) != 0;
                            if (valueReturningFunctions.Contains(get_symbol(target.symbol, c).function) &&
                                !declaredVoidCallback) return;
                            output = TypeKind.Void;
                        }
                        else if (!ScalarCallbackKind(target)) return;
                        int[] parameters = List(target.children).ToArray();
                        if (parameters.Length > 16 ||
                            parameters.Any(id => N(id).constant || !OrdinaryForwardingParameter(N(id)) ||
                                !SupportedCallbackParameter(id))) return;
                        (int Type, OwnedArrayFamily Family)[] kinds = parameters.Select(id =>
                            (N(id).type, c.ArrayParameterHints.GetValueOrDefault(id))).ToArray();
                        if (signature.symbol == 0)
                        {
                            signature = target;
                            parameterKinds = kinds;
                            resultKind = output;
                        }
                        else if (declaredCallbackSignature == 0 &&
                            (output != resultKind || !kinds.SequenceEqual(parameterKinds))) return;
                        callbackTargets.Add(target.symbol);
                        if (output == TypeKind.Void) voidCallbackTargets.Add(target.symbol);
                        fieldTargets.Add(target);
                    }
                    if (signature.symbol == 0)
                    {
                        // An optional callback may be absent at every construction
                        // site. Its declared signature is enough to type the nullable
                        // delegate field; any invocation still needs a presence proof.
                        if (declaredCallbackSignature == 0 || !callback.Optional ||
                            !hasOmittedArgument && missing.Count == 0) return;
                        continue;
                    }
                    if (!hasOmittedArgument && missing.Count == 0) presentCallbackFields.Add(field);
                    foreach (int absent in missing)
                        if (!missingCallbackValues.TryAdd(absent, signature)) return;
                    fields[field] = fields[field] with { CallbackSignature = signature };
                    if (callback.Parameter != 0) callbackParameters.Add(callback.Parameter, signature);
                    if (!callback.Optional && !nominal && baseDefinition == null && klass.third == 0 &&
                        fieldTargets.All(target => target.symbol == signature.symbol) &&
                        !captures.TypedClosures.ContainsKey(signature.symbol) &&
                        !captures.PlainClasses.ClosureMethods.ContainsKey(signature.symbol) &&
                        !captures.CallbackReceiverBindings.ContainsKey(signature.symbol) &&
                        !captures.VisitorStateCallbacks.Contains(signature.symbol) &&
                        !captures.LoopClosureSnapshots.ContainsKey(signature.symbol))
                        fixedCallbackFields.Add(field, signature);
                    bool hasDeclaredArrayParameter = false;
                    if (declaredCallbackSignature != 0)
                        for (int parameter = get_type(declaredCallbackSignature, c).fields; parameter != 0;
                            parameter = get_field(parameter, c).next)
                            hasDeclaredArrayParameter |= get_field(parameter, c).arrayFamily != OwnedArrayFamily.None;
                    if (hasDeclaredArrayParameter || parameterKinds.Any(kind => kind.Family != 0))
                        arrayCallbackFields.Add(field, fieldTargets.ToArray());
                }
                foreach (var group in assignments.GroupBy(assignment => assignment.Field))
                {
                    var field = fields[group.Key];
                    if (field.Storage == "!tsnet.number" &&
                        group.All(assignment => arguments.All(values => hasDefinedNumber(values[assignment.Argument]))))
                        fields[group.Key] = field with { Storage = "f64" };
                }
            }
            else if (callbackFields.Count != 0 || retainedOptions.Count != 0) return;

            bool HasPayloadArrays(Field field) => PayloadArray(field) ||
                field.Nested != null && field.Nested.Any(HasPayloadArrays);
            bool hasArrayFields = arrayCallbackFields.Count != 0 || arrayFields.Count != 0 || fields.Values.Any(HasPayloadArrays);
            // Discover closed calls before array storage analysis, even when only the parameters use arrays.
            if (ownedArrayLayoutsOnly ? staticGetters.Values.Any(getter => !unusedStatics.Contains(get_symbol(getter, c).function)) ||
                !hasArrayFields && !hasArrayMethodParameter
                : hasArrayFields) return;
            if ((beforeRegExp || ownedArrayLayoutsOnly) && !hasEval && retainedOptions.Count != 0 &&
                ProposedLinks().SharedOptionClasses.Contains(nominalSymbol)) return;
            var reads = new Dictionary<int, Field>();
            var writes = new Dictionary<int, Field>();
            var linkedConstructorWriteProofs = new HashSet<int>();
            foreach (int store in linkedConstructorWrites)
            {
                var assignment = N(store);
                var destination = N(assignment.left);
                if (!linked.Writes.TryGetValue(store, out var link) || link.Target == 0 ||
                    !fields.TryGetValue(destination.name, out var field) || field.Storage != link.Field.Storage ||
                    field.Name != link.Field.Name) return;
                writes.Add(store, field);
                linkedConstructorWriteProofs.Add(store);
            }
            var nullableIndices = new HashSet<int>();
            var calls = new Dictionary<int, int>();
            var privateReferences = new HashSet<int>();
            var optionalCallbackInvocations = new Dictionary<int, (int Field, int Receiver)>();
            bool KnownConstructorOptions(int syntax, int budget = 32)
            {
                if (budget == 0) return false;
                var actual = N(syntax);
                if (actual.kind == NodeKind.Object) return true;
                if (actual is { kind: NodeKind.Conditional, right: not 0, third: not 0 })
                    return KnownConstructorOptions(actual.right, budget - 1) &&
                        KnownConstructorOptions(actual.third, budget - 1);
                if (actual.kind != NodeKind.Name || declarations[actual.symbol].Count() != 1) return false;
                var binding = declarations[actual.symbol].Single().Value;
                return binding is { IsVar: false, IsParameter: false, Source: { constant: true, left: not 0 } source } &&
                    KnownConstructorOptions(source.left, budget - 1);
            }

            bool EmptyPayloadLiteral(int syntax) => N(syntax) is
                { kind: NodeKind.Object, constant: false, left: 0, right: 0, third: 0, fourth: 0, children: 0 };

            int RetainedOptionReference(int syntax)
            {
                if (captures.ConstructorCallbackFallbacks.ContainsKey(syntax)) return 0;
                var fallback = N(syntax);
                return incoming[syntax] == 1 &&
                    fallback is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    HasOp(fallback, "||") && incoming[fallback.right] == 1 &&
                    N(fallback.right).kind is NodeKind.Object or NodeKind.Name
                    ? RecordReceiverNameNode(fallback.left, incoming, c) : 0;
            }

            Field[] PayloadLiteral(int syntax, Func<int, string> leafStorage = null,
                Func<int, bool> optionalUndefined = null, Func<int, int, Field[]> recordReference = null) =>
                EmptyPayloadLiteral(syntax) ? [] : LiteralFields(syntax, c, allowNested: true,
                    leafStorage: id => leafStorage?.Invoke(id) ?? LateRegExpStorage(id),
                    recordReference: recordReference, packedPrimitive: id => N(id).kind == NodeKind.Null ||
                        N(id).kind == NodeKind.Undefined && optionalUndefined?.Invoke(id) == true);

            Field[] ConstructorPayloadLayout(int syntax, int declaredType, int ownerField)
            {
                // Follow bindings for the layout only. The emitter still
                // reads the original fallback at the short-circuit branch.
                int fallback = N(syntax).kind == NodeKind.Name ? N(syntax).symbol : 0;
                int budget = 48;
                while (N(syntax) is { kind: NodeKind.Name } name)
                {
                    if (budget-- == 0 || declarations[name.symbol].Count() != 1 ||
                        declarations[name.symbol].Single().Value is not
                            { Scope: 0, IsVar: false, IsParameter: false, Source: { left: not 0 } binding }) return null;
                    syntax = binding.left;
                }
                if (N(syntax).kind == NodeKind.Call)
                {
                    if (!PayloadFactory(syntax, out _, out int result)) return null;
                    syntax = result;
                }
                var literal = PayloadLiteral(syntax);
                if (literal == null) return null;
                var shape = get_type(declaredType, c);
                var fields = literal.ToList();
                IEnumerable<KeyValuePair<int, int>> classMembers = classOptions.Where(option => option.Record == ownerField)
                    .Select(option => KeyValuePair.Create(option.Member, option.Target));
                if (fallback != 0 && linked.OptionDefaults.GetValueOrDefault((nominalSymbol, ownerField)) == fallback &&
                    linked.DefaultClassMembers.TryGetValue(fallback, out var sharedMembers)) classMembers = sharedMembers;
                foreach (var (member, target) in classMembers)
                {
                    int index = fields.FindIndex(field => field.Name == member);
                    int initializer = index < 0 ? 0 : fields[index].Initializer;
                    if (initializer != 0 && N(initializer).kind != NodeKind.Null) return null;
                    var field = new Field(member, initializer, LinkedClassStorage(target), Optional: true);
                    if (index < 0) fields.Add(field);
                    else fields[index] = field;
                }
                if (shape.kind == TypeKind.Shape)
                {
                    for (int id = shape.fields; id != 0; id = get_field(id, c).next)
                    {
                        var member = get_field(id, c);
                        if (!member.optional || InheritedObjectProperty(member.name, c)) continue;
                        int index = fields.FindIndex(field => field.Name == member.name);
                        if (index >= 0 && fields[index].Storage == MlirCapturePlan.PrimitiveValueStorage)
                        {
                            fields[index] = fields[index] with { Optional = true };
                            continue;
                        }
                        string storage = MlirCapturePlan.OwnedArrayStorage(member.arrayFamily) ?? (get_type(member.type, c).kind switch
                        {
                            TypeKind.Number => "!tsnet.number",
                            TypeKind.Boolean => "!tsnet.optional_boolean",
                            _ => null
                        });
                        if (storage == null) continue;
                        if (index < 0) fields.Add(new(member.name, 0, storage, Optional: true));
                        else if (fields[index].Storage == storage)
                            fields[index] = fields[index] with { Optional = true };
                    }
                }
                return fields.Count == 0 ? null : fields.Select(field =>
                {
                    if (!PayloadArray(field)) return field;
                    int slot = --nextPayloadSlot;
                    payloadSlots.Add(slot, field.Storage);
                    return field with { PayloadSlot = slot };
                }).ToArray();
            }

            bool PayloadFactory(int call, out RootCallSites sites, out int result)
            {
                sites = default;
                result = 0;
                var witnesses = ClosedHelperSites()[call];
                if (witnesses.Count() != 1) return false;
                sites = witnesses.Single().Sites;
                result = SoleReturn(sites.Function, c);
                return N(result).kind == NodeKind.Object;
            }

            void MatchPayloadSlot(Field field, Field other)
            {
                int left = field.PayloadSlot, right = other.PayloadSlot;
                if (left == right) return;
                if (left == 0 || right == 0) rawPayloadSlots.Add(left == 0 ? right : left);
                else equivalentPayloadSlots.Add((left, right));
            }

            bool MatchPayloadLayout(Field[] left, Field[] right, bool shared = false)
            {
                if (!SameFieldLayout(left, right)) return false;
                foreach (var field in left)
                {
                    var other = right.First(member => member.Name == field.Name);
                    if (shared && field.Optional != other.Optional) return false;
                    MatchPayloadSlot(field, other);
                    if (field.Nested != null && !MatchPayloadLayout(field.Nested, other.Nested, shared)) return false;
                }
                return true;
            }

            bool RegisterPayloadLiteral(int syntax, Field[] layout)
            {
                if (incoming[syntax] != 1 || RecordLiterals.ContainsKey(syntax) ||
                    !payloadLiterals.TryAdd(syntax, layout)) return false;
                foreach (var field in layout)
                {
                    if (field.Nested != null && !(N(field.Initializer).kind == NodeKind.Object
                        ? RegisterPayloadLiteral(field.Initializer, field.Nested)
                        : AcceptPayloadInput(field.Initializer, field.Nested))) return false;
                    if (field.Storage == MlirCapturePlan.RegExpStorage) payloadRegExpInputs.Add(field.Initializer);
                }
                return true;
            }
            bool BindPayload(int declarationId, Field[] layout, int budget, int reference = 0)
            {
                var source = N(declarationId);
                if (payloadBindings.TryGetValue(source.symbol, out var existing))
                    return MatchPayloadLayout(existing.Layout, layout);
                if (sharedPayloadBindings.Contains(source.symbol))
                    return MatchPayloadLayout(Instances[source.symbol], layout, shared: true);
                if (constructorRecordParameterLayouts.TryGetValue(source.symbol, out var constructorLayout))
                {
                    if (!SameClosedRecordLayout(constructorLayout, layout) ||
                        declarations[source.symbol].Count() != 1 ||
                        !declarations[source.symbol].Single().Value.IsParameter || captures.Captured.Contains(source.symbol))
                        return false;
                    payloadBindings.Add(source.symbol, (declarations[source.symbol].Single().Value, constructorLayout));
                    return true;
                }
                if (reference != 0 && captures.Declarations.TryGetValue(declarationId, out var parameterBinding) &&
                    parameterBinding.IsParameter)
                {
                    int owner = CallbackOwner(reference, c, captures);
                    if (owner == 0) return false;
                    var function = N(owner);
                    int position = Array.IndexOf(List(function.children).ToArray(), declarationId);
                    if (position < 0 || function.symbol == 0 ||
                        OrdinaryCallSites(c, captures, function.symbol, function, names, incoming) is not {} sites)
                        return false;
                    return BindPayloadParameter(layout, sites, position);
                }
                if (source.kind != NodeKind.Variable || source.left == 0 || source.fourth != 0 ||
                    !captures.Declarations.TryGetValue(declarationId, out var lexical) ||
                    lexical.IsVar || lexical.IsParameter || !Binding(declarationId) && !LocalConstant(declarationId) ||
                    Instances.ContainsKey(source.symbol) || LocalInstances.ContainsKey(source.symbol)) return false;
                payloadBindings.Add(source.symbol, (lexical, layout));
                if (nullablePayloadReads.Contains(source.left) || N(source.left) is { kind: NodeKind.Name } alias &&
                    nullablePayloadBindings.Contains(alias.symbol))
                    nullablePayloadBindings.Add(source.symbol);
                foreach (int use in names[source.symbol])
                {
                    int parent = Parent(use);
                    if (parent != 0 && N(parent) is { kind: NodeKind.Assign, left: var target, right: not 0 } assignment &&
                        target == use)
                    {
                        int statement = Parent(parent);
                        if (lexical.Scope != 0 || !HasOp(assignment, "=") || incoming[use] != 1 ||
                            incoming[assignment.right] != 1 || statement == 0 ||
                            N(statement) is not { kind: NodeKind.Expression, left: var expression } ||
                            expression != parent || !AcceptPayloadInput(assignment.right, layout, budget - 1))
                            return false;
                        continue;
                    }
                    payloadUses.Enqueue((use, layout));
                }
                return AcceptPayloadInput(source.left, layout, budget - 1);
            }
            bool BindPayloadArgument(int syntax, Field[] layout, RootCallSites sites, int callIndex)
            {
                int position = Array.IndexOf(sites.Arguments[callIndex], syntax);
                if (position < 0 || incoming[syntax] != 1) return false;
                return BindPayloadParameter(layout, sites, position);
            }
            bool BindPayloadParameter(Field[] layout, RootCallSites sites, int position)
            {
                int parameterId = List(sites.Function.children).ElementAt(position);
                var parameter = N(parameterId);
                if (payloadBindings.TryGetValue(parameter.symbol, out var existing))
                    return MatchPayloadLayout(existing.Layout, layout);
                bool optional = OptionalRecordCandidate(parameter, c);
                if (!OrdinaryForwardingParameter(parameter) || parameter.type == 0 || parameter.constant && !optional ||
                    get_type(parameter.type, c).kind is not (TypeKind.Shape or TypeKind.Any) ||
                    !captures.Declarations.TryGetValue(parameterId, out var binding) || !binding.IsParameter ||
                    declarations[parameter.symbol].Count() != 1 || captures.Captured.Contains(parameter.symbol) ||
                    Instances.ContainsKey(parameter.symbol) || LocalInstances.ContainsKey(parameter.symbol) ||
                    captures.TypedArrayBindings.ContainsKey(parameter.symbol) ||
                    captures.TypedCallbackBindings.ContainsKey(parameter.symbol))
                    return false;
                payloadBindings.Add(parameter.symbol, (binding, layout));
                bool mayBeMissing = false;
                foreach (var actuals in sites.Arguments)
                {
                    int actual = actuals[position];
                    if (optional && MlirCapturePlan.IsMissingOwnedArrayArgument(actual, c)) mayBeMissing = true;
                    else if (!AcceptPayloadInput(actual, layout)) return false;
                }
                if (optional)
                {
                    if (!BindOptionalPayloadUses(parameter.symbol, sites.Function.left, layout, mayBeMissing)) return false;
                    optionalPayloadParameters.Add(parameter.symbol);
                }
                else
                {
                    foreach (int use in names[parameter.symbol])
                    {
                        if (!ReadOnlyUse(use, c, captures.Parents, stopAtOuterProperty: true)) return false;
                        payloadUses.Enqueue((use, layout));
                    }
                }
                if (get_type(sites.Function.type, c).kind is TypeKind.Void or TypeKind.Any)
                {
                    valueReturningFunctions ??= ValueReturningFunctions(c, captures);
                    if (!valueReturningFunctions.Contains(get_symbol(sites.Function.symbol, c).function))
                        voidFunctions.Add(sites.Function.symbol);
                }
                return true;
            }
            bool BindOptionalPayloadUses(int symbol, int body, Field[] layout, bool mayBeMissing)
            {
                var reads = new HashSet<int>();
                var rebindings = new HashSet<int>();
                var presence = new Dictionary<int, bool>();
                foreach (int reference in names[symbol])
                {
                    int parent = Parent(reference);
                    if (parent == 0 || incoming[reference] != 1 || incoming[parent] != 1) return false;
                    var (condition, presentOnTrue) = RecordPresenceTest(reference, c, captures.Parents);
                    if (condition != 0)
                    {
                        if (!presence.TryAdd(condition, presentOnTrue)) return false;
                        continue;
                    }
                    var use = N(parent);
                    if (use.left == reference && MlirCapturePlan.PlainAssignment(use, c))
                    {
                        var statement = N(Parent(parent));
                        if (statement.kind != NodeKind.Expression || statement.left != parent ||
                            N(use.right).kind != NodeKind.Object || !AcceptPayloadInput(use.right, layout)) return false;
                        rebindings.Add(parent);
                        continue;
                    }
                    if (!ReadOnlyUse(reference, c, captures.Parents, stopAtOuterProperty: true)) return false;
                    reads.Add(reference);
                    payloadUses.Enqueue((reference, layout));
                }
                return captures.ReadsHaveValue(0, !mayBeMissing, reads, rebindings, c, incoming, parameterBody: body,
                    presenceOnTrue: condition => presence.TryGetValue(condition, out bool present) ? present : null);
            }
            bool AcceptPayloadInput(int syntax, Field[] expected, int budget = 48)
            {
                if (syntax == 0 || budget <= 0 || incoming[syntax] != 1) return false;
                if (listRowStores.TryGetValue(syntax, out var row)) return MatchPayloadLayout(row.Layout, expected);
                if (payloadInputs.TryGetValue(syntax, out var existing)) return MatchPayloadLayout(existing, expected);
                payloadInputs.Add(syntax, expected);
                if (retainedOptions.TryGetValue(syntax, out var option))
                    return MatchPayloadLayout(option.Layout, expected) && AcceptPayloadInput(option.Fallback, expected, budget - 1);
                if (emptyRecordAssertions.Contains(syntax))
                    return AcceptPayloadInput(N(syntax).left, expected, budget - 1);
                var value = N(syntax);
                if (RecordAsAssertion(value, c))
                {
                    if (!AcceptPayloadInput(value.left, expected, budget - 1)) return false;
                    assertions.Add(syntax);
                    return true;
                }
                if (value.kind == NodeKind.Name && captures.StaticRecordBindings.TryGetValue(value.symbol, out var staticRecord))
                {
                    foreach (var field in staticRecord.Where(field => field.Storage == MlirCapturePlan.RegExpStorage))
                        payloadRegExpInputs.Add(field.Initializer);
                    return MatchPayloadLayout(staticRecord, expected, shared: true);
                }
                if (value.kind == NodeKind.Object)
                {
                    var literal = PayloadLiteral(syntax, expected.Any(PayloadArray) ? ArrayFieldStorage : null,
                        initializer => LiteralMember(initializer) is { Optional: true } member &&
                            (member.Storage == MlirCapturePlan.PrimitiveValueStorage ||
                             NominalOption(member) && MlirCapturePlan.IsExplicitUndefined(initializer, c)),
                        DescribePayloadReference);
                    if (literal == null) return false;
                    for (int index = 0; index < literal.Length; index++)
                    {
                        var field = literal[index];
                        if (expected.FirstOrDefault(member => member.Name == field.Name && NominalOption(member)) is {} nominalField)
                        {
                            if (N(field.Initializer).kind != NodeKind.Null &&
                                !MlirCapturePlan.IsExplicitUndefined(field.Initializer, c)) return false;
                            literal[index] = nominalField with { Initializer = field.Initializer };
                            continue;
                        }
                        if (!MlirCapturePlan.OwnedIntegerStorage(field.Storage)) continue;
                        int slot = expected.FirstOrDefault(item => item.Name == field.Name)?.PayloadSlot ?? 0;
                        if (slot == 0) continue;
                        // The payload proof only permits field uses, so an
                        // explicit undefined can use the same slot as omission.
                        literal[index] = MlirCapturePlan.IsExplicitUndefined(field.Initializer, c)
                            ? field with { PayloadSlot = slot, Optional = true, Initializer = 0 }
                            : field with { PayloadSlot = slot };
                    }
                    var omitted = expected.Where(field => field.Optional && literal.All(item => item.Name != field.Name))
                        .Select(field => field with { Initializer = 0 }).ToArray();
                    Field[] layout = omitted.Length == 0 ? literal : [..literal, ..omitted];
                    if (!MatchPayloadLayout(layout, expected) || !RegisterPayloadLiteral(syntax, layout)) return false;
                    foreach (var field in literal)
                    {
                        if (field.Initializer == 0 || !MlirCapturePlan.OwnedIntegerStorage(field.Storage)) continue;
                        if (incoming[field.Initializer] != 1 || !payloadArrayInitializers.TryAdd(field.Initializer, field))
                            return false;
                    }
                    return true;

                    string ArrayFieldStorage(int initializer) =>
                        LiteralMember(initializer) is {} field && PayloadArray(field) ? field.Storage : null;

                    Field LiteralMember(int initializer)
                    {
                        int property = Parent(initializer);
                        return property != 0 && Parent(property) == syntax && N(property).left == initializer
                            ? expected.FirstOrDefault(field => field.Name == N(property).name)
                            : null;
                    }
                }
                if (value.kind == NodeKind.Conditional)
                    return AcceptPayloadInput(value.right, expected, budget - 1) &&
                        AcceptPayloadInput(value.third, expected, budget - 1);
                if (value.kind == NodeKind.Name)
                {
                    var binding = declarations[value.symbol];
                    return binding.Count() == 1 && BindPayload(binding.Single().Key, expected, budget, syntax);
                }
                if (value.kind == NodeKind.Call && PayloadFactory(syntax, out var sites, out int result))
                {
                    int symbol = sites.Function.symbol;
                    payloadFactoryCalls.Add(syntax);
                    if (payloadFactories.TryGetValue(symbol, out var factory))
                        return MatchPayloadLayout(factory.Layout, expected, shared: true);
                    if (sharedPayloadFactories.Contains(symbol))
                        return MatchPayloadLayout(RecordResults[symbol], expected, shared: true);
                    if (RecordResults.ContainsKey(symbol)) return false;
                    payloadFactories.Add(symbol, (sites, expected));
                    return AcceptPayloadInput(result, expected, budget - 1);
                }
                if (value.kind == NodeKind.Property && DescribePayloadReference(value.left, 16) is {} receiver)
                    return AcceptPayloadInput(value.left, receiver, budget - 1);
                // Resolve field reads and assignment results after collecting the class uses.
                return value.kind is NodeKind.Property or NodeKind.Assign;
            }

            string LateRegExpStorage(int syntax)
            {
                if (beforeRegExp || ownedArrayLayoutsOnly) return null;
                return PayloadRegExpStorage(syntax, c, captures);
            }

            Field[] DescribePayloadReference(int syntax, int depth) =>
                DescribeClosedRecord(syntax, depth, c, ConstantInitializer, LateRegExpStorage);

            bool AcceptConstructorOptions(int actual, Field[] layout)
            {
                if (MlirCapturePlan.IsMissingOwnedArrayArgument(actual, c)) return true;
                var value = N(actual);
                if (value.kind != NodeKind.Name || !declarations.Contains(value.symbol))
                    return AcceptPayloadInput(actual, layout);
                int owner = CallbackOwner(actual, c, captures);
                if (!staticMethods.ContainsValue(owner)) return AcceptPayloadInput(actual, layout);
                if (declarations[value.symbol].Count() != 1) return false;
                var (parameterId, binding) = declarations[value.symbol].Single();
                if (!binding.IsParameter) return AcceptPayloadInput(actual, layout);
                if (!OptionalRecordCandidate(N(parameterId), c) || captures.Captured.Contains(value.symbol) ||
                    incoming[actual] != 1 || !names[value.symbol].SequenceEqual([actual]) ||
                    Instances.ContainsKey(value.symbol) || LocalInstances.ContainsKey(value.symbol) ||
                    captures.TypedArrayBindings.ContainsKey(value.symbol) || captures.TypedCallbackBindings.ContainsKey(value.symbol))
                    return false;

                var method = N(owner);
                int position = Array.IndexOf(List(method.children).ToArray(), parameterId);
                if (position < 0) return false;
                var references = staticCalls.Where(call => call.Value.MethodSymbol == method.symbol).Select(call => N(call.Key).left)
                    .Concat(staticAliases.Where(alias => alias.Value.Method.symbol == method.symbol).SelectMany(alias => names[alias.Key]));
                if (OrdinaryCallSites(c, captures, method.symbol, method, names, incoming, references: references) is not {} sites ||
                    !payloadBindings.TryAdd(value.symbol, (binding, layout))) return false;

                // Forward the missing reference to the constructor. Its
                // existing fallback chooses the defaults at the original read.
                optionalPayloadParameters.Add(value.symbol);
                foreach (var arguments in sites.Arguments)
                {
                    int argument = arguments[position];
                    if (MlirCapturePlan.IsMissingOwnedArrayArgument(argument, c)) continue;
                    if (!AcceptPayloadInput(argument, layout)) return false;
                    staticConstructorOptions.Add(argument);
                }
                return true;
            }

            var classFieldCalls = new HashSet<int>();
            bool NominalOption(Field field) => field.Storage?.StartsWith("!tsnet.clr_class<", StringComparison.Ordinal) == true;
            bool ExternalRecord(Field field) =>
                ReferenceEquals(linked.ExternalRecordFields.GetValueOrDefault((nominalSymbol, field.Name)), field);
            bool UseField(int receiver, int propertyId, Field field)
            {
                int writeId = Parent(propertyId);
                var property = N(propertyId);
                var write = writeId != 0 ? N(writeId) : default;
                if (ExternalRecord(field) && linked.AdoptedRegexFields.Contains((nominalSymbol, field.Name)))
                {
                    if (write.kind is NodeKind.Assign or NodeKind.Update && write.left == propertyId)
                        return RegexRecordStores.TryGetValue(writeId, out var layout) &&
                            ReferenceEquals(field.Nested, layout) && writes.TryAdd(writeId, field);
                    return RegexRecordRootStores.ContainsKey(propertyId) && reads.TryAdd(propertyId, field);
                }
                if (recordListInitializers.TryGetValue(field.Name, out int listInitializer))
                {
                    if (write.kind is NodeKind.Assign or NodeKind.Update && write.left == propertyId)
                        return (writeId == listInitializer ||
                            !constructorListAttachments.ContainsKey(field.Name) && EmptyRecordListStore(writeId)) &&
                            writes.TryAdd(writeId, field);
                    return property is { third: 0, fourth: 0, children: 0 } && reads.TryAdd(propertyId, field);
                }
                if (nominal && linked.Fields.TryGetValue((nominalSymbol, field.Name), out var link) && field == link.Field)
                {
                    if (write.kind is NodeKind.Assign or NodeKind.Update && write.left == propertyId)
                        return linked.Writes.TryGetValue(writeId, out var assignment) &&
                            assignment == link && writes.TryAdd(writeId, field);
                    if (!linked.Reads.TryGetValue(propertyId, out var read) || read != link) return false;
                    return reads.TryAdd(propertyId, field);
                }
                if (NominalOption(field))
                {
                    foreach (var option in classOptions)
                    {
                        if (field.Name != option.Member || field.Storage != LinkedClassStorage(option.Target)) continue;
                        if (option.Store == writeId && write.left == propertyId) return writes.TryAdd(writeId, field);
                        if (option.Test == propertyId || option.CopyRead == propertyId) return reads.TryAdd(propertyId, field);
                    }
                    return false;
                }
                if (classFields.TryGetValue(field.Name, out int childClass))
                {
                    if (write.kind == NodeKind.Variable && linked.Defaults.TryGetValue(write.symbol, out var fallback) &&
                        fallback.Source == propertyId && fallback.Target == childClass)
                        return reads.TryAdd(propertyId, field);
                    int comparison = Parent(writeId);
                    if (prototypeMethodCandidates.TryGetValue(comparison, out var test) &&
                        test.Class == childClass && test.InstanceMethod == writeId && test.Receiver == propertyId &&
                        classFieldPrototypeMethods.Contains((childClass, test.Name)) && CanComparePrototypeMethods())
                    {
                        methodComparisons.TryAdd(comparison, test);
                        return reads.TryAdd(propertyId, field);
                    }
                    if (property.third != 0 || property.children != 0 ||
                        write is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                        write.left != propertyId || incoming[writeId] != 1 ||
                        !publicInstanceMethods[childClass].TryGetValue(write.name, out int method) ||
                        !BindMethodCall(writeId, method, strict: true, out int callId)) return false;
                    classFieldCalls.Add(callId);
                    return reads.TryAdd(propertyId, field);
                }
                if (field.Nested?.Any(member => member.MethodSymbol != 0) == true)
                {
                    if (write is { kind: NodeKind.Assign } store && store.left == propertyId &&
                        constructorRecordFields.TryGetValue(field.Name, out int constructorStore) &&
                        constructorStore == writeId)
                        return writes.TryAdd(writeId, field);
                    if (write is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } method ||
                        method.left != propertyId || Parent(writeId) == 0 ||
                        N(Parent(writeId)) is not { kind: NodeKind.Call } invocation || invocation.left != writeId ||
                        incoming[writeId] != 1 || incoming[Parent(writeId)] != 1) return false;
                    payloadUses.Enqueue((propertyId, field.Nested));
                    return reads.TryAdd(propertyId, field);
                }
                if (field.MethodSymbol != 0)
                {
                    int target = get_symbol(field.MethodSymbol, c).function;
                    if (!captures.PlainClasses.ClosureMethods.ContainsKey(field.MethodSymbol) || target == 0 ||
                        write is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } || write.left != propertyId ||
                        !BindMethodCall(propertyId, target, strict: true, out int callId)) return false;
                    if (Calls.ContainsKey(callId) || calls.TryGetValue(callId, out int existing) && existing != field.MethodSymbol ||
                        !calls.TryAdd(callId, field.MethodSymbol) && calls[callId] != field.MethodSymbol ||
                        !reads.TryAdd(propertyId, field)) return false;
                    classFieldCalls.Add(callId);
                    return true;
                }
                if (field.CallbackSignature.symbol != 0)
                {
                    if (!callbackFields.TryGetValue(field.Name, out var callback)) return false;
                    if (callback.Store != 0 && writeId == callback.Store)
                        return writes.TryAdd(writeId, field);
                    if (IsCallbackPresenceUse(propertyId, write))
                        return reads.TryAdd(propertyId, field);
                    Node signature = field.CallbackSignature;
                    int[] callArguments = List(write.children).ToArray();
                    int[] signatureParameters = List(signature.children).ToArray();
                    bool valid = property is { third: 0, children: 0 } &&
                        write is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } &&
                        write.left == propertyId && incoming[writeId] <= 1 &&
                        callArguments.Length == signatureParameters.Length &&
                        callArguments.All(argument => N(argument).kind != NodeKind.Spread) &&
                        Enumerable.Range(0, callArguments.Length).All(index => CallbackArgumentMatches(
                            N(callArguments[index]), N(signatureParameters[index]).type, c)) &&
                        (!voidCallbackTargets.Contains(signature.symbol) ||
                            IsDiscardedExpression(writeId, c, captures, incoming)) &&
                        !captures.TypedCallbackCalls.ContainsKey(writeId) &&
                        callbackCalls.TryAdd(writeId, signature) && reads.TryAdd(propertyId, field);
                    if (valid && arrayCallbackFields.TryGetValue(field.Name, out var targets))
                        arrayCallbackCalls.Add(writeId, targets);
                    if (valid && fixedCallbackFields.TryGetValue(field.Name, out var fixedTarget))
                        fixedCallbackCalls.Add(writeId, fixedTarget);
                    if (valid && callback.Optional && !presentCallbackFields.Contains(field.Name))
                        optionalCallbackInvocations.Add(writeId, (field.Name, CallbackReceiver(receiver)));
                    return valid;
                }
                if (field.CallbackSignatureType != 0)
                {
                    if (write.kind == NodeKind.Assign && write.left == propertyId)
                    {
                        if (incoming[writeId] > 1 || property.third != 0 || property.children != 0 ||
                            write.right == 0 || !HasOp(write, "=")) return false;
                        if (callbackFields.TryGetValue(field.Name, out (int Argument, int Store, int Parameter, bool Optional) constructorCallback) &&
                            constructorCallback.Store == writeId)
                            return writes.TryAdd(writeId, field);
                        if (!ClassCallbackTarget(write.right, field.CallbackSignatureType, out var target,
                            out var ignoredParameterTypes, out var arrayParameterSymbols))
                            throw new MlirTypedRejectionException("Dynamic code is disabled. A class callback assignment needs a compatible static delegate.");
                        if (ignoredParameterTypes.Length != 0 && !ignoredCallbackParameterTypes.TryAdd(target.symbol, ignoredParameterTypes))
                            return false;
                        if (N(write.right).kind == NodeKind.Name)
                        {
                            if (callbackNameValues.TryGetValue(write.right, out var previous) && previous.symbol != target.symbol)
                                return false;
                            callbackNameValues.TryAdd(write.right, target);
                        }
                        callbackTargets.Add(target.symbol);
                        typedCallbackArrayParameters.UnionWith(arrayParameterSymbols);
                        if ((get_type(field.CallbackSignatureType, c).flags & 1) != 0)
                            voidCallbackTargets.Add(target.symbol);
                        return writes.TryAdd(writeId, field);
                    }
                    if (IsCallbackPresenceUse(propertyId, write)) return reads.TryAdd(propertyId, field);
                    if (property is not { third: 0, children: 0 } ||
                        write is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } ||
                        write.left != propertyId || incoming[writeId] > 1 ||
                        !CallbackSignatureMatchesCall(writeId, field.CallbackSignatureType, typedCallbackArrayParameters) ||
                        ((get_type(field.CallbackSignatureType, c).flags & 1) != 0 &&
                            !IsDiscardedExpression(writeId, c, captures, incoming)) ||
                        !callbackSignatureCalls.TryAdd(writeId, field.CallbackSignatureType) ||
                        !reads.TryAdd(propertyId, field)) return false;
                    if (field.Optional)
                        optionalCallbackInvocations.TryAdd(writeId, (field.Name, CallbackReceiver(receiver)));
                    return true;
                }
                if (ExternalRecord(field) && linked.ExternalConstructorRecordStores.Contains(writeId) &&
                    write.kind == NodeKind.Assign && write.left == propertyId && write.right != 0 && field.Nested != null)
                    return writes.TryAdd(writeId, field);
                if (write.kind is NodeKind.Assign or NodeKind.Update && write.left == propertyId)
                {
                    if (incoming[writeId] > 1 || property.third != 0 || property.children != 0 ||
                        write.third != 0 || write.fourth != 0 || write.children != 0) return false;
                    if (write.kind == NodeKind.Update || !HasOp(write, "="))
                    {
                        if (field.Nested != null || field.ArraySlot != 0 || field.Storage is not ("f64" or "!tsnet.number"))
                            return false;
                        if (write.kind == NodeKind.Update)
                        {
                            if (write.right != 0 || !HasOp(write, "++") && !HasOp(write, "--")) return false;
                        }
                        else if (write.right == 0 || N(write.right).type == 0 ||
                            get_type(N(write.right).type, c).kind != TypeKind.Number ||
                            !NumericFieldAssignments.Any(op => HasOp(write, op))) return false;
                        if (N(receiver).kind == NodeKind.Index) nullableIndices.Add(receiver);
                        return writes.TryAdd(writeId, field);
                    }
                    if (write.right == 0) return false;
                    var value = N(write.right);
                    if (value.type == 0 && value.kind is not (NodeKind.Null or NodeKind.Undefined)) return false;
                    var kind = value.type == 0 ? default : get_type(value.type, c).kind;
                    TypeKind arrayElement = kind == TypeKind.Array && get_type(value.type, c).element != 0
                        ? get_type(get_type(value.type, c).element, c).kind : default;
                    bool typedParameterLength = field.Storage == "f64" && kind == TypeKind.Number &&
                        value is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                        is_text(value.name, "length", c) && N(value.left) is { kind: NodeKind.Name } lengthSource &&
                        declarations[lengthSource.symbol].Count() == 1 &&
                        declarations[lengthSource.symbol].Single().Value.IsParameter && lengthSource.type != 0 &&
                        get_type(lengthSource.type, c).kind == TypeKind.Array;
                    bool arrayParameterReplacement = field.Storage is
                            MlirCapturePlan.NumericArrayStorage or MlirCapturePlan.StringArrayStorage &&
                        value is { kind: NodeKind.Name, type: not 0 } && kind == TypeKind.Array &&
                        get_type(value.type, c).element != 0 &&
                        declarations[value.symbol].Count() == 1 &&
                        declarations[value.symbol].Single().Value.IsParameter &&
                        (arrayElement == TypeKind.Any ||
                            arrayElement == TypeKind.Number && field.Storage == MlirCapturePlan.NumericArrayStorage ||
                            arrayElement == TypeKind.String && field.Storage == MlirCapturePlan.StringArrayStorage) &&
                        (!arrayReplacementParameters.TryGetValue(value.symbol, out string existingArrayStorage) ||
                            existingArrayStorage == field.Storage);
                    bool fits = constructorArrayStores.Contains(writeId) && value.kind == NodeKind.Array ||
                        arrayParameterReplacement ||
                        field.ArraySlot != 0 || PayloadArray(field) ||
                        (field.Nested != null
                        ? field.Storage == NestedRecordField && MlirCapturePlan.IsExplicitUndefined(write.right, c) ||
                            AcceptPayloadInput(write.right, field.Nested)
                        : field.Storage switch
                    {
                        "f64" => kind == TypeKind.Number && (hasDefinedNumber(write.right) || typedParameterLength),
                        "i1" => kind == TypeKind.Boolean && scalar_class_literal(write.right, kind, c),
                        "!tsnet.number" => kind == TypeKind.Number || value.kind == NodeKind.Undefined,
                        "!tsnet.optional_boolean" => kind == TypeKind.Boolean || value.kind == NodeKind.Undefined,
                        "!tsnet.optional_string" => kind == TypeKind.String || value.kind == NodeKind.Undefined,
                        "!tsnet.string" => kind == TypeKind.String && DefinedStringLiteral(write.right, c),
                        MlirCapturePlan.RegExpStorage => IsDiscardedExpression(writeId, c, captures, incoming),
                        MlirCapturePlan.PrimitiveValueStorage =>
                            value.kind == NodeKind.Null || field.Optional && value.kind == NodeKind.Undefined,
                        _ => false
                    });
                    if (!fits) return false;
                    if (field.Storage == MlirCapturePlan.RegExpStorage) payloadRegExpInputs.Add(write.right);
                    if (N(receiver).kind == NodeKind.Index) nullableIndices.Add(receiver);
                    if (ExternalRecord(field) && !IsDiscardedExpression(writeId, c, captures, incoming)) return false;
                    if (field.Nested != null) payloadUses.Enqueue((writeId, field.Nested));
                    if (arrayParameterReplacement)
                    {
                        arrayReplacementParameters[value.symbol] = field.Storage;
                        arrayReplacementReads.Add(write.right);
                    }
                    if (typedParameterLength) arrayLengthParameters.Add(N(value.left).symbol);
                    return writes.TryAdd(writeId, field);
                }
                if (ExternalRecord(field) && (write.kind != NodeKind.Property || write.left != propertyId))
                    return false;
                if (field.Nested != null)
                {
                    payloadUses.Enqueue((propertyId, field.Nested));
                    if (field.Storage == NestedRecordField) nullablePayloadReads.Add(propertyId);
                }
                else if (field.Storage != MlirCapturePlan.RegExpStorage &&
                    !ReadOnlyUse(propertyId, c, captures.Parents, stopAtOuterProperty: field.ArraySlot != 0 ||
                        PayloadArray(field) || field.Storage is MlirCapturePlan.NumericArrayStorage or
                            MlirCapturePlan.StringArrayStorage)) return false;
                if (reads.TryAdd(propertyId, field)) return true;
                bool sameRead = reads.TryGetValue(propertyId, out var existingRead) && ReferenceEquals(existingRead, field);
                return ExternalRecord(field) && sameRead;
            }
            bool IsDeclaredRecordList(int name)
            {
                int member = CompilerFunctions.field(N(klass.fourth).type, name, c);
                return member != 0 && get_type(get_field(member, c).type, c) is { kind: TypeKind.Array, element: not 0 } declared &&
                    get_type(declared.element, c).kind is TypeKind.Shape or TypeKind.Any;
            }

            bool EmptyRecordListStore(int id) => incoming[id] == 1 && MlirCapturePlan.PlainAssignment(N(id), c) &&
                N(N(id).left) is { kind: NodeKind.Property, third: 0, fourth: 0, children: 0 } &&
                N(N(id).right) is { kind: NodeKind.Array, left: 0, right: 0, third: 0, fourth: 0, children: 0,
                    constant: false } && incoming[N(id).right] == 1 &&
                N(Parent(id)) is { kind: NodeKind.Expression } statement && statement.left == id;
            var getterReads = new Dictionary<int, int>();
            var helperParameters = new Dictionary<int, int[]>();
            var pendingHelperParameters = new Queue<int>();
            var helperArguments = new HashSet<int>();
            var constructorHelperCalls = new HashSet<int>();
            var linkedWriteValues = new HashSet<int>();
            var methodArgumentSites = new Dictionary<int, int[]>();
            var classDefaults = new Dictionary<int, ClassDefault>();

            bool BindMethodCall(int propertyId, int functionId, bool strict, out int callId)
            {
                callId = Parent(propertyId);
                if (functionId == 0 || callId == 0 || unusedMethods.Contains(functionId)) return false;
                var property = N(propertyId);
                var invocation = N(callId);
                var method = N(functionId);
                int firstParameter = method.fourth == 0 ? method.children : N(method.fourth).next;
                bool allowSurplus = !hasEval && methodReceivers.ContainsKey(method.symbol) &&
                    CanDiscardSurplusMethodArguments(method, c);
                if (invocation.kind != NodeKind.Call || invocation.left != propertyId ||
                    List(invocation.children).Any(arg => N(arg).kind == NodeKind.Spread) ||
                    !MethodArgumentsFit(List(firstParameter).Select(N).ToArray(), List(invocation.children).Count(),
                        c, HasClassDefault, allowSurplus))
                    return false;
                if ((strict || captures.RootFunctions.ContainsKey(method.symbol)) &&
                    (incoming[callId] > 1 || invocation.right != 0 || invocation.third != 0 || invocation.fourth != 0 ||
                     property.third != 0 || property.children != 0 || property.fourth != 0))
                    return false;
                return calls.TryAdd(callId, method.symbol);
            }

            bool ForwardInstance(int source, int argument, int call)
            {
                var value = N(source);
                bool ownReceiver = value.kind == NodeKind.ResolveThis && methodReceivers.Any(method =>
                    method.Value != 0 && IsName(value.left, method.Value) &&
                    CallbackOwner(source, c, captures) == get_symbol(method.Key, c).function);
                bool linkedRead = nominal && linked.Reads.TryGetValue(source, out var link) && link.Target == nominalSymbol;
                if (hasEval || !ownReceiver && !linkedRead && !constructions.Contains(source) &&
                    !(value.kind == NodeKind.Name && (instanceSymbols.Contains(value.symbol) ||
                        localInstances.Contains(value.symbol) || helperParameters.ContainsKey(value.symbol)))) return false;

                var witnesses = ClosedHelperSites()[call];
                bool methodCall = !witnesses.Any();
                if (methodCall) witnesses = ClassMethodSites()[call];
                if (witnesses.Count() != 1) return false;
                var (sites, index) = witnesses.Single();
                int position = Array.IndexOf(sites.Arguments[index], argument);
                if (position < 0 || !BindInstanceParameter(sites, position, methodCall)) return false;
                helperArguments.Add(argument);
                if (ownReceiver && IsName(value.left, constructorReceiver)) constructorHelperCalls.Add(call);
                return true;
            }

            bool BindInstanceParameter(RootCallSites sites, int position, bool methodCall)
            {
                var parameter = N(List(sites.Function.children).ElementAt(position));
                int symbol = parameter.symbol;
                var fallback = linked.Defaults.GetValueOrDefault(symbol);
                if (fallback != null && (!methodCall || fallback.Target != nominalSymbol)) return false;
                if (fallback == null && (!OrdinaryForwardingParameter(parameter) || parameter.constant) || parameter.type == 0 ||
                    get_type(parameter.type, c).kind is not (TypeKind.Shape or TypeKind.Any) ||
                    declarations[symbol].Count() != 1 || !declarations[symbol].Single().Value.IsParameter ||
                    captures.Captured.Contains(symbol) || Instances.ContainsKey(symbol) || LocalInstances.ContainsKey(symbol) ||
                    payloadBindings.ContainsKey(symbol) || captures.TypedArrayBindings.ContainsKey(symbol) ||
                    captures.TypedCallbackBindings.ContainsKey(symbol)) return false;
                if (helperParameters.TryAdd(symbol, sites.Arguments.Select(actuals => actuals[position]).ToArray()))
                    pendingHelperParameters.Enqueue(symbol);
                if (fallback != null) classDefaults.TryAdd(symbol, fallback);
                if (methodCall) methodArgumentSites.TryAdd(sites.Function.symbol, sites.Calls);
                return true;
            }

            bool Use(int receiver, bool allowPrivate, bool lexicalSuper = false)
            {
                int source = receiver;
                int propertyId = Parent(receiver);
                if (propertyId == 0 || incoming[receiver] != 1 || incoming[propertyId] != 1) return false;
                if (linked.OptionConstructions.TryGetValue(receiver, out int optionClass) && nominalSymbol == optionClass)
                    return true;
                if (captures.WeakMapKeys.Contains(receiver) || captures.WeakMapKeyArguments.Contains(receiver)) return true;
                var property = N(propertyId);
                if (property.kind == NodeKind.Construct && property.left != receiver &&
                    ConstructorClassArgument(source, property)) return true;
                if (nominal && property.right == receiver &&
                    linked.Writes.TryGetValue(propertyId, out var assignment) && assignment.Target == nominalSymbol)
                    return linkedWriteValues.Add(propertyId);
                // The wrapper keeps the same checker type and cannot change
                // the layout proved for the receiver underneath it.
                while (property is { kind: NodeKind.Assert, right: 0, third: 0, fourth: 0, children: 0 } &&
                    property.left == receiver && property.type == N(receiver).type)
                {
                    assertions.Add(propertyId);
                    receiver = propertyId;
                    propertyId = Parent(receiver);
                    if (propertyId == 0 || incoming[propertyId] != 1) return false;
                    property = N(propertyId);
                }
                if (!lexicalSuper && RecordPresenceTest(receiver, c, captures.Parents).Condition != 0)
                    return true;
                if (!lexicalSuper && property.kind == NodeKind.Call && property.left != receiver)
                    return ForwardInstance(source, receiver, propertyId);
                if (property.kind != NodeKind.Property || property.left != receiver || property.right != 0 || property.name == 0)
                    return false;
                if (!lexicalSuper && property.fourth == 0 && fields.TryGetValue(property.name, out var field))
                {
                    MarkNullableReceiver();
                    return UseField(receiver, propertyId, field);
                }
                int functionId = lexicalSuper ? baseMethods.GetValueOrDefault(property.name) :
                    property.fourth == 0 ? publicMethods.GetValueOrDefault(property.name) :
                    allowPrivate ? privateMethods.GetValueOrDefault(N(property.fourth).symbol) : 0;
                if (instanceGetters.Contains(functionId))
                {
                    if (property.third != 0 || property.fourth != 0 || property.children != 0 || !ReadOnly(propertyId))
                        return false;
                    MarkNullableReceiver();
                    return getterReads.TryAdd(propertyId, N(functionId).symbol);
                }
                int comparison = Parent(propertyId);
                if (functionId != 0 && !lexicalSuper && property.fourth == 0 &&
                    prototypeMethodCandidates.TryGetValue(comparison, out var test) &&
                    test.Class == nominalSymbol && test.InstanceMethod == propertyId &&
                    baseDefinition == null && CanComparePrototypeMethods())
                {
                    MarkNullableReceiver();
                    methodComparisons.TryAdd(comparison, test);
                    return true;
                }
                if (!BindMethodCall(propertyId, functionId, lexicalSuper, out _)) return false;
                if (property.fourth != 0) privateReferences.Add(property.fourth);
                MarkNullableReceiver();
                return true;

                bool ConstructorClassArgument(int argument, Node construction)
                {
                    if (N(construction.left) is not { kind: NodeKind.Name } target ||
                        !ClassDefinitions().TryGetValue(target.symbol, out var targetDefinition)) return false;
                    var actuals = CallbackNodes(c, construction.children).ToArray();
                    int position = Array.IndexOf(actuals, argument);
                    if (position < 0) return false;
                    int targetConstructor = SoleFunction(targetDefinition.Class.right);
                    var targetFunction = N(targetConstructor);
                    if (targetFunction.kind != NodeKind.Function) return false;
                    int first = targetFunction.fourth == 0 ? targetFunction.children : N(targetFunction.fourth).next;
                    var parameters = CallbackNodes(c, first).ToArray();
                    return position < parameters.Length &&
                        LinkedClassParameters.GetValueOrDefault(N(parameters[position]).symbol) == nominalSymbol;
                }
                void MarkNullableReceiver()
                {
                    if (N(source).kind != NodeKind.Index) return;
                    nullableIndices.Add(source);
                    nullableIndices.Add(receiver);
                }
            }
            var lists = new Dictionary<int, int>();
            var moduleLists = new HashSet<int>();
            var mutableModuleLists = new HashSet<int>();
            var listAssignments = new HashSet<int>();
            var suppliedListAssignments = new HashSet<int>();
            var assignedListLiterals = new HashSet<int>();
            var aliases = new HashSet<int>();
            var listResults = new HashSet<int>();
            var listUses = new Queue<int>();
            var lengths = new HashSet<int>();
            var pushes = new HashSet<int>();
            var indices = new HashSet<int>();
            var listItems = new HashSet<int>();
            bool IncludeItem(int item)
            {
                var node = N(item);
                if (!constructions.Contains(item) && (node.kind != NodeKind.Name ||
                    !instanceSymbols.Contains(node.symbol) && !localInstances.Contains(node.symbol))) return false;
                return incoming[item] == 1 && listItems.Add(item);
            }
            foreach (var (listId, descriptor) in captures.Declarations)
            {
                var variable = descriptor.Source;
                bool moduleList = Binding(listId);
                if (variable.kind != NodeKind.Variable || variable.left == 0 || N(variable.left).kind != NodeKind.Array ||
                    !variable.constant && !moduleList || variable.fourth != 0 || descriptor.IsVar || descriptor.IsParameter ||
                    !moduleList && !LocalConstant(listId)) continue;
                var type = get_type(variable.type, c);
                if (type.kind != TypeKind.Array || type.element != N(klass.fourth).type) continue;
                if (Lists.ContainsKey(variable.symbol) || !List(N(variable.left).children).All(IncludeItem)) return;
                lists.Add(variable.symbol, variable.left);
                if (moduleList) moduleLists.Add(variable.symbol);
                if (!variable.constant) mutableModuleLists.Add(variable.symbol);
                foreach (int reference in names[variable.symbol]) listUses.Enqueue(reference);
            }
            while (listUses.TryDequeue(out int reference))
            {
                int memberId = Parent(reference);
                if (memberId == 0 || incoming[reference] != 1 || incoming[memberId] > 1) return;
                var member = N(memberId);
                if (member.kind == NodeKind.Assign)
                {
                    if (!HasOp(member, "=") || member.left == 0 || member.right == 0 ||
                        member.third != 0 || member.fourth != 0 || member.children != 0 ||
                        N(member.left) is not { kind: NodeKind.Name } destination ||
                        !mutableModuleLists.Contains(destination.symbol)) return;
                    if (member.left == reference)
                    {
                        if (!listAssignments.Add(memberId)) return;
                        if (N(member.right) is { kind: NodeKind.Array } literal)
                        {
                            if (incoming[member.right] != 1 || !List(literal.children).All(IncludeItem) ||
                                !assignedListLiterals.Add(member.right)) return;
                            SupplyAssignment(memberId);
                        }
                    }
                    else if (member.right == reference) SupplyAssignment(memberId);
                    else return;
                    continue;
                }
                if (member.left != reference || member.third != 0 || member.children != 0) return;
                if (member.kind == NodeKind.Index && member.fourth == 0 && member.right != 0 &&
                    get_type(N(member.right).type, c).kind == TypeKind.Number)
                {
                    if (!Use(memberId, false)) return;
                    indices.Add(memberId);
                }
                else if (member.kind == NodeKind.Property && member.right == 0 && member.fourth == 0)
                {
                    if (is_text(member.name, "length", c) && ReadOnly(memberId))
                        lengths.Add(memberId);
                    else if (is_text(member.name, "push", c))
                    {
                        int callId = Parent(memberId);
                        if (callId == 0 || N(callId) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } push ||
                            push.left != memberId || !List(push.children).All(IncludeItem)) return;
                        pushes.Add(callId);
                    }
                    else return;
                }
                else if (member.kind == NodeKind.Variable && member.constant && member.fourth == 0 &&
                    (Binding(memberId) || LocalConstant(memberId)))
                {
                    if (!aliases.Add(member.symbol) || lists.ContainsKey(member.symbol) || Lists.ContainsKey(member.symbol)) return;
                    if (Binding(memberId)) moduleLists.Add(member.symbol);
                    foreach (int alias in names[member.symbol]) listUses.Enqueue(alias);
                }
                else if (member.kind != NodeKind.Return || !FollowListReturn(memberId)) return;
            }
            if (!listAssignments.SetEquals(suppliedListAssignments)) return;

            void SupplyAssignment(int assignment)
            {
                if (!suppliedListAssignments.Add(assignment)) return;
                int consumer = Parent(assignment);
                if (consumer != 0 && N(consumer) is { kind: NodeKind.Expression } statement &&
                    statement.left == assignment) return;
                listUses.Enqueue(assignment);
            }

            bool FollowListReturn(int returnId)
            {
                int owner = Parent(returnId);
                if (owner == 0) return false;
                var body = N(owner);
                int bodyId = returnId;
                if (body.kind == NodeKind.Block)
                {
                    if (body.children != returnId || N(returnId).next != 0) return false;
                    bodyId = owner;
                    owner = Parent(owner);
                    if (owner == 0) return false;
                }
                var function = N(owner);
                int symbol = function.symbol;
                if (hasEval || function.kind != NodeKind.Function || function.left != bodyId ||
                    !captures.RootFunctions.ContainsKey(symbol) || get_symbol(symbol, c).function != owner ||
                    declarations.Contains(symbol) ||
                    function.right != 0 || function.fourth != 0 || function.internal_continuation ||
                    get_type(function.type, c).kind != TypeKind.Array || captures.Captured.Contains(symbol) ||
                    captures.WrittenFunctions.Contains(symbol) || functionValues.Contains(symbol) ||
                    ListResults.ContainsKey(symbol) || !listResults.Add(symbol))
                    return false;
                int count = List(function.children).Count();
                if (!List(function.children).All(id => OrdinaryForwardingParameter(N(id)))) return false;
                foreach (int name in names[symbol])
                {
                    int callId = Parent(name);
                    if (callId == 0 || incoming[name] != 1 || incoming[callId] > 1 ||
                        N(callId) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call ||
                        call.left != name || List(call.children).Count() != count ||
                        List(call.children).Any(arg => N(arg).kind == NodeKind.Spread)) return false;
                    listUses.Enqueue(callId);
                }
                return true;
            }
            if (!nominal && constructions.Count == 0 && lists.Count == 0 && staticReads.Count == 0 &&
                staticCalls.Count == 0 && staticAliases.Count == 0) return;
            if (nominal && lists.Count != 0) return;
            foreach (int construction in constructions)
                if (!boundConstructions.Contains(construction) && !listItems.Contains(construction) && !fieldConstructions.Contains(construction) &&
                    !Use(construction, false)) return;
            foreach (int symbol in instanceSymbols.Concat(localInstances))
                if (!names[symbol].All(reference => listItems.Contains(reference) || Use(reference, false))) return;
            var nullishGuards = new List<NullishOptionGuard>();
            var skippedOptionBranches = new HashSet<int>();
            HashSet<int> inlineOptionFunctions = null;
            if (constructorRecordFields.Count != 0)
                foreach (int receiver in methodReceivers.Values.Where(symbol => symbol != 0))
                foreach (int reference in names[receiver])
                {
                    int resolve = Parent(reference), recordId = Parent(resolve), memberId = Parent(recordId);
                    var record = N(recordId);
                    var member = N(memberId);
                    if (N(resolve) is not { kind: NodeKind.ResolveThis, constant: false } self || self.left != reference ||
                        record.kind != NodeKind.Property || record.left != resolve ||
                        member.kind != NodeKind.Property || member.left != recordId ||
                        !constructorRecordFields.ContainsKey(record.name) ||
                        fields[record.name].Nested.FirstOrDefault(field => field.Name == member.name) is not
                            { Storage: MlirCapturePlan.PrimitiveValueStorage, Initializer: not 0 } leaf ||
                        N(leaf.Initializer).kind != NodeKind.Null ||
                        FindNullishOptionGuard(memberId, c, captures, names, incoming) is not {} guard ||
                        guard.Declaration != 0 && !LocalConstant(guard.Declaration)) continue;
                    int owner = CallbackOwner(reference, c, captures);
                    if (owner == 0 || HasVar(owner) || guard.Declaration != 0 && HasNestedFunctions(owner)) continue;
                    if (guard.Declaration == 0)
                        inlineOptionFunctions ??= MlirCapturePlan.ClosedInlineFunctions(c, names, functionValues, incoming);
                    nullishGuards.Add(guard);
                    skippedOptionBranches.UnionWith(guard.Skipped);
                }
            bool SkipOptionUse(int syntax) =>
                InNullishOptionBranch(syntax, skippedOptionBranches, c, captures, incoming, inlineOptionFunctions);

            var superReceivers = new Dictionary<int, int>();
            var superHomes = new HashSet<int>();
            foreach (var (method, receiver) in methodReceivers)
            {
                if (receiver == 0) continue;
                foreach (int reference in names[receiver])
                {
                    if (captures.ConstructorGuardReceivers.Contains(reference)) continue;
                    if (SkipOptionUse(reference)) continue;
                    int resolve = Parent(reference);
                    if (baseDefinition != null && !baseMethodSymbols.Contains(method) && resolve != 0 &&
                        N(resolve) is { kind: NodeKind.SuperBase, constant: false, third: 0, fourth: 0, children: 0 } super &&
                        super.right == reference && IsName(super.left, inner.symbol))
                    {
                        if (incoming[reference] != 1 || incoming[super.left] != 1 || Parent(super.left) != resolve ||
                            CallbackOwner(reference, c, captures) != get_symbol(method, c).function ||
                            !Use(resolve, false, lexicalSuper: true)) return;
                        superReceivers.Add(resolve, reference);
                        superHomes.Add(super.left);
                        continue;
                    }
                    if (resolve == 0 || incoming[reference] != 1 || N(resolve).kind != NodeKind.ResolveThis || N(resolve).constant ||
                        N(resolve).left != reference || !Use(resolve, true)) return;
                }
            }
            if (baseDefinition != null &&
                names[inner.symbol].Any(read => read != staticRead && read != resultRead && !superHomes.Contains(read))) return;
            if (nominal)
                foreach (var (reference, target) in linked.Reads)
                {
                    if (target.Target != nominalSymbol) continue;
                    var parent = N(Parent(reference));
                    if (parent.kind == NodeKind.Assign && parent.left == reference) continue;
                    if (parent.kind == NodeKind.Variable && linked.Defaults.TryGetValue(parent.symbol, out var fallback) &&
                        fallback.Source == reference) continue;
                    if (!Use(reference, false)) return;
                }
            foreach (var fallback in linked.Defaults.Values)
                if (fallback.Target == nominalSymbol &&
                    (!methodSites.TryGetValue(fallback.Method, out var sites) ||
                        !BindInstanceParameter(sites, fallback.Position, methodCall: true))) return;
            while (pendingHelperParameters.TryDequeue(out int parameter))
                if (!names[parameter].All(reference => Use(reference, false))) return;
            // Forwarding cycles are fine once every entry into them comes from a
            // construction or receiver of this exact class.
            if (helperParameters.Any(entry => entry.Value.Any(actual => !helperArguments.Contains(actual) &&
                !(classDefaults.ContainsKey(entry.Key) && RecordDefaultArgumentMissing(actual, c))))) return;
            foreach (int brand in brands)
                if (!names[brand].All(reference => privateReferences.Contains(reference) ||
                    PrivateBrandDeclaration(reference) || InUnusedMethod(reference))) return;

            bool InUnusedMethod(int reference)
            {
                if (unusedMethods.Count == 0) return false;
                int owner = UniqueEnclosingFunction(reference);
                return unusedMethods.Contains(owner) || unusedMethodBodies.Contains(owner);
            }

            Dictionary<int, (Node Parameter, int[] Inputs)> listParameterInputs = null;
            ILookup<int, int> childListFormals = null;
            ILookup<int, (Node Parameter, int[] Inputs)> forwardedLocals = null;
            ILookup<int, int> forwardedPushes = null;

            void InferSavedListRows()
            {
                if (recordListInitializers.Count == 0 || constructorRecordFields.Count == 0) return;
                var candidateLists = new Dictionary<int, (RecordList Plan, Field[] Layout)>();
                foreach (var (name, initialization) in constructorRecordFields)
                {
                    int literal = N(initialization).right;
                    var field = fields[name];
                    if (N(literal).kind != NodeKind.Object || !payloadLiterals.TryGetValue(literal, out var original) ||
                        !ReferenceEquals(writes.GetValueOrDefault(initialization), field) ||
                        writes.Any(write => write.Key != initialization && ReferenceEquals(write.Value, field))) continue;
                    int member = CompilerFunctions.field(declaredInstanceType, name, c);
                    if (member == 0) continue;
                    int stateType = get_field(member, c).type;
                    int[] rootReads = reads.Where(read => ReferenceEquals(read.Value, field)).Select(read => read.Key).ToArray();
                    if (rootReads.Any(read => N(Parent(read)).left != read || RecordReadName(N(Parent(read)), c) == 0))
                        continue;

                    var savedFields = new Dictionary<int, Field>();
                    var savedInputs = new Dictionary<int, (int List, Field[] Layout)>();
                    bool compatible = true;
                    foreach (int read in rootReads)
                    {
                        int access = Parent(read);
                        int child = RecordReadName(N(access), c);
                        if (original.Any(item => item.Name == child) || InheritedObjectProperty(child, c) ||
                            N(access).kind != NodeKind.Property) continue;
                        int declaredChild = CompilerFunctions.field(stateType, child, c);
                        int store = Parent(access);
                        var assignment = N(store);
                        if (declaredChild == 0 || !get_field(declaredChild, c).optional || incoming[store] != 1 ||
                            assignment.left != access || !MlirCapturePlan.PlainAssignment(assignment, c) ||
                            !TryListRow(assignment.right, out int list, out var layout)) continue;
                        if (savedFields.TryGetValue(child, out var existing) && !CompatiblePayloadCopy(existing.Nested, layout))
                        {
                            compatible = false;
                            break;
                        }
                        savedFields.TryAdd(child, new(child, 0, NestedRecordField, layout, Optional: true));
                        savedInputs.Add(assignment.right, (list, layout));
                    }
                    if (!compatible || savedFields.Count == 0) continue;
                    if (exposesObjectPrototype ??= MlirCapturePlan.MayExposeObjectPrototype(c)) return;
                    foreach (var (input, witness) in savedInputs) listRowStores.Add(input, witness);

                    // Only this constructor literal creates the state record, and every root use
                    // is a named field access. Publish one extended layout to those uses.
                    Field[] extended = [..original, ..savedFields.Values];
                    var state = field with { Nested = extended };
                    fields[name] = state;
                    writes[initialization] = state;
                    payloadLiterals[literal] = extended;
                    payloadInputs[literal] = extended;
                    foreach (int read in rootReads) reads[read] = state;
                    var uses = payloadUses.ToArray();
                    payloadUses.Clear();
                    foreach (var use in uses)
                        payloadUses.Enqueue(ReferenceEquals(use.Layout, field.Nested) ? (use.Syntax, extended) : use);
                }

                bool TryListRow(int source, out int literal, out Field[] layout)
                {
                    literal = 0;
                    layout = null;
                    var item = N(source);
                    int receiver;
                    if (item is { kind: NodeKind.Index, right: not 0 } && N(item.right).type != 0 &&
                        get_type(N(item.right).type, c).kind == TypeKind.Number)
                        receiver = item.left;
                    else if (RecordListAtCall(item, c))
                        receiver = item.kind == NodeKind.OptionalChain ? item.left : N(item.left).left;
                    else return false;
                    var list = OwnedList(receiver);
                    bool forwarded = list == null;
                    if (forwarded) list = ForwardedList(receiver, allowSuppliedLists: true);
                    if (list == null) return false;
                    int write = recordListInitializers[list.Name];
                    var attachment = constructorListAttachments.GetValueOrDefault(list.Name);
                    literal = attachment?.Literal ?? ClassListLiteral(list, write);
                    if (!candidateLists.TryGetValue(literal, out var candidate))
                    {
                        var uses = reads.Where(read => ReferenceEquals(read.Value, list)).Select(read => read.Key)
                            .Where(read => !IsReturnedClassList(read) && !IsForwardedClassList(read) &&
                                !IsClassListAttachmentRead(read, attachment));
                        var plan = PlanClassList(list.Name, literal, uses);
                        candidate = (plan, plan == null ? null : ClassListElementLayout(plan));
                        candidateLists.Add(literal, candidate);
                    }
                    layout = candidate.Layout;
                    return layout != null &&
                        (forwarded || candidate.Plan.Indices.Contains(source) || candidate.Plan.AtReads.Contains(source));
                }

            }

            Field OwnedList(int syntax) => reads.TryGetValue(syntax, out var field) &&
                ReferenceEquals(fields.GetValueOrDefault(field.Name), field) &&
                recordListInitializers.ContainsKey(field.Name) ? field : null;

            int ClassListLiteral(Field field, int write) => write == 0 ? field.Initializer : N(write).right;

            Dictionary<int, (Node Parameter, int[] Inputs)> ListParameters() =>
                listParameterInputs ??= ClosedClassCallSites(c, captures, names, incoming,
                        calls.Where(call => methodReceivers.ContainsKey(call.Value)), _ => true, supportsListDefaults: true)
                    .SelectMany(site => List(site.Function.children).Select((parameter, position) =>
                        (Parameter: N(parameter), Inputs: site.Arguments.Select(actuals => actuals[position]).ToArray())))
                    .ToDictionary(entry => entry.Parameter.symbol);

            Field ForwardedList(int receiver, bool allowSuppliedLists = false)
            {
                if (N(receiver).kind != NodeKind.Name) return null;
                // This only seeds the layout. Final list selection audits all callers,
                // including sites published after this class has been selected.
                var listParameters = ListParameters();
                Field origin = null;
                var pending = new Stack<int>([receiver]);
                var visited = new HashSet<int>();
                var expandedLocals = new HashSet<int>();
                while (pending.TryPop(out int candidate))
                {
                    if (!visited.Add(candidate)) continue;
                    if (OwnedList(candidate) is {} field)
                    {
                        if (origin != null && !ReferenceEquals(origin, field)) return null;
                        origin = field;
                        continue;
                    }
                    if (incoming[candidate] != 1 || N(candidate) is not { kind: NodeKind.Name } local ||
                        declarations[local.symbol].Count() != 1) return null;
                    var (declaration, binding) = declarations[local.symbol].Single();
                    if (LocalConstant(declaration) && captures.BindingPrecedes(declaration, candidate, incoming, c))
                    {
                        int initializer = binding.Source.left;
                        if (initializer == 0) return null;
                        if (allowSuppliedLists && incoming[initializer] == 1 &&
                            OrdinaryRecordListLiteral(N(initializer)) && N(initializer).children != 0)
                            continue;
                        if (!EmptyRecordListLiteral(N(initializer)))
                            pending.Push(initializer);
                        else if (incoming[initializer] != 1) return null;
                        else if (expandedLocals.Add(local.symbol))
                        {
                            // An empty local can share a row layout with an owning list
                            // through the other arguments of the same closed parameters.
                            forwardedLocals ??= listParameters.Values.SelectMany(site => site.Inputs
                                    .Where(input => input != 0 && N(input).kind == NodeKind.Name)
                                    .Select(input => (N(input).symbol, Site: site)))
                                .ToLookup(entry => entry.symbol, entry => entry.Site);
                            foreach (var site in forwardedLocals[local.symbol]) FollowArguments(site);
                        }
                    }
                    else if (binding.IsParameter && listParameters.TryGetValue(local.symbol, out var site))
                        FollowArguments(site);
                    else return null;
                }
                return origin;

                void FollowArguments((Node Parameter, int[] Inputs) site)
                {
                    foreach (int input in site.Inputs)
                    {
                        if (EmptyArrayDefault(site.Parameter, c) && RecordDefaultArgumentMissing(input, c) ||
                            incoming[input] == 1 && (EmptyRecordListLiteral(N(input)) ||
                                allowSuppliedLists && OrdinaryRecordListLiteral(N(input)))) continue;
                        pending.Push(input);
                    }
                }
            }
            IEnumerable<(int Field, int Call)> FindForwardedPushes()
            {
                var pending = new Stack<int>(ListParameters().Keys);
                var seen = new HashSet<int>();
                while (pending.TryPop(out int symbol))
                {
                    if (!seen.Add(symbol)) continue;
                    foreach (int reference in names[symbol])
                    {
                        if (incoming[reference] != 1 || InUnusedMethod(reference) || SkipOptionUse(reference) ||
                            captures.InDeadBranch(reference, c, incoming)) continue;
                        int member = Parent(reference);
                        var access = N(member);
                        if (access.left != reference || incoming[member] != 1) continue;
                        if (LocalConstant(member))
                        {
                            pending.Push(access.symbol);
                            continue;
                        }
                        int call = Parent(member);
                        var operation = N(call);
                        if (incoming[call] == 1 && operation.children != 0 &&
                            MlirCapturePlan.MethodReceiver(operation, "push", c) == reference &&
                            ForwardedList(reference) is {} list)
                            yield return (list.Name, call);
                    }
                }
            }

            Dictionary<(int List, int Initializer), Field[]> producerListFields = null;
            HashSet<int> activeReturnedLists = null;
            if (hasEval && payloadLiterals.Count != 0) return;
            InferSavedListRows();
            while (payloadUses.TryDequeue(out var use))
            {
                if (SkipOptionUse(use.Syntax)) continue;
                int parent = Parent(use.Syntax);
                var consumer = parent != 0 ? N(parent) : default;
                if (nullablePayloadReads.Contains(use.Syntax) || N(use.Syntax) is { kind: NodeKind.Name } local &&
                    nullablePayloadBindings.Contains(local.symbol))
                {
                    if (IsTruthRead(use.Syntax, c, captures.Parents, incoming)) continue;
                    int member = consumer.left == use.Syntax && incoming[parent] == 1
                        ? OptionalRecordScalarMember(consumer, c, incoming) : 0;
                    if (member != 0)
                    {
                        var scalar = use.Layout.FirstOrDefault(field => field.Name == member);
                        if (!OwnRecordScalar(scalar) || !optionalPayloadScalarReads.TryAdd(parent, scalar)) return;
                        continue;
                    }
                }
                if (consumer.kind == NodeKind.Property && consumer.left == use.Syntax &&
                    payloadLiterals.ContainsKey(Parent(parent)) && payloadInputs.TryGetValue(use.Syntax, out var initializer))
                {
                    if (!MatchPayloadLayout(use.Layout, initializer)) return;
                    continue;
                }
                if (parent != 0 && consumer.kind == NodeKind.Property && consumer.left == use.Syntax &&
                    consumer.right == 0 && consumer.third == 0 && consumer.fourth == 0 && consumer.children == 0)
                {
                    var field = use.Layout.FirstOrDefault(member => member.Name == consumer.name);
                    if (incoming[parent] > 1 || incoming[use.Syntax] != 1 || field == null || !UseField(use.Syntax, parent, field))
                        return;
                }
                else if (parent != 0 && consumer.kind == NodeKind.Variable && consumer.left == use.Syntax)
                {
                    if (!BindPayload(parent, use.Layout, 48)) return;
                }
                else if (incoming[use.Syntax] == 1 && (captures.WeakMapKeys.Contains(use.Syntax) ||
                    captures.WeakMapKeyArguments.Contains(use.Syntax))) continue;
                else if (consumer.kind == NodeKind.Call && consumer.left != use.Syntax)
                {
                    if (staticConstructorOptions.Contains(use.Syntax))
                    {
                        if (!MatchPayloadLayout(use.Layout, payloadInputs[use.Syntax])) return;
                        continue;
                    }
                    var witnesses = ClosedHelperSites()[parent];
                    if (witnesses.Count() != 1) return;
                    var (sites, index) = witnesses.Single();
                    if (!BindPayloadArgument(use.Syntax, use.Layout, sites, index)) return;
                }
                else if (N(use.Syntax).kind != NodeKind.Assign || parent != 0 &&
                    (consumer.kind != NodeKind.Expression || consumer.left != use.Syntax))
                    deferredPayloadUses.Add(use);
            }
            foreach (var use in deferredPayloadUses)
            {
                if (linked.PayloadCopies.TryGetValue(Parent(use.Syntax), out int read) && read == use.Syntax) continue;
                if (payloadInputs.TryGetValue(use.Syntax, out var expected))
                {
                    if (!MatchPayloadLayout(use.Layout, expected)) return;
                    continue;
                }
                int parent = Parent(use.Syntax);
                var reference = N(use.Syntax);
                if (reference.kind != NodeKind.Name || incoming[use.Syntax] != 1 || incoming[parent] != 1) return;
                if (N(parent).right == use.Syntax && RetainedOptionReference(parent) != 0 &&
                    payloadBindings.TryGetValue(reference.symbol, out var defaults) && defaults.Binding.Scope == 0)
                {
                    // Another constructor may use the same module record.
                    // Require that constructor to prove this exact read too.
                    sharedFallbackReads.Add(use.Syntax);
                    continue;
                }
                if (N(parent).kind != NodeKind.Construct || !List(N(parent).children).Contains(use.Syntax) ||
                    !payloadConstructorArguments.TryAdd(use.Syntax, use.Layout)) return;
            }
            foreach (var (syntax, expected) in payloadInputs)
            {
                var value = N(syntax);
                int destination = Parent(syntax);
                if (linked.PayloadCopies.TryGetValue(destination, out int copyRead) && copyRead == syntax &&
                    writes.GetValueOrDefault(destination)?.Nested is {} copied && MatchPayloadLayout(copied, expected)) continue;
                if (value.kind == NodeKind.Property && (!reads.TryGetValue(syntax, out var read) ||
                    read.Nested == null || !MatchPayloadLayout(read.Nested, expected))) return;
                if (value.kind == NodeKind.Assign && (!writes.TryGetValue(syntax, out var write) ||
                    write.Nested == null || !MatchPayloadLayout(write.Nested, expected))) return;
            }
            // Each base must still be a proved field read. The payload plan
            // checks all live producers and stores before publishing any guard.
            if (nullishGuards.Any(guard => reads.GetValueOrDefault(guard.Base) is not
                { Storage: MlirCapturePlan.PrimitiveValueStorage, Initializer: not 0 } field ||
                N(field.Initializer).kind != NodeKind.Null)) return;

            var checkedArrays = new Dictionary<int, ArrayField>();
            if (helperParameters.Keys.Any(payloadBindings.ContainsKey)) return;
            var memberInvocations = calls.Keys.Concat(getterReads.Keys).Concat(constructorHelperCalls);
            if (nominal)
                foreach (var ((_, name), link) in linked.Fields.Where(entry =>
                    entry.Key.Class == nominalSymbol && (entry.Value.Field.Initializer == 0 ||
                        MlirCapturePlan.IsExplicitUndefined(entry.Value.Field.Initializer, c))))
                {
                    if (constructorBody == 0) continue;
                    var fieldReads = linked.Reads.Where(read => ReferenceEquals(read.Value, link)).Select(read => read.Key).ToArray();
                    bool unownedFieldRead = false;
                    foreach (int read in fieldReads)
                    {
                        if (read <= 0 || read > c.node_store.count()) { unownedFieldRead = true; break; }
                        if (InConstructor(read)) continue;
                        int function = CallbackOwner(read, c, captures);
                        if (function <= 0 || function > c.node_store.count() ||
                            !methodReceivers.ContainsKey(get_node(function, c).symbol))
                        {
                            unownedFieldRead = true;
                            break;
                        }
                    }
                    if (unownedFieldRead) continue;
                    var fieldWrites = linked.Writes.Where(write => ReferenceEquals(write.Value, link)).Select(write => write.Key).ToArray();
                    var readsInConstructor = fieldReads.Concat(memberInvocations).Where(InConstructor).ToHashSet();
                    var writesInConstructor = fieldWrites.Where(InConstructor).ToHashSet();
                    if (writesInConstructor.Count != 0 && captures.ReadsHaveValue(0, false,
                        readsInConstructor, writesInConstructor, c, incoming,
                        parameterBody: N(constructorId).left, requiredOnExit: true))
                    {
                        // Only suppress the missing-value path when every normal constructor exit
                        // assigns this field before a constructor read or call can observe it.
                        ConstructorInitializedLinkedFields.Add(link.Field);
                        ConstructorInitializedLinkedReads.UnionWith(fieldReads);
                    }
                }
            foreach (var (name, callback) in callbackFields)
            {
                if (callback.Store == 0 || callback.Optional && !presentCallbackFields.Contains(name)) continue;
                var readsInConstructor = reads.Where(read => read.Value.Name == name && read.Value.CallbackSignature.symbol != 0)
                    .Select(read => read.Key).Concat(memberInvocations).Where(InConstructor).ToHashSet();
                if (!captures.ReadsHaveValue(0, false, readsInConstructor, [callback.Store], c, incoming,
                    parameterBody: N(constructorId).left, requiredOnExit: true,
                    followedBranches: captures.ConstructorGuardStatements)) return;
            }
            foreach (var group in optionalCallbackInvocations.ToLookup(call =>
                (call.Value.Field, call.Value.Receiver, Function: CallbackOwner(call.Key, c, captures))))
            {
                var (name, receiver, function) = group.Key;
                if (receiver == 0 || function == 0 ||
                    !captures.ReadsHaveValue(0, false, group.Select(call => call.Key).ToHashSet(), [], c, incoming,
                        parameterBody: N(function).left, presenceOnTrue: Presence)) return;

                bool? Presence(int test)
                {
                    var value = N(test);
                    if (value is { kind: NodeKind.Unary, left: not 0 } && HasOp(value, "!")) return !Presence(value.left);
                    return value.kind == NodeKind.Property && reads.TryGetValue(test, out var field) &&
                        field.Name == name && (field.CallbackSignature.symbol != 0 || field.CallbackSignatureType != 0) &&
                        CallbackReceiver(value.left) == receiver ? true : null;
                }
            }
            foreach (var field in arrayFields)
            {
                int initializer = Marker(field.Initializer, "undefined") ? 0 : field.Initializer;
                var fieldReads = reads.Where(read => read.Value.ArraySlot == field.ArraySlot).Select(read => read.Key).ToArray();
                var fieldWrites = writes.Where(write => write.Value.ArraySlot == field.ArraySlot).Select(write => write.Key).ToArray();
                if (initializer == 0)
                {
                    if (constructorBody == 0) return;
                    int body = N(constructorId).left;
                    var readsInConstructor = fieldReads.Concat(memberInvocations).Where(InConstructor).ToHashSet();
                    if (!captures.ReadsHaveValue(0, false, readsInConstructor, fieldWrites.Where(InConstructor).ToHashSet(),
                        c, incoming, parameterBody: body, requiredOnExit: true)) return;
                }
                checkedArrays.Add(field.ArraySlot, new(field.Storage, initializer, fieldReads, fieldWrites));
            }
            foreach (var (name, write) in constructorRecordFields)
            {
                var field = fields[name];
                var beforeInitialization = reads.Where(read => ReferenceEquals(read.Value, field)).Select(read => read.Key)
                    .Concat(memberInvocations).Where(InConstructor).ToHashSet();
                if (!writes.ContainsKey(write) ||
                    !captures.ReadsHaveValue(0, false, beforeInitialization, [write], c, incoming,
                        parameterBody: N(constructorId).left, requiredOnExit: true)) return;
            }
            var classListPlans = new List<(int Field, RecordList Plan, ClassRecordListLayout Layout, int[] ForwardedReads)>();
            var classAttachmentPlans = new List<(int Id, ListAttachment Attachment, int[] FieldReads)>();
            ILookup<int, int> ListReturnStatements() =>
                classListReturnStatements ??= Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Return)
                    .ToLookup(id => CallbackOwner(id, c, captures));

            (int Literal, Field[] Fields)[] DescribeListProducer(int item, Func<int, Field[]> describeLiteral)
            {
                int remainingReturns = 128;
                return DescribeProducer(item, describeLiteral, 48, ref remainingReturns);
            }

            string ProducerStringStorage(int value) => captures.IsRegExpStringRead(value)
                ? "!tsnet.optional_string" : OptionalStringStorage(value, c);

            Field[] DescribeProducerLiteral(int literal, int list) => LiteralFields(literal, c, leafStorage: ProducerStringStorage,
                describeField: (_, property) => DescribeListField(N(property), list),
                packedPrimitive: value => captures.IsPackedPrimitive(value, c));

            Field DescribeListField(Node property, int list)
            {
                int initializer = property.left;
                var value = N(initializer);
                if (value.kind is not (NodeKind.Call or NodeKind.Name or NodeKind.Array) || value.type == 0 ||
                    InheritedObjectProperty(property.name, c)) return null;
                var type = get_type(value.type, c).kind;
                if (type != TypeKind.Array && (value.kind != NodeKind.Name || type != TypeKind.Any) &&
                    !EmptyRecordListLiteral(value)) return null;
                producerListFields ??= [];
                var key = (list, initializer);
                if (!producerListFields.TryGetValue(key, out var rows))
                    producerListFields.Add(key, rows = value.kind switch
                    {
                        NodeKind.Call => DescribeReturnedList(initializer),
                        NodeKind.Name => DescribeListParameter(initializer, value.symbol, list, property.name),
                        _ => EmptyRecordListLiteral(value) ? DescribeListFromWrites(list, property.name) : null,
                    });
                return rows == null ? null : new(property.name, initializer, NestedListField, RowLayout: rows);
            }

            Field[] DescribeListParameter(int read, int symbol, int list, int field)
            {
                if (incoming[read] != 1 || captures.Captured.Contains(symbol) || declarations[symbol].Count() != 1 ||
                    !ListParameters().TryGetValue(symbol, out var site)) return null;
                var (declaration, binding) = declarations[symbol].Single();
                bool hasDefault = EmptyArrayDefault(site.Parameter, c);
                if (!binding.IsParameter || !hasDefault && !OrdinaryForwardingParameter(site.Parameter) ||
                    CallbackOwner(read, c, captures) != CallbackOwner(declaration, c, captures) ||
                    names[symbol].Any(use => !captures.InDeadBranch(use, c, incoming) &&
                        !ReadOnlyUse(use, c, captures.Parents, stopAtOuterProperty: true))) return null;

                Field[] layout = null;
                foreach (int input in site.Inputs)
                {
                    // Empty arrays can use the inferred layout, but cannot establish it.
                    if (hasDefault && RecordDefaultArgumentMissing(input, c) ||
                        incoming[input] == 1 && EmptyRecordListLiteral(N(input))) continue;
                    var rows = DescribeReturnedList(input);
                    if (rows == null || layout != null && !SameFieldLayout(layout, rows)) return null;
                    layout ??= rows;
                }
                return layout ?? DescribeListFromWrites(list, field);
            }

            Field[] DescribeListFromWrites(int list, int field)
            {
                var formals = new HashSet<int>();
                int[] pushes = ChildListPushes(list, field, formals).ToArray();
                var plan = PlanClosedRecordList(0, 0, 0, nested: false, [], c, captures, names, declarations, incoming,
                    density: null, allowDifferentRows: true,
                    describeProducer: item => DescribeListProducer(item, DescribeChildLiteral),
                    forwardedPushes: () => pushes);
                return plan == null ? null : ClassListElementLayout(plan);

                Field[] DescribeChildLiteral(int literal) => LiteralFields(literal, c, leafStorage: ProducerStringStorage,
                    describeField: (_, property) => DescribeFreshListField(N(property)),
                    packedPrimitive: value => captures.IsPackedPrimitive(value, c));

                Field DescribeFreshListField(Node property)
                {
                    int initializer = property.left;
                    int source = initializer;
                    if (N(initializer) is { kind: NodeKind.Name } local)
                    {
                        source = ConstantInitializer(local.symbol);
                        if (source == 0 || incoming[initializer] != 1) return null;
                        int declaration = declarations[local.symbol].Single().Key;
                        if (!LocalConstant(declaration) || !captures.BindingPrecedes(declaration, initializer, incoming, c) ||
                            CallbackOwner(declaration, c, captures) != CallbackOwner(initializer, c, captures)) return null;
                    }
                    var value = N(source);
                    if (value.kind != NodeKind.Call || value.type == 0 || get_type(value.type, c).kind != TypeKind.Array ||
                        InheritedObjectProperty(property.name, c)) return null;
                    var rows = DescribeReturnedList(source, allowQueuedReturn: false);
                    if (rows != null) return new(property.name, initializer, NestedListField, RowLayout: rows);
                    // This only proposes a row layout. The record graph must prove the exact returned list.
                    if (FindProducerFunction(source, out var target) &&
                        List(target.children).Any(parameter => formals.Contains(N(parameter).symbol)))
                        return new(property.name, initializer, SelfListField);
                    return null;
                }
            }

            IEnumerable<int> ChildListReferences(int list, int field)
            {
                var parentLayout = fields[list];
                foreach (int read in reads.Where(entry => ReferenceEquals(entry.Value, parentLayout)).Select(entry => entry.Key))
                {
                    int row = Parent(read);
                    var access = N(row);
                    if (incoming[read] != 1 || incoming[row] != 1 || access.left != read ||
                        access.third != 0 || access.fourth != 0 || access.children != 0) continue;
                    if (access.kind == NodeKind.Property)
                    {
                        int call = Parent(row);
                        if (incoming[call] != 1 || N(call).left != row || !RecordListAtCall(N(call), c)) continue;
                        row = call;
                    }
                    else if (access.kind != NodeKind.Index || N(access.right).type == 0 ||
                        get_type(N(access.right).type, c).kind != TypeKind.Number) continue;
                    int consumer = Parent(row);
                    var uses = LocalConstant(consumer) && N(consumer).left == row &&
                        !captures.Captured.Contains(N(consumer).symbol)
                        ? names[N(consumer).symbol].Where(use => captures.BindingPrecedes(consumer, use, incoming, c) &&
                            CallbackOwner(use, c, captures) == CallbackOwner(consumer, c, captures))
                        : Enumerable.Repeat(row, 1);
                    foreach (int use in uses)
                    {
                        int child = Parent(use);
                        var member = N(child);
                        if (incoming[use] != 1 || incoming[child] != 1 || member.left != use ||
                            RecordReadName(member, c) != field) continue;
                        yield return child;
                    }
                }
            }

            ILookup<int, int> ChildListFormals() =>
                childListFormals ??= ListParameters().Where(entry => OrdinaryForwardingParameter(entry.Value.Parameter) ||
                        EmptyArrayDefault(entry.Value.Parameter, c))
                    .SelectMany(entry => entry.Value.Inputs.Where(input => input != 0)
                        .Select(input => (Input: input, Symbol: entry.Key)))
                    .ToLookup(entry => entry.Input, entry => entry.Symbol);

            IEnumerable<int> ChildListPushes(int list, int field, HashSet<int> formals)
            {
                var pending = new Queue<int>(ChildListReferences(list, field));
                var visited = new HashSet<int>();
                var symbols = new HashSet<int>();
                while (pending.TryDequeue(out int read))
                {
                    if (!visited.Add(read) || incoming[read] != 1 || SkipOptionUse(read) ||
                        captures.InDeadBranch(read, c, incoming)) continue;
                    int parent = Parent(read);
                    int call = Parent(parent);
                    if (incoming[parent] != 1) continue;
                    if (incoming[call] == 1 && MlirCapturePlan.MethodReceiver(N(call), "push", c) == read)
                        yield return call;
                    if (LocalConstant(parent) && N(parent).left == read)
                        AddReferences(N(parent).symbol, parent);
                    foreach (int symbol in ChildListFormals()[read]) AddReferences(symbol, 0);
                }

                void AddReferences(int symbol, int declaration)
                {
                    if (declarations[symbol].Count() != 1 || !symbols.Add(symbol)) return;
                    // The class omission replay rechecks captures before choosing the final list flow.
                    if (captures.Captured.Contains(symbol) &&
                        !CapturesInSkippedOptions(declarations[symbol].Single().Key, symbol)) return;
                    if (declaration == 0) formals.Add(symbol);
                    foreach (int use in names[symbol])
                        if (declaration == 0 || captures.BindingPrecedes(declaration, use, incoming, c) &&
                            CallbackOwner(declaration, c, captures) == CallbackOwner(use, c, captures))
                            pending.Enqueue(use);
                }
            }

            Field[] DescribeReturnedList(int call, bool allowQueuedReturn = true)
            {
                if (!FindProducerFunction(call, out var factory) ||
                    RecordReturnExpressions(factory, c, captures, ListReturnStatements(), incoming) is not [var exit] ||
                    incoming[exit] != 1 || N(exit) is not { kind: NodeKind.Name, symbol: not 0 } result ||
                    declarations[result.symbol].Count() != 1 || captures.Captured.Contains(result.symbol))
                    return null;
                var (declaration, binding) = declarations[result.symbol].Single();
                if (binding.IsParameter)
                {
                    if (!allowQueuedReturn) return null;
                    activeReturnedLists ??= [];
                    if (activeReturnedLists.Count >= 48 || !activeReturnedLists.Add(factory.symbol)) return null;
                    try { return DescribeQueuedReturn(result.symbol); }
                    finally { activeReturnedLists.Remove(factory.symbol); }
                }
                int literal = binding.Source.left;
                if (!LocalConstant(declaration) || !EmptyRecordListLiteral(N(literal)) ||
                    incoming[literal] != 1 ||
                    CallbackOwner(exit, c, captures) != CallbackOwner(declaration, c, captures) ||
                    !captures.BindingPrecedes(declaration, exit, incoming, c)) return null;
                // The final list analysis still has to prove the initializer's layout at every call.
                var uses = names[result.symbol].Where(use => use != exit && !captures.InDeadBranch(use, c, incoming));
                var plan = PlanClosedRecordList(result.symbol, declaration, literal, nested: false,
                    uses, c, captures, names, declarations, incoming, density: null, allowDifferentRows: true);
                return plan == null ? null : ClassListElementLayout(plan);
            }

            Field[] DescribeQueuedReturn(int symbol)
            {
                Field[] layout = null;
                foreach (int read in names[symbol])
                {
                    if (captures.InDeadBranch(read, c, incoming)) continue;
                    int property = Parent(read);
                    var member = N(property);
                    if (incoming[read] != 1 || incoming[property] != 1 || member.left != read ||
                        RecordReadName(member, c) == 0 || InheritedObjectProperty(member.name, c)) continue;
                    int literal = Parent(property);
                    if (incoming[literal] != 1 || N(literal) is not
                        { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false }) continue;
                    int push = Parent(literal);
                    var call = N(push);
                    if (incoming[push] != 1 || call.children != literal || N(literal).next != 0 ||
                        OwnedList(MlirCapturePlan.MethodReceiver(call, "push", c)) is not {} queue) continue;
                    var child = DescribeListParameter(read, symbol, queue.Name, member.name);
                    if (child == null || layout != null && !SameFieldLayout(layout, child)) return null;
                    layout ??= child;
                }
                return layout;
            }

            (int Literal, Field[] Fields)[] DescribeProducer(int source, Func<int, Field[]> describeLiteral,
                int budget, ref int remainingReturns)
            {
                for (; ; budget--)
                {
                    if (budget <= 0 || incoming[source] != 1) return [];
                    var reference = N(source);
                    if (RecordAsAssertion(reference, c))
                    {
                        source = reference.left;
                        continue;
                    }
                    if (reference.kind != NodeKind.Name) break;
                    if (declarations[reference.symbol].Count() != 1) return [];
                    var (declaration, binding) = declarations[reference.symbol].Single();
                    if (binding is not { IsVar: false, IsParameter: false, Scope: > 0,
                            Source: { kind: NodeKind.Variable, left: not 0 } local } ||
                        CallbackOwner(declaration, c, captures) != CallbackOwner(source, c, captures) ||
                        !captures.BindingPrecedes(declaration, source, incoming, c)) return [];
                    if (captures.Captured.Contains(reference.symbol) &&
                        (local.constant || !CapturesInSkippedOptions(declaration, reference.symbol))) return [];
                    if (!local.constant)
                        return DescribeMutableProducer(declaration, local, describeLiteral, budget - 1, ref remainingReturns);
                    source = local.left;
                }
                if (N(source).kind == NodeKind.Object)
                    return describeLiteral(source) is {} fields
                        ? [(source, fields)] : [];
                if (!FindProducerFunction(source, out var function)) return [];
                int literal = SoleReturn(function, c);
                int[] exits = literal != 0 ? [literal] :
                    RecordReturnExpressions(function, c, captures, ListReturnStatements(), incoming, out _);
                var rows = new List<(int Literal, Field[] Fields)>();
                foreach (int exit in exits)
                {
                    if (MlirCapturePlan.IsExplicitUndefined(exit, c)) continue;
                    if (incoming[exit] != 1) return [];
                    if (N(exit).kind == NodeKind.Object)
                    {
                        if (describeLiteral(exit) is not {} fields) return [];
                        rows.Add((exit, fields));
                        continue;
                    }
                    // Share a budget across return branches of the same pushed value.
                    if (remainingReturns-- == 0) return [];
                    var forwarded = DescribeProducer(exit, describeLiteral, budget - 1, ref remainingReturns);
                    if (forwarded.Length == 0) return [];
                    rows.AddRange(forwarded);
                }
                return rows.ToArray();
            }

            bool FindProducerFunction(int source, out Node function)
            {
                function = default;
                if (incoming[source] != 1 ||
                    N(source) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } invocation ||
                    incoming[invocation.left] != 1) return false;
                var witnesses = ClosedHelperSites()[source];
                // A linked receiver's class audits this call when it selects its layout.
                if (!witnesses.Any() && nominal && N(invocation.left) is { kind: NodeKind.Property } member &&
                    reads.TryGetValue(member.left, out var receiver) &&
                    linked.Reads.TryGetValue(member.left, out var link) && ReferenceEquals(receiver, link.Field))
                    witnesses = ClassMethodSites()[source];
                if (witnesses.Count() == 1)
                {
                    function = witnesses.Single().Sites.Function;
                    return true;
                }
                if (witnesses.Any() || !calls.TryGetValue(source, out int method) ||
                    !methodReceivers.ContainsKey(method) && !classFieldCalls.Contains(source)) return false;
                function = N(get_symbol(method, c).function);
                return function is { kind: NodeKind.Function, right: 0, internal_continuation: false };
            }

            bool CapturesInSkippedOptions(int declaration, int symbol)
            {
                // The provisional layout lets the class publish its omission proof.
                // Capture planning and the final record audit run again with that proof.
                int owner = UniqueEnclosingFunction(declaration);
                if (owner == 0 || nullishGuards.Count == 0) return false;
                bool found = false;
                foreach (int reference in names[symbol])
                {
                    int reader = UniqueEnclosingFunction(reference);
                    if (reader == 0) return false;
                    if (reader == owner) continue;
                    if (!SkipOptionUse(reference)) return false;
                    found = true;
                }
                return found;
            }

            (int Literal, Field[] Fields)[] DescribeMutableProducer(int declaration, Node local, Func<int, Field[]> describeLiteral,
                int budget, ref int remainingReturns)
            {
                if (budget == 0) return [];
                var inputs = new List<int> { local.left };
                foreach (int reference in names[local.symbol])
                {
                    if (SkipOptionUse(reference) || captures.InDeadBranch(reference, c, incoming)) continue;
                    int store = Parent(reference);
                    var assignment = N(store);
                    if (assignment.left != reference || assignment.kind is not (NodeKind.Assign or NodeKind.Update)) continue;
                    if (incoming[reference] != 1 || incoming[store] != 1 ||
                        !MlirCapturePlan.PlainAssignment(assignment, c) ||
                        !captures.BindingPrecedes(declaration, reference, incoming, c) ||
                        !(captures.DiscardedAssignment(store, c, incoming) ||
                            IsIfAssignment(store, c, captures.Parents, incoming))) return [];
                    inputs.Add(assignment.right);
                }
                var rows = new List<(int Literal, Field[] Fields)>();
                foreach (int input in inputs)
                {
                    if (MlirCapturePlan.IsExplicitUndefined(input, c)) continue;
                    var described = DescribeProducer(input, describeLiteral, budget, ref remainingReturns);
                    if (described.Length == 0) return [];
                    rows.AddRange(described);
                }
                return rows.ToArray();
            }
            foreach (var (name, write) in recordListInitializers)
            {
                var field = fields[name];
                int[] fieldReads = reads.Where(read => ReferenceEquals(read.Value, field)).Select(read => read.Key).ToArray();
                var beforeInitialization = fieldReads.Concat(memberInvocations).Where(InConstructor).ToHashSet();
                if (write != 0 && (!writes.ContainsKey(write) ||
                    !captures.ReadsHaveValue(0, false, beforeInitialization, [write], c, incoming,
                        parameterBody: N(constructorId).left, requiredOnExit: true))) return;
                var attachment = constructorListAttachments.GetValueOrDefault(name);
                var attachmentReceivers = new HashSet<int>();
                if (attachment != null)
                {
                    int initialReceiver = N(attachment.Member).left;
                    if (!fieldReads.Contains(initialReceiver)) return;
                    attachmentReceivers.Add(initialReceiver);
                    var attachmentReads = new List<int>();
                    int key = N(attachment.Member).name;
                    foreach (int read in fieldReads)
                    {
                        if (read == initialReceiver) continue;
                        int member = Parent(read);
                        var access = N(member);
                        if (access.left != read || RecordReadName(access, c) != key) continue;
                        var method = N(CallbackOwner(read, c, captures));
                        if (incoming[member] != 1 || !methodReceivers.TryGetValue(method.symbol, out int receiver) ||
                            N(N(read).left) is not { kind: NodeKind.ResolveThis, constant: false } target ||
                            !IsName(target.left, receiver)) return;
                        attachmentReceivers.Add(read);
                        attachmentReads.Add(member);
                    }
                    var beforeAttachment = attachmentReads.Concat(memberInvocations).Where(InConstructor).ToHashSet();
                    if (attachmentReads.Count == 0 ||
                        !captures.ReadsHaveValue(0, false, beforeAttachment, [attachment.Assignment], c, incoming,
                            parameterBody: N(constructorId).left, requiredOnExit: true)) return;
                    attachment = attachment with { Reads = attachmentReads.ToArray() };
                    classAttachmentPlans.Add((-N(write).right, attachment, fieldReads));
                }
                var returned = fieldReads.Where(IsReturnedClassList).ToHashSet();
                var forwarded = fieldReads.Where(IsForwardedClassList).ToHashSet();
                var returningMethods = new List<int>();
                foreach (var group in returned.GroupBy(read => CallbackOwner(read, c, captures)))
                {
                    var method = N(group.Key);
                    if (method.symbol == 0 || !methodReceivers.ContainsKey(method.symbol) ||
                        group.Key == constructorId || method.right != 0 || method.internal_continuation ||
                        ListResults.ContainsKey(method.symbol)) return;
                    var exits = RecordReturnExpressions(method, c, captures, ListReturnStatements(), incoming);
                    if (exits.Length == 0 || !exits.ToHashSet().SetEquals(group)) return;
                    returningMethods.Add(method.symbol);
                }
                var plan = PlanClassList(name, attachment?.Literal ?? ClassListLiteral(field, write),
                    fieldReads.Except(returned).Except(forwarded).Except(attachmentReceivers));
                if (plan == null) return;
                int[] resets = writes.Where(entry => entry.Key != write && ReferenceEquals(entry.Value, field))
                    .Select(entry => entry.Key).ToArray();
                var elementLayout = ClassListElementLayout(plan);
                if (elementLayout == null) return;
                if (attachment == null) fields[name] = field = field with { RowLayout = elementLayout };
                if (write != 0) writes[write] = field;
                foreach (int reset in resets) writes[reset] = field;
                foreach (int read in fieldReads) reads[read] = field;
                classListPlans.Add((name, plan, new(elementLayout, resets.Select(reset => N(reset).right).ToArray(),
                    returningMethods.ToArray()), forwarded.ToArray()));
            }
            foreach (var witness in listRowStores.Values)
                if (!classListPlans.Any(list => list.Plan.Literal == witness.List &&
                    CompatiblePayloadCopy(list.Layout.Fields, witness.Layout))) return;

            bool IsReturnedClassList(int read) => N(Parent(read)) is { kind: NodeKind.Return } exit && exit.left == read;
            bool IsForwardedClassList(int read) => N(Parent(read)) is { kind: NodeKind.Call } call && call.left != read &&
                calls.TryGetValue(Parent(read), out int method) && methodReceivers.ContainsKey(method);
            bool IsClassListAttachmentRead(int read, ListAttachment attachment) => attachment != null &&
                N(Parent(read)).left == read && RecordReadName(N(Parent(read)), c) == N(attachment.Member).name;

            RecordList PlanClassList(int name, int literal, IEnumerable<int> receivers)
            {
                return PlanClosedRecordList(0, 0, literal, nested: false, receivers, c, captures, names, declarations, incoming,
                    density: null, allowDifferentRows: true, describeProducer: item => DescribeListProducer(item, DescribeRow),
                    forwardedPushes: () => (forwardedPushes ??= FindForwardedPushes()
                        .ToLookup(push => push.Field, push => push.Call))[name]);

                Field[] DescribeRow(int syntax) => DescribeProducerLiteral(syntax, name);
            }

            Field[] ClassListElementLayout(RecordList plan)
            {
                var rows = plan.Records.Values.Concat(plan.ProducerRows).ToArray();
                var layout = rows[0];
                if (!plan.DifferentLiteralRows) return layout;
                var optional = OptionalLiteralListFields(rows, c, allowProvedClassFields: true);
                return optional == null ? null : layout.Where(member => !optional.ContainsKey(member.Name))
                    .Concat(optional.Values).ToArray();
            }
            foreach (var option in classOptions)
            {
                // The short-circuit allocation may call other methods. The
                // copy must still read from the record that received the store.
                if (!constructorRecordFields.TryGetValue(option.Record, out int initialize) ||
                    writes.Any(write => write.Key != initialize && ReferenceEquals(write.Value, fields[option.Record])) ||
                    !writes.ContainsKey(option.Store) || !reads.ContainsKey(option.Test) ||
                    !reads.ContainsKey(option.CopyRead) || !writes.ContainsKey(option.Copy)) return;
                var field = fields[option.Field];
                var priorReads = reads.Where(read => ReferenceEquals(read.Value, field)).Select(read => read.Key)
                    .Concat(memberInvocations).Where(InConstructor).ToHashSet();
                if (!captures.ReadsHaveValue(0, false, priorReads, [option.Copy], c, incoming,
                        parameterBody: N(constructorId).left, requiredOnExit: true)) return;
            }

            var writtenFields = assignments.Select(assignment => assignment.Field)
                .Concat(writes.Values.Select(field => field.Name)).ToHashSet();
            var constantFields = fields.Values.Where(field => field.Nested == null && field.RowLayout == null && field.FactoryParameter == 0 &&
                (!nominal || !linked.Fields.ContainsKey((nominalSymbol, field.Name))) &&
                field.ArraySlot == 0 && field.Storage is "f64" or "i1" or "!tsnet.string" &&
                N(field.Initializer).kind != NodeKind.Undefined && !writtenFields.Contains(field.Name))
                .ToHashSet();
            Field[] layout = fields.Values.Where(field => !constantFields.Contains(field)).ToArray();
            if (arrayCallbackFields.Values.Any(targets => !arrayCallbackCalls.ContainsValue(targets))) return;
            foreach (var (field, plan, listLayout, forwarded) in classListPlans)
            {
                classRecordListLayouts.Add(plan.Literal, listLayout);
                if (plan.ForwardedPushes == null && listLayout.Methods.Length == 0 && forwarded.Length == 0) literalLists.Add(plan);
                else classRecordListFlows.Add((plan, listLayout.Methods, forwarded));
                foreach (var child in listLayout.Fields.Where(child => child is
                    { RowLayout: not null, Optional: false, OwnKeyFlag: 0 }))
                {
                    int[] arguments = ChildListReferences(field, child.Name)
                        .Where(reference => N(reference).kind == NodeKind.Property &&
                            ChildListFormals().Contains(reference)).ToArray();
                    if (arguments.Length != 0) classChildListArguments.Add(arguments);
                }
            }
            foreach (var (row, witness) in listRowStores) ClassListRowStores.Add(row, witness.List);
            foreach (var (attachmentId, attachment, fieldReads) in classAttachmentPlans)
            {
                ClassListAttachments.Add(attachmentId, attachment);
                foreach (int read in fieldReads) ClassAttachedListReads.Add(read, attachmentId);
            }
            foreach (var (method, sites) in methodArgumentSites)
                requiredMethodArgumentSites.TryAdd(method, sites);
            foreach (var (parameter, fallback) in classDefaults)
            {
                DefaultRecordParameters.Add(parameter);
                requiredClassDefaultReads.Add(fallback.Source);
                if (fallback.MayBeMissing) NullableRecordBindings.Add(parameter);
            }
            if (nominal)
            {
                LinkedClassLayouts.Add(layout, nominalSymbol);
                provedLinkedWriteValues.UnionWith(linkedWriteValues);
                provedLinkedWriteValues.UnionWith(linkedConstructorWriteProofs);
                foreach (var field in layout)
                    if (linked.Fields.ContainsKey((nominalSymbol, field.Name)) && N(field.Initializer).kind == NodeKind.Construct)
                        requiredLinkedConstructions.Add(field.Initializer);
                foreach (var (reference, target) in linked.Reads)
                {
                    if (target.Target != nominalSymbol) continue;
                    var use = N(Parent(reference));
                    if (use.kind != NodeKind.Assign || use.left != reference) requiredLinkedReads.Add(reference);
                }
                // Check missing linked values where the helper dereferences
                // them, after all arguments have been evaluated.
                bool changed;
                do
                {
                    changed = false;
                    foreach (var (parameter, actuals) in helperParameters)
                        if (!NullableRecordBindings.Contains(parameter) && actuals.Any(actual =>
                            linked.Reads.TryGetValue(actual, out var field) &&
                            MlirCapturePlan.IsExplicitUndefined(field.Field.Initializer, c) ||
                            N(actual) is { kind: NodeKind.Name } name && NullableRecordBindings.Contains(name.symbol)))
                            changed |= NullableRecordBindings.Add(parameter);
                } while (changed);
            }
            foreach (var (classSite, arguments) in classSites)
            {
                int symbol = N(classSite).symbol;
                ClassDeclarations.Add(classSite, symbol);
                if (fieldConstructions.Count != 0)
                {
                    publicInstanceMethods.Add(symbol, publicMethods
                        .Where(member => !instanceGetters.Contains(member.Value) && methodReceivers.ContainsKey(N(member.Value).symbol))
                        .ToDictionary(member => member.Key, member => member.Value));
                    foreach (var test in prototypeMethodCandidates.Values.Where(test => test.Class == symbol))
                        if (!fields.ContainsKey(test.Name) && publicMethods.TryGetValue(test.Name, out int function) &&
                            !instanceGetters.Contains(function))
                            classFieldPrototypeMethods.Add((symbol, test.Name));
                }
                if (arguments.Length != 0) ClassFactoryArguments.Add(classSite, arguments);
                captures.Captured.Remove(symbol);
            }
            if (innerConstructorReferences.Length != 0 || names[inner.symbol].Any(captures.ConstructorGuardReads.Contains))
                captures.Captured.Remove(inner.symbol);
            ConstructorCallbackFallbacks.UnionWith(provedCallbackFallbacks);
            if (baseDefinition != null)
            {
                int baseSymbol = N(baseDeclaration).symbol;
                ClassDeclarations.Add(baseDeclaration, baseSymbol);
                captures.Captured.Remove(baseSymbol);
                captures.Captured.Remove(inner.symbol);
                foreach (int fn in new[] { baseDefinition.Factory, baseDefinition.Fields, baseDefinition.Statics })
                    ErasedFunctions.Add(N(fn).symbol);
                foreach (var (super, receiver) in superReceivers) SuperReceivers.Add(super, receiver);
            }
            captures.Captured.ExceptWith(factoryParameters.Keys);
            if (returningFactory != 0) ErasedFunctions.Add(N(returningFactory).symbol);
            foreach (int fn in new[] { factoryId, fieldsId, staticsId })
                ErasedFunctions.Add(N(fn).symbol);
            foreach (int method in unusedStatics)
            {
                ErasedFunctions.Add(N(method).symbol);
                UnusedStaticMembers.Add(N(method).symbol);
            }
            foreach (int method in unusedMethods) ErasedFunctions.Add(N(method).symbol);
            foreach (int body in unusedMethodBodies) ErasedFunctions.Add(N(body).symbol);
            UnusedInstanceBodies.UnionWith(unusedMethodBodies);
            if (constructorBody != 0) Constructors.Add(constructorBody);
            else if (constructorId != 0) ErasedFunctions.Add(N(constructorId).symbol);
            VoidFunctions.UnionWith(voidFunctions);
            ConstructorRecordParameters.UnionWith(recordParameters);
            OptionalRecordParameters.UnionWith(optionalPayloadParameters);
            requiredSharedFallbackReads.UnionWith(sharedFallbackReads);
            provedPayloadFactoryCalls.UnionWith(payloadFactoryCalls);
            foreach (var (symbol, factory) in payloadFactories)
            {
                RecordResults.Add(symbol, factory.Layout);
                sharedPayloadFactories.Add(symbol);
                requiredPayloadFactoryCalls.UnionWith(factory.Sites.Calls);
            }
            foreach (var option in retainedOptions.Values)
            {
                OptionalRecordParameters.Add(N(option.Reference).symbol);
                provedSharedFallbackReads.Add(option.Fallback);
                if (option.Source != option.Reference) RecordAssertions.Add(option.Source);
            }
            if (routing is {} normalized)
            {
                ConstructorRoutingStatements.Add(normalized.Statement);
                ConstructorRoutingNames.UnionWith(normalized.Names);
                if (callbackFirstConstructions.Count != 0) ConstructorEmptyOptions.Add(normalized.EmptyOptions);
            }
            var initialAssignments = assignments.ToArray();
            foreach (var (construction, classSymbol) in constructionClasses)
                Constructions.Add(construction, new(classSymbol, layout, initialAssignments, constructorBody,
                    callbackFirstConstructions.Contains(construction) ? routing.Value.EmptyOptions : 0));
            unclaimedClassFieldConstructions.UnionWith(fieldConstructions.Where(site => !nominal ||
                !linked.Fields.Values.Any(link => link.Target == nominalSymbol && link.Field.Initializer == site)));
            foreach (var field in layout)
                if (classFields.ContainsKey(field.Name)) unclaimedClassFieldConstructions.Remove(field.Initializer);
            foreach (var (read, target) in staticReads) StaticGetterReads.Add(read, target);
            foreach (var guard in nullishGuards)
            {
                if (guard.Coalesce != 0)
                {
                    NullishOptionCoalesces.Add(guard.Coalesce, guard.Base);
                    continue;
                }
                if (!captures.KnownBranches.TryAdd(guard.Statement, false) && captures.KnownBranches[guard.Statement])
                    throw new MlirTypedRejectionException("Dynamic code is disabled. Branch proofs disagree.");
                if (guard.Declaration == 0) NullishOptionConditions.Add(guard.Statement, guard.Base);
                else NullishOptionInitializers.Add(guard.Declaration, guard.Base);
                NullishOptionBranches.Add(guard.Statement);
            }
            foreach (var (callId, target) in staticCalls) StaticMethodCalls.Add(callId, target);
            foreach (var (read, value) in staticMethodValues)
            {
                StaticMethodValueReads.Add(read, (value.ClassSymbol, value.Method.symbol));
                if (!StaticMethodValueMethods.TryAdd(value.Method.symbol, value) &&
                    StaticMethodValueMethods[value.Method.symbol].ClassSymbol != value.ClassSymbol)
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A static method value has multiple class owners.");
                captures.TypedCallbackBindings.TryAdd(value.Method.symbol, value.Method);
                captures.StaticCallbacks.Add(value.Method.symbol);
                if (get_type(value.Method.type, c).kind == TypeKind.Void)
                    captures.VoidCallbackTargets.Add(value.Method.symbol);
            }
            foreach (var (alias, value) in staticMethodValueAliases)
            {
                StaticMethodValueAliases.Add(alias, (value.ClassSymbol, value.Method.symbol));
                StaticMethodAliasClasses.Add(alias, value.ClassSymbol);
                captures.TypedCallbackBindings.Add(alias, value.Method);
                captures.StaticCallbacks.Add(alias);
                captures.ModuleFunctionAliases.Add(alias, value.Method);
                captures.Captured.Remove(alias);
                if (get_type(value.Method.type, c).kind == TypeKind.Void)
                    captures.VoidCallbackTargets.Add(alias);
            }
            foreach (var (symbol, alias) in staticAliases)
            {
                StaticMethodAliasClasses.Add(symbol, alias.ClassSymbol);
                foreach (int read in names[symbol])
                    staticMethodAliasCalls.Add(Parent(read), alias.Method.symbol);
                captures.ModuleFunctionAliases.Add(symbol, alias.Method);
                captures.Captured.Remove(symbol);
            }
            StaticGettersNeedingReturnTypes.UnionWith(gettersNeedingTypes.Where(getter =>
                !unusedStatics.Contains(get_symbol(getter, c).function)));
            StaticMethodsNeedingReturnTypes.UnionWith(staticMethodsNeedingTypes.Where(method =>
                !unusedStatics.Contains(get_symbol(method, c).function)));
            foreach (int symbol in instanceSymbols) Instances.Add(symbol, layout);
            foreach (int symbol in localInstances) LocalInstances.Add(symbol, layout);
            foreach (int symbol in helperParameters.Keys) LocalInstances.Add(symbol, layout);
            foreach (var (symbol, literal) in lists)
            {
                Lists.Add(symbol, layout);
                ListLiterals.Add(literal, layout);
            }
            foreach (int literal in assignedListLiterals) ListLiterals.Add(literal, layout);
            foreach (int alias in aliases) Lists.Add(alias, layout);
            foreach (int function in listResults) ListResults.Add(function, layout);
            ModuleLists.UnionWith(moduleLists);
            captures.Captured.ExceptWith(moduleLists);
            ListLengths.UnionWith(lengths);
            ListPushes.UnionWith(pushes);
            foreach (int index in indices) ListReads.Add(index, layout);
            foreach (var (comparison, test) in methodComparisons)
            {
                PrototypeMethodComparisons.Add(comparison, test);
                ProvedPrototypeMethodReads.Add(test.Prototype);
            }
            foreach (var (method, receiver) in methodReceivers)
            {
                int functionId = get_symbol(method, c).function;
                if (unusedStatics.Contains(functionId)) continue;
                Methods.Add(method);
                if (receiver != 0) Receivers.Add(receiver, layout);
                if (instanceGetters.Contains(functionId)) continue;
                var function = N(functionId);
                HasClassArrayMethods |= get_type(function.type, c).kind == TypeKind.Array ||
                    List(function.children).Any(id => get_type(N(id).type, c).kind == TypeKind.Array);
                if (function.fourth == 0 || N(function.fourth).next != 0) continue;
                var body = N(function.left);
                var statement = body.kind == NodeKind.Block && body.children != 0 ? N(body.children) : body;
                if (statement is { kind: NodeKind.Return, next: 0 } && reads.ContainsKey(statement.left))
                {
                    int target = N(statement.left).left;
                    if (IsName(target, receiver) || N(target).kind == NodeKind.ResolveThis && IsName(N(target).left, receiver))
                        FieldGetters.Add(method);
                }
            }
            foreach (var (read, field) in reads)
            {
                Reads.Add(read, field);
                if (ExternalRecord(field) ||
                    nominal && linked.Reads.ContainsKey(read) && !ConstructorInitializedLinkedReads.Contains(read) &&
                        field.Initializer != 0 &&
                        MlirCapturePlan.IsExplicitUndefined(field.Initializer, c))
                    RecursiveRecordReads.Add(read);
                if (PayloadArray(field))
                {
                    PayloadArrayAccesses.Add(read, field);
                    if (IsTruthRead(read, c, captures.Parents, incoming)) RecordArrayTruthReads.Add(read);
                }
                if (!constantFields.Contains(field)) continue;
                ConstantFieldReads.Add(read, field.Initializer);
                int receiver = N(read).left;
                if (N(receiver).kind == NodeKind.Index) nullableIndices.Add(receiver);
            }
            NullableListReads.UnionWith(nullableIndices);
            RecursiveRecordReads.UnionWith(nullablePayloadReads);
            NullableRecordBindings.UnionWith(nullablePayloadBindings);
            foreach (var (access, scalar) in optionalPayloadScalarReads) OptionalRecordScalarReads.Add(access, scalar);
            RecordAssertions.UnionWith(assertions);
            RecordAssertions.UnionWith(emptyRecordAssertions);
            foreach (var (write, field) in writes)
            {
                Writes.Add(write, field);
                if (PayloadArray(field)) PayloadArrayAccesses.Add(write, field);
            }
            foreach (var (syntax, payload) in payloadLiterals) RecordLiterals.Add(syntax, payload);
            PayloadRegExpInputs.UnionWith(payloadRegExpInputs);
            foreach (var (initializer, field) in payloadArrayInitializers) PayloadArrayInitializers.Add(initializer, field);
            foreach (var (slot, storage) in payloadSlots) PayloadArraySlots.Add(slot, storage);
            EquivalentPayloadArraySlots.UnionWith(equivalentPayloadSlots);
            RawPayloadArraySlots.UnionWith(rawPayloadSlots);
            foreach (var (argument, argumentLayout) in payloadConstructorArguments)
                PayloadConstructorArguments.Add(argument, argumentLayout);
            foreach (var (symbol, entry) in payloadBindings)
            {
                if (entry.Binding.Scope == 0)
                {
                    Instances.Add(symbol, entry.Layout);
                    sharedPayloadBindings.Add(symbol);
                    captures.Captured.Remove(symbol);
                }
                else LocalInstances.Add(symbol, entry.Layout);
            }
            foreach (var (symbol, parameterLayout) in constructorRecordParameterLayouts)
            {
                if (LocalInstances.TryGetValue(symbol, out var existing))
                {
                    if (!SameClosedRecordLayout(existing, parameterLayout)) return;
                }
                else LocalInstances.Add(symbol, parameterLayout);
            }
            foreach (var (methodCall, method) in calls)
            {
                Calls.Add(methodCall, method);
                if (methodReceivers.ContainsKey(method) || classFieldCalls.Contains(methodCall)) ClassMethodCalls.Add(methodCall);
            }
            foreach (var (read, getter) in getterReads) InstanceGetterReads.Add(read, getter);
            foreach (var (callbackCall, targets) in arrayCallbackCalls) ArrayCallbackCalls.Add(callbackCall, targets);
            foreach (var (slot, field) in checkedArrays) ArrayFields.Add(slot, field);
            foreach (var (literal, storage) in ordinaryArrayLiterals)
                if (storage == MlirCapturePlan.NumericArrayStorage) captures.NumericArrayLiterals.Add(literal);
                else captures.StringArrayLiterals.Add(literal);
            foreach (int target in callbackTargets)
            {
                captures.TypedCallbackTargets.Add(target);
                if (captures.RootFunctions.ContainsKey(target)) captures.Captured.Remove(target);
            }
            captures.Uint8ArrayParameters.UnionWith(typedCallbackArrayParameters);
            foreach (var (target, types) in ignoredCallbackParameterTypes)
                captures.IgnoredCallbackParameterTypes.Add(target, types);
            foreach (var (syntax, target) in callbackNameValues)
                if (!captures.NamedRecordCallbacks.TryAdd(syntax, target) &&
                    captures.NamedRecordCallbacks[syntax].symbol != target.symbol)
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A class callback value has conflicting targets.");
            captures.VoidCallbackTargets.UnionWith(voidCallbackTargets);
            foreach (var (callbackCall, signature) in callbackCalls) captures.TypedCallbackCalls.Add(callbackCall, signature);
            foreach (var (callbackCall, signature) in callbackSignatureCalls)
                captures.TypedCallbackSignatureCalls.Add(callbackCall, signature);
            foreach (var (callbackCall, target) in fixedCallbackCalls) FixedCallbackCalls.Add(callbackCall, target);
            foreach (var (symbol, storage) in arrayReplacementParameters)
                if (!ArrayReplacementParameters.TryAdd(symbol, storage) && ArrayReplacementParameters[symbol] != storage)
                    throw new MlirTypedRejectionException("Dynamic code is disabled. An array parameter needs one class field storage.");
            ArrayReplacementReads.UnionWith(arrayReplacementReads);
            ArrayLengthParameters.UnionWith(arrayLengthParameters);
            foreach (var (parameter, signature) in callbackParameters) captures.TypedCallbackBindings.Add(parameter, signature);
            foreach ((int fieldName, (int Argument, int Store, int Parameter, bool Optional) callback) in callbackFields)
                if (callback.Parameter != 0 && fields[fieldName].CallbackSignatureType != 0)
                    CallbackParameterSignatures.TryAdd(callback.Parameter, fields[fieldName].CallbackSignatureType);
            foreach (var (value, signature) in missingCallbackValues)
                captures.ProjectedCallbackOptionValues.Add(value, (signature, default));
            captures.Captured.ExceptWith(instanceSymbols);
            captures.Captured.ExceptWith(brands);
            foreach (int initializer in functionInitializers)
            {
                int symbol = N(initializer).symbol;
                if (!erasedFunctionInitializers.TryGetValue(symbol, out var erased))
                    erasedFunctionInitializers.Add(symbol, erased = []);
                erased.Add(initializer);
            }

            bool InConstructor(int syntax)
            {
                for (int parent = Parent(syntax); parent != 0; parent = Parent(parent))
                {
                    if (parent < 0 || parent > c.node_store.count()) return false;
                    if (N(parent).kind == NodeKind.Function) return parent == constructorId;
                }
                return false;
            }

            bool UsesFieldReceiver(int initializer)
            {
                var pending = new Stack<int>();
                var visited = new HashSet<int>();
                pending.Push(initializer);
                while (pending.TryPop(out int id))
                {
                    if (id == 0 || !visited.Add(id)) continue;
                    var node = N(id);
                    if (IsName(id, receiverSymbol)) return true;
                    pending.Push(node.left);
                    pending.Push(node.right);
                    pending.Push(node.third);
                    pending.Push(node.fourth);
                    foreach (int child in List(node.children)) pending.Push(child);
                }
                return false;
            }
        }
        foreach (int candidate in candidates) SelectCandidate(candidate);
        if (erasedFunctionInitializers.Count == 0) return;
        var fieldReferences = Calls.Where(call => erasedFunctionInitializers.ContainsKey(call.Value))
            .ToLookup(call => call.Value, call => N(call.Key).left);
        foreach (var (symbol, erased) in erasedFunctionInitializers)
        {
            var reads = names[symbol].Where(read => !erased.Contains(read)).ToArray();
            if (!reads.All(read => Parent(read) != 0 && N(Parent(read)) is { kind: NodeKind.Call } call && call.left == read))
                continue;
            captures.Captured.Remove(symbol);
            FixedFunctionFieldReferences.Add(symbol, reads.Concat(fieldReferences[symbol]).ToArray());
        }

        bool ScalarCallbackKind(Node node) => node.type != 0 &&
            get_type(node.type, c).kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String;

        bool TypedErrorCallbackKind(Node node) => node.type != 0 &&
            get_type(node.type, c) is { kind: TypeKind.Any, flags: var flags } &&
            (flags & TypeFlags.TypedError) != 0;

        bool SupportedCallbackParameter(int id) => ScalarCallbackKind(N(id)) || TypedErrorCallbackKind(N(id)) ||
            c.ArrayParameterHints.ContainsKey(id);

        bool RecordParameter(int symbol) => names[symbol].Any(read =>
        {
            int parent = Parent(read);
            if (parent == 0) return false;
            int receiver = read;
            if (N(parent).kind == NodeKind.Assert && RecordReceiverNameNode(parent, incoming, c) == read)
            {
                receiver = parent;
                parent = Parent(parent);
            }
            return parent != 0 && N(parent).left == receiver && RecordReadName(N(parent), c) != 0;
        });

        IEnumerable<int> CallbackAlternatives(int expression)
        {
            var pending = new Stack<int>();
            pending.Push(expression);
            while (pending.TryPop(out int id))
            {
                if (id != 0 && incoming[id] == 1 && N(id) is { kind: NodeKind.Conditional, left: not 0,
                    right: not 0, third: not 0, fourth: 0, children: 0 } condition && incoming[condition.left] == 1)
                {
                    pending.Push(condition.third);
                    pending.Push(condition.right);
                }
                else yield return id;
            }
        }

        bool PureArrayInitializer(Node initializer)
        {
            if (initializer is not { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0 } ||
                N(initializer.left).kind != NodeKind.BuiltinNamespace) return false;
            int argument = initializer.children;
            if (argument == 0) return true;
            var value = N(argument);
            return value.next == 0 && (scalar_class_literal(argument, TypeKind.Number, c) ||
                value.kind == NodeKind.Array && List(value.children).All(item => scalar_class_literal(item, TypeKind.Number, c)));
        }

        static string OptionalClassScalar(string storage) => storage switch
        {
            "f64" => "!tsnet.number", "i1" => "!tsnet.optional_boolean",
            "!tsnet.string" => "!tsnet.optional_string", _ => storage
        };

        int CallbackReceiver(int id)
        {
            var receiver = N(id);
            if (receiver.kind == NodeKind.ResolveThis && !receiver.constant) receiver = N(receiver.left);
            return receiver.kind == NodeKind.Name ? receiver.symbol : 0;
        }

        bool CallbackSignatureMatchesCall(int callId, int signatureType, HashSet<int> typedCallbackArrayParameters)
        {
            if (N(callId) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call ||
                get_type(signatureType, c) is not { kind: TypeKind.CallbackSignature } signature) return false;
            int parameter = signature.fields;
            for (int argument = call.children; argument != 0; argument = N(argument).next)
            {
                if (parameter == 0 || N(argument).kind == NodeKind.Spread || N(argument).type == 0) return false;
                var expected = get_field(parameter, c);
                if (!CallbackArgumentMatches(N(argument), expected.type, c)) return false;
                if (expected.arrayFamily != OwnedArrayFamily.None &&
                    N(argument) is { kind: NodeKind.Name, symbol: not 0 } value &&
                    declarations[value.symbol].Count() == 1 &&
                    declarations[value.symbol].Single() is { Value.IsParameter: true } declaration &&
                    c.ArrayParameterHints.GetValueOrDefault(declaration.Key) == expected.arrayFamily &&
                    expected.arrayFamily == OwnedArrayFamily.Uint8)
                    typedCallbackArrayParameters.Add(value.symbol);
                parameter = get_field(parameter, c).next;
            }
            return parameter == 0;
        }

        bool ClassCallbackTarget(int syntax, int signatureType, out Node target, out int[] ignoredParameterTypes,
            out int[] arrayParameterSymbols)
        {
            target = default;
            ignoredParameterTypes = [];
            arrayParameterSymbols = [];
            bool named = N(syntax) is { kind: NodeKind.Name, symbol: not 0 } reference &&
                captures.RootFunctions.TryGetValue(reference.symbol, out _);
            if (named) target = captures.RootFunctions[N(syntax).symbol];
            else target = InlineCallback(syntax, c, names, functionValues, incoming);
            if (target.symbol == 0 ||
                target is not { left: not 0, right: 0, fourth: 0, internal_continuation: false } ||
                target.third != 0 && !Marker(target.third, "function prototype") ||
                captures.WrittenFunctions.Contains(target.symbol) || named && functionValues.Contains(target.symbol) ||
                captures.TypedClosures.ContainsKey(target.symbol) || captures.LoopClosureSnapshots.ContainsKey(target.symbol) ||
                captures.VisitorStateCallbacks.Contains(target.symbol) ||
                captures.IgnoredCallbackParameters.ContainsKey(target.symbol) ||
                captures.IgnoredCallbackParameterTypes.ContainsKey(target.symbol) ||
                get_type(signatureType, c) is not { kind: TypeKind.CallbackSignature } signature) return false;
            var parameters = List(target.children).ToArray();
            var typedArrayParameters = new List<int>();
            int expected = signature.fields;
            if (parameters.Length > 16) return false;
            foreach (int parameter in parameters)
            {
                var formal = N(parameter);
                if (expected == 0 || formal.type == 0 || formal.constant)
                    return false;
                var signatureParameter = get_field(expected, c);
                if (get_type(formal.type, c).kind != get_type(signatureParameter.type, c).kind ||
                    c.ArrayParameterHints.GetValueOrDefault(parameter) != signatureParameter.arrayFamily ||
                    get_type(signatureParameter.type, c) is { kind: TypeKind.Any, flags: var expectedFlags } &&
                        (expectedFlags & TypeFlags.TypedError) != 0 && formal.type != signatureParameter.type)
                    return false;
                if (signatureParameter.arrayFamily == OwnedArrayFamily.Uint8)
                    typedArrayParameters.Add(formal.symbol);
                expected = get_field(expected, c).next;
            }
            if (expected != 0)
            {
                if (parameters.Any(parameter => !OrdinaryForwardingParameter(N(parameter))) || named ||
                    N(syntax) is not { kind: NodeKind.FunctionValue, symbol: var valueSymbol } ||
                    valueSymbol != target.symbol || functionValues[target.symbol].Count() != 1 ||
                    functionValues[target.symbol].Single() != syntax || names[target.symbol].Any() || incoming[syntax] != 1)
                    return false;
                var ignoredTypes = new List<int>();
                for (; expected != 0; expected = get_field(expected, c).next)
                {
                    int type = get_field(expected, c).type;
                    if (get_type(type, c).kind is not (TypeKind.Number or TypeKind.Boolean or TypeKind.String)) return false;
                    ignoredTypes.Add(type);
                }
                ignoredParameterTypes = ignoredTypes.ToArray();
            }
            if (target.type == 0) return false;
            TypeKind declaredResult = (signature.flags & 1) != 0 ? TypeKind.Void : get_type(signature.element, c).kind;
            if ((signature.flags & 1) == 0 && get_type(target.type, c).kind != declaredResult) return false;
            if ((signature.flags & 1) != 0 && get_type(target.type, c).kind != TypeKind.Void && named &&
                names[target.symbol].Any(reference => reference != syntax)) return false;
            arrayParameterSymbols = typedArrayParameters.ToArray();
            var pending = new Stack<int>();
            var seen = new HashSet<int>();
            pending.Push(target.left);
            while (pending.TryPop(out int id))
            {
                if (id == 0 || !seen.Add(id)) continue;
                var node = N(id);
                if (node.kind is NodeKind.ResolveThis or NodeKind.SuperBase or NodeKind.SuperCall or
                    NodeKind.Arguments or NodeKind.FunctionValue or NodeKind.Function or NodeKind.ClassValue) return false;
                pending.Push(node.left);
                pending.Push(node.right);
                pending.Push(node.third);
                pending.Push(node.fourth);
                for (int child = node.children; child != 0 && child != node.fourth; child = N(child).next)
                    pending.Push(child);
            }
            return true;
        }

        bool IsCallbackPresenceUse(int id, Node parent) => parent.left == id &&
            (parent.kind is NodeKind.If or NodeKind.Conditional ||
                parent.kind == NodeKind.Unary && HasOp(parent, "!") ||
                parent.kind == NodeKind.Binary && (HasOp(parent, "&&") || HasOp(parent, "||")) &&
                    IsDiscardedExpression(Parent(id), c, captures, incoming));
    }

    static bool PayloadArray(Field field) => field.Optional && MlirCapturePlan.OwnedIntegerStorage(field.Storage);
}
