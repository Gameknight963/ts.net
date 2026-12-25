using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string Uint16ArrayStorage = "!tsnet.uint16_array";
    internal const string Int32ArrayStorage = "!tsnet.int32_array";
    internal const string ByteViewStorage = "!tsnet.byte_view";
    internal const string Uint16ViewStorage = "!tsnet.uint16_view";
    internal readonly Dictionary<int, string> OwnedIntegerConstructions = [];
    internal readonly HashSet<int> OwnedArrayConstructorAliases = [];
    internal readonly HashSet<int> UninitializedOwnedArrays = [];
    internal readonly Dictionary<int, string> OwnedArrayReturns = [];
    internal readonly HashSet<int> OptionalOwnedArrayParameters = [];
    internal readonly HashSet<int> NullableOwnedArrayLocals = [];
    internal readonly Dictionary<int, string> MissingOwnedArrayLiterals = [];
    internal readonly Dictionary<int, string> GuardedOwnedArrayReads = [];
    internal readonly Dictionary<int, string> OptionalOwnedArrayProjections = [];
    internal readonly Dictionary<int, string> GuardedOwnedArrayInitializers = [];
    internal readonly Dictionary<int, (int Pattern, string Storage)> RequiredRecordArrayBindings = [];
    internal readonly Dictionary<int, string> OwnedArrayTupleElements = [];
    internal readonly HashSet<int> GuardedRecordArrayTests = [];
    internal readonly HashSet<int> OwnedArrayFallbacks = [];
    internal readonly HashSet<int> OptionalOwnedArrayLengths = [];
    internal readonly HashSet<int> OptionalOwnedArrayLengthBindings = [];
    internal readonly Dictionary<int, string> OwnedArrayRecordFields = [];
    internal readonly Dictionary<int, int> RequiredByteListFields = [];
    internal readonly HashSet<int> PresentByteListInitializers = [];
    internal readonly HashSet<int> PresentTupleMapPayloads = [];
    internal readonly Dictionary<int, string> ClassArrayFieldStorage = [];
    internal readonly Dictionary<int, string> PayloadArrayViewStorage = [];
    internal readonly HashSet<int> OwnedArrayAssertions = [];
    internal readonly HashSet<int> ByteJoinReceivers = [];
    internal readonly Dictionary<int, (int Operand, bool PresentOnTrue)> OwnedArrayPresenceComparisons = [];
    readonly Dictionary<int, string> ownedArrayCalls = [];
    readonly Dictionary<int, string> viewValueStorage = [];
    internal bool HasOwnedByteArrays => Uint8ArrayLiterals.Count != 0 || OwnedByteConversions.Count != 0 ||
        OwnedIntegerConstructions.ContainsValue(Uint8ArrayStorage) || TypedArrayBindings.ContainsValue(Uint8ArrayStorage);

    readonly record struct ArrayAllocation(string Storage, string Bytes = null, ByteWindow? Window = null, int ArraySource = 0);

    // Callback invocations on structural records are analyzed outside the
    // class selector. Preserve their exact array-parameter use before array
    // provenance is closed; the worklist still validates every other use.
    void PlanTypedCallbackArrayParameters(Compiler c)
    {
        var hinted = c.ArrayParameterHints
            .Where(hint => hint.Value == OwnedArrayFamily.Uint8)
            .Select(hint => get_node(hint.Key, c).symbol)
            .Where(symbol => symbol != 0)
            .ToHashSet();
        if (hinted.Count == 0) return;
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var call = get_node(id, c);
            if (call is not { kind: NodeKind.Call, left: not 0 }) continue;
            var target = get_node(call.left, c);
            if (target is not { kind: NodeKind.Property, type: not 0 }) continue;
            var signature = get_type(target.type, c);
            if (signature.kind != TypeKind.CallbackSignature) continue;
            int parameter = signature.fields;
            for (int argument = call.children; argument != 0; argument = get_node(argument, c).next)
            {
                var actual = get_node(argument, c);
                if (parameter == 0) break;
                var expected = get_field(parameter, c);
                if (actual.kind == NodeKind.Name && actual.type == expected.type &&
                    expected.arrayFamily == OwnedArrayFamily.Uint8 && hinted.Contains(actual.symbol))
                    Uint8ArrayParameters.Add(actual.symbol);
                parameter = expected.next;
            }
        }
    }

    internal static bool OwnedIntegerStorage(string storage) =>
        storage is Uint8ArrayStorage or Uint16ArrayStorage or Int32ArrayStorage;

    internal static bool ArrayViewStorage(string storage) => storage is ByteViewStorage or Uint16ViewStorage;

    internal static bool IsArrayBufferViewTest(Node call, Compiler c)
    {
        if (call is not { kind: NodeKind.Call, left: not 0, children: not 0, right: 0, third: 0, fourth: 0 } ||
            get_node(call.children, c) is not { kind: not NodeKind.Spread, next: 0 }) return false;
        var member = get_node(call.left, c);
        if (member is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
            !is_text(member.name, "isView", c)) return false;
        var receiver = get_node(member.left, c);
        return receiver.kind == NodeKind.BuiltinNamespace && is_text(get_token(receiver.token, c).text, "ArrayBuffer", c);
    }

    internal static string ArrayStorageForView(string storage) => storage switch
    {
        ByteViewStorage => Uint8ArrayStorage,
        Uint16ViewStorage => Uint16ArrayStorage,
        _ => storage
    };

    internal static string OwnedArrayStorage(OwnedArrayFamily family) => family switch
    {
        OwnedArrayFamily.Uint8 => Uint8ArrayStorage,
        OwnedArrayFamily.Uint16 => Uint16ArrayStorage,
        OwnedArrayFamily.Int32 => Int32ArrayStorage,
        _ => null
    };

    internal static string ViewStorageForArray(string storage) => storage switch
    {
        Uint8ArrayStorage => ByteViewStorage,
        Uint16ArrayStorage => Uint16ViewStorage,
        _ => null
    };

    void ValidateOwnedArrayRecordFields(Compiler c)
    {
        foreach (var (site, storage) in OwnedArrayRecordFields)
        {
            if (AbsentOptionReads.Contains(site)) continue;
            var node = get_node(site, c);
            var fields = node.kind == NodeKind.Assign ? PlainClasses.Writes : PlainClasses.Reads;
            if (fields.TryGetValue(site, out var field) && PayloadFieldStorage(field) == storage) continue;
            var token = get_token(node.token, c);
            throw new MlirTypedRejectionException($"Dynamic code is disabled. The array property at {token.line}:{token.column} needs a proven record layout.");
        }
        var mutablePayloadArrays = PlainClasses.PayloadArrayAccesses.Where(access => PlainClasses.Writes.ContainsKey(access.Key))
            .Select(access => access.Value.Name).ToHashSet();
        foreach (var (site, field) in PlainClasses.PayloadArrayAccesses)
        {
            if (!(GuardedRecordArrayTests.Contains(site) && mutablePayloadArrays.Contains(field.Name)) &&
                (PlainClasses.RecordArrayTruthReads.Contains(site) ||
                    OwnedArrayRecordFields.GetValueOrDefault(site) == PayloadFieldStorage(field)))
                continue;
            var token = get_token(get_node(site, c).token, c);
            throw new MlirTypedRejectionException($"Dynamic code is disabled. The array field at {token.line}:{token.column} needs a proven access.");
        }
        foreach (var (symbol, (pattern, storage)) in RequiredRecordArrayBindings)
        {
            if (PlainClasses.RecordPatterns.TryGetValue(pattern, out var fields) &&
                fields.Any(field => field.Symbol == symbol && field.Field.Storage == storage)) continue;
            var token = get_token(get_node(pattern, c).token, c);
            throw new MlirTypedRejectionException($"Dynamic code is disabled. The array binding at {token.line}:{token.column} needs a proven record layout.");
        }
    }

    internal string PayloadFieldStorage(MlirPlainClasses.Field field) =>
        field.RawStringArraySlot?.Selected == true
            ? RawStringArrayStorage : PayloadArrayViewStorage.GetValueOrDefault(field.PayloadSlot, field.Storage);

    internal string OwnedArrayValueStorage(int id, Compiler c)
    {
        if (viewValueStorage.TryGetValue(id, out string view)) return view;
        if (PlainClasses.TupleMapPayloadReads.TryGetValue(id, out var payload)) return payload.Storage;
        var node = get_node(id, c);
        string storage = node.kind == NodeKind.Name ? TypedArrayBindings.GetValueOrDefault(node.symbol) :
            Uint8ArrayLiterals.ContainsKey(id) || OwnedByteCopies.ContainsKey(id) || OwnedByteConversions.ContainsKey(id) ? Uint8ArrayStorage :
            OwnedIntegerConstructions.GetValueOrDefault(id) ?? ownedArrayCalls.GetValueOrDefault(id);
        if (storage == null && PlainClasses.Reads.TryGetValue(id, out var field) && field.ArraySlot != 0)
            storage = ClassArrayFieldStorage.GetValueOrDefault(field.ArraySlot);
        return OwnedIntegerStorage(storage) || ArrayViewStorage(storage) ? storage : null;
    }

    void ValidateClassArrayFields()
    {
        if (ClassArrayFieldStorage.Count != PlainClasses.ArrayFields.Count)
            throw new MlirTypedRejectionException("Dynamic code is disabled. A class field needs proven typed array storage.");
    }

    void ValidateArrayCallbacks(Compiler c)
    {
        foreach (var targets in PlainClasses.ArrayCallbackCalls.Values.Distinct())
        {
            string[] signature = null;
            foreach (var target in targets)
            {
                var storage = MlirPlainClasses.CallbackNodes(c, target.children).Select(id =>
                {
                    if (!c.ArrayParameterHints.TryGetValue(id, out var family)) return null;
                    var parameter = get_node(id, c);
                    string raw = OwnedArrayStorage(family);
                    string actual = TypedArrayBindings.GetValueOrDefault(parameter.symbol);
                    if (actual == null || actual != raw && actual != ViewStorageForArray(raw))
                        throw new MlirTypedRejectionException("Dynamic code is disabled. A class callback needs proven typed array arguments.");
                    return actual;
                }).ToArray();
                int signatureLength = storage.Length;
                while (signatureLength != 0 && storage[signatureLength - 1] == null) signatureLength--;
                if (signatureLength != storage.Length) Array.Resize(ref storage, signatureLength);
                if (signature != null && !storage.SequenceEqual(signature))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. Class callbacks need matching array representations.");
                signature = storage;
            }
        }
    }

    internal bool OwnedArrayUse(int read, Compiler c, bool allowRecordField = false)
    {
        int id = Parents.at(read);
        if (id == 0) return false;
        var use = get_node(id, c);
        if (use.right == read && SupportsTypedArrayIteration(id, use, TypeKind.Number, c)) return true;
        if (use.left != read) return false;
        if (use.kind is NodeKind.If or NodeKind.Conditional) return true;
        if (use.kind == NodeKind.Unary && is_text(get_token(use.token, c).text, "!", c)) return true;
        if (allowRecordField && use.kind == NodeKind.Property &&
            get_node(Parents.at(id), c).kind == NodeKind.Object) return true;
        if (use.kind == NodeKind.Expression) return true;
        if (use.third != 0 || use.fourth != 0 || use.children != 0) return false;
        if (use.kind == NodeKind.Property && use.right == 0 && is_text(use.name, "length", c))
            return MlirPlainClasses.ReadOnlyUse(id, c, Parents, stopAtOuterProperty: true);
        return use.kind == NodeKind.Index && use.right != 0;
    }

    static bool NumericLength(Node construct, Compiler c)
    {
        var length = construct.children == 0 ? default : get_node(construct.children, c);
        return construct.children == 0 || length.next == 0 && length.kind != NodeKind.Spread &&
            (length.kind == NodeKind.Undefined || length.type != 0 && get_type(length.type, c).kind == TypeKind.Number);
    }

    // A closed module initializer can return an owned array without needing a
    // lexical frame. Keep the call at its original module position; only its
    // proven result and local storage use typed array representations.
    void PlanDirectModuleArrayFactories(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int FunctionOwner(int id)
        {
            for (; id != 0 && N(id).kind != NodeKind.Function; id = Parents.at(id)) { }
            return id;
        }

        string DirectStorage(Node target)
        {
            if (target.kind != NodeKind.BuiltinNamespace) return null;
            int name = get_token(target.token, c).text;
            if (is_text(name, "Uint8Array", c)) return Uint8ArrayStorage;
            if (is_text(name, "Uint16Array", c)) return Uint16ArrayStorage;
            if (is_text(name, "Int32Array", c)) return Int32ArrayStorage;
            return null;
        }

        var ids = Enumerable.Range(1, c.node_store.count()).ToArray();
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(FunctionOwner);
        var module = ModuleVariableDeclarations(c.statements, c);
        foreach (int declarationId in module)
        {
            var declaration = N(declarationId);
            if (declaration is not { constant: true, left: not 0, right: 0, third: 0, fourth: 0, symbol: not 0 } ||
                !Declarations.TryGetValue(declarationId, out var moduleBinding) || moduleBinding.Scope != 0 ||
                N(declaration.left) is not { kind: NodeKind.Call, left: not 0, children: 0, right: 0, third: 0, fourth: 0 } call ||
                Parents.at(declaration.left) != declarationId || N(call.left) is not { kind: NodeKind.FunctionValue, symbol: not 0 } value ||
                !ImmediateArrows.TryGetValue(value.symbol, out var sites) || sites.Calls.Length != 1 || sites.Calls[0] != declaration.left)
                continue;

            var function = sites.Function;
            int functionId = get_symbol(function.symbol, c).function;
            if (functionId == 0 || N(functionId) is not
                { kind: NodeKind.Function, right: 0, internal_continuation: false } ||
                !MlirPlainClasses.AlwaysReturnsOrThrows(N(functionId).left, c)) continue;
            var functionReturns = returns[functionId].ToArray();
            if (functionReturns.Length == 0) continue;

            int arraySymbol = 0, allocationId = 0;
            string storage = null;
            bool valid = true;
            foreach (int returnId in functionReturns)
            {
                var returned = N(returnId).left;
                if (returned == 0 || N(returned) is not { kind: NodeKind.Name, symbol: not 0 } name ||
                    !Bindings.TryGetValue(name.symbol, out var local) || local.IsParameter)
                {
                    valid = false;
                    break;
                }
                int localDeclaration = Declarations.FirstOrDefault(entry => entry.Value.Storage.symbol == name.symbol).Key;
                if (localDeclaration == 0 || FunctionOwner(localDeclaration) != functionId ||
                    local.IsVar || !local.Source.constant ||
                    N(local.Source.left) is not { kind: NodeKind.Construct, left: not 0, children: not 0, right: 0, third: 0, fourth: 0 } construct ||
                    DirectStorage(N(construct.left)) is not { } resultStorage ||
                    !NumericLength(construct, c))
                {
                    valid = false;
                    break;
                }
                if (N(localDeclaration).symbol != name.symbol ||
                    FunctionOwner(localDeclaration) != functionId ||
                    arraySymbol != 0 && (arraySymbol != name.symbol || storage != resultStorage))
                {
                    valid = false;
                    break;
                }
                arraySymbol = name.symbol;
                storage = resultStorage;
                allocationId = local.Source.left;
            }
            if (!valid || arraySymbol == 0 || allocationId == 0 ||
                OwnedIntegerConstructions.ContainsKey(allocationId) || OwnedArrayReturns.ContainsKey(function.symbol) ||
                TypedArrayBindings.ContainsKey(arraySymbol) || TypedArrayBindings.ContainsKey(declaration.symbol))
                continue;

            bool OnlyArrayUses(IEnumerable<int> reads, IReadOnlySet<int> allowedReturns) => reads.All(read =>
            {
                int parent = Parents.at(read);
                return allowedReturns.Contains(parent) || OwnedArrayUse(read, c);
            });

            var allowedReturns = functionReturns.ToHashSet();
            if (!OnlyArrayUses(names[arraySymbol], allowedReturns) ||
                !OnlyArrayUses(names[declaration.symbol], new HashSet<int>())) continue;

            TypedArrayBindings.Add(arraySymbol, storage);
            TypedArrayBindings.Add(declaration.symbol, storage);
            OwnedIntegerConstructions.Add(allocationId, storage);
            OwnedArrayReturns.Add(function.symbol, storage);
            ownedArrayCalls.Add(declaration.left, storage);
        }
    }

    void PlanOwnedIntegerArrays(Compiler c, Func<int, bool> deadUse = null)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var constructors = new Dictionary<int, string>();
        foreach (int call in TextEncoderCalls.Keys) constructors.Add(call, Uint8ArrayStorage);
        var byteLiterals = new Dictionary<int, string>();
        var byteCopies = new Dictionary<int, ByteWindow>();
        var windowCalls = new Dictionary<int, ByteWindow>();
        var possibleConversions = new Dictionary<int, int>();
        bool hasRecordKeyLoop = false;
        foreach (int id in ids)
        {
            var node = N(id);
            if (node.kind == NodeKind.ForIn && N(node.right).kind == NodeKind.Name) hasRecordKeyLoop = true;
            if (node.kind == NodeKind.Call && ByteWindowArgument(id, c) is {} window)
                windowCalls.Add(id, window);
            if (!PlainConstruction(node)) continue;
            string storage = BuiltinStorage(N(node.left));
            if (storage != null && PlanAllocation(node, storage) is {} allocation)
                AddAllocation(id, allocation);
        }
        var aliasCandidates = module.Where(id => N(id) is
            { symbol: not 0, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } binding &&
            BuiltinStorage(N(binding.left)) != null).ToArray();
        if (constructors.Count == 0 && byteLiterals.Count == 0 && byteCopies.Count == 0 && aliasCandidates.Length == 0 &&
            c.ArrayParameterHints.Count == 0 && Uint8ArrayParameters.Count == 0 && !hasRecordKeyLoop) return;

        // Uses in bodies that the emitter has already proved unreachable do
        // not prevent a live constructor alias from becoming a typed allocation.
        var names = ids.Where(id => N(id).kind == NodeKind.Name && deadUse?.Invoke(id) != true &&
                !PlainClasses.ConstructorRoutingNames.Contains(id))
            .ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        bool TypeAssertion(Node node) => node.kind == NodeKind.Assert &&
            is_text(get_token(node.token, c).text, "as", c);
        bool TypedCallbackArrayArgument(int callId, int argumentId, string storage)
        {
            if (storage != Uint8ArrayStorage ||
                !TypedCallbackSignatureCalls.TryGetValue(callId, out int signatureType) ||
                get_type(signatureType, c) is not { kind: TypeKind.CallbackSignature } signature) return false;
            int parameter = signature.fields;
            for (int argument = N(callId).children; argument != 0; argument = N(argument).next)
            {
                if (argument == argumentId)
                    return parameter != 0 && get_field(parameter, c).arrayFamily == OwnedArrayFamily.Uint8 &&
                        N(argument).type == get_field(parameter, c).type;
                if (parameter == 0) return false;
                parameter = get_field(parameter, c).next;
            }
            return false;
        }
        bool ByteCodeUnitAssertion(int assertion)
        {
            int outer = assertion;
            while (incoming[outer] == 1 && TypeAssertion(N(Parents.at(outer)))) outer = Parents.at(outer);
            int call = Parents.at(outer);
            return call != 0 && ByteCodeUnitSource(N(call), c) == outer;
        }
        var moduleOrder = ModuleStatements(c.statements, c)
            .Select((statement, index) => (statement, index))
            .ToDictionary(item => item.statement, item => item.index);
        int ModuleStatement(int id)
        {
            for (; id != 0 && !moduleOrder.ContainsKey(id); id = Parents.at(id)) { }
            return id;
        }
        bool ZeroUint8Construction(int id)
        {
            var construct = N(id);
            if (construct is not { kind: NodeKind.Construct, right: 0, third: 0, fourth: 0 }) return false;
            var target = N(construct.left);
            bool builtin = target.kind == NodeKind.BuiltinNamespace &&
                is_text(get_token(target.token, c).text, "Uint8Array", c);
            if (!builtin && target.kind == NodeKind.Name && target.symbol != 0 &&
                declarations[target.symbol].Count() == 1)
            {
                var (aliasDeclaration, alias) = declarations[target.symbol].Single();
                if (module.Contains(aliasDeclaration) && !alias.IsVar && !alias.IsParameter && alias.Scope == 0 &&
                    alias.Source.constant && alias.Source.kind == NodeKind.Variable && alias.Source.left != 0)
                {
                    var aliasTarget = N(alias.Source.left);
                    builtin = aliasTarget.kind == NodeKind.BuiltinNamespace &&
                        is_text(get_token(aliasTarget.token, c).text, "Uint8Array", c);
                }
            }
            return builtin && (construct.children == 0 ||
                N(construct.children) is { kind: NodeKind.Number, next: 0 } length &&
                number(get_token(length.token, c).text, c) == 0);
        }
        bool SafeModuleConstructor(int id)
        {
            if (constructors.ContainsKey(id) || TextDecoderConstructions.Contains(id) || TextEncoderInitializers.Contains(id))
                return true;
            var construct = N(id);
            if (construct.kind != NodeKind.Construct || N(construct.left).kind != NodeKind.BuiltinNamespace) return false;
            int name = get_token(N(construct.left).token, c).text;
            return is_text(name, "TextEncoder", c) || is_text(name, "TextDecoder", c);
        }
        var aliases = new List<(int Symbol, int[] Conversions)>();
        foreach (int id in aliasCandidates)
        {
            var binding = N(id);
            if (declarations[binding.symbol].Count() != 1 || !Declarations.TryGetValue(id, out var declaration) ||
                declaration.Scope != 0 || declaration.IsVar || declaration.IsParameter ||
                RootFunctions.ContainsKey(binding.symbol) || incoming[binding.left] != 1 || Parents.at(binding.left) != id)
                continue;
            string storage = BuiltinStorage(N(binding.left));
            var sites = new List<(int Id, ArrayAllocation Allocation)>();
            foreach (int read in names[binding.symbol])
            {
                int site = Parents.at(read);
                var construct = N(site);
                if (!PlainConstruction(construct) || construct.left != read || incoming[read] != 1) break;
                if (PlanAllocation(construct, storage) is not {} allocation) break;
                sites.Add((site, allocation));
            }
            if (sites.Count == 0 || sites.Count != names[binding.symbol].Count()) continue;
            foreach (var (site, allocation) in sites)
                if (!constructors.ContainsKey(site) && !byteLiterals.ContainsKey(site) &&
                    !byteCopies.ContainsKey(site) && !possibleConversions.ContainsKey(site))
                    AddAllocation(site, allocation);
            aliases.Add((binding.symbol, sites.Where(site => site.Allocation.ArraySource != 0).Select(site => site.Id).ToArray()));
        }
        // Constructor aliases with no array-to-array conversions are fully
        // proven above. Apply that proof before the remaining array analysis,
        // which can return early for an unrelated unsupported array use.
        foreach (var (symbol, conversions) in aliases)
        {
            if (conversions.Length != 0) continue;
            OwnedArrayConstructorAliases.Add(symbol);
            Captured.Remove(symbol);
        }
        foreach (var decode in TextDecoderCalls.Values)
        {
            if (decode.Input == 0 || N(decode.Input) is not { kind: NodeKind.Name, symbol: not 0 } input ||
                declarations[input.symbol].Count() != 1 || !moduleOrder.ContainsKey(ModuleStatement(decode.Input)))
                continue;
            var (declaration, binding) = declarations[input.symbol].Single();
            if (binding.IsVar || binding.IsParameter || binding.Scope != 0 || !module.Contains(declaration) ||
                !binding.Source.constant || binding.Source.kind != NodeKind.Variable || binding.Source.left == 0 ||
                !ZeroUint8Construction(binding.Source.left) ||
                !ModuleBindingPrecedes(declaration, decode.Input, incoming, c)) continue;

            int declarationOrder = moduleOrder[declaration];
            int decodeOrder = moduleOrder[ModuleStatement(decode.Input)];
            bool exposedBeforeDecode = names[input.symbol].Any(read =>
            {
                if (read == decode.Input || !ModuleBindingPrecedes(declaration, read, incoming, c)) return false;
                int statement = ModuleStatement(read);
                return statement != 0 && moduleOrder[statement] < decodeOrder;
            });
            if (exposedBeforeDecode) continue;

            // With no function that captures this binding, earlier unrelated
            // module effects cannot obtain the array without an evaluated read
            // (checked above). If a closure does capture it, require a quiet
            // interval so no earlier call can expose or detach the view.
            bool capturedByFunction = names[input.symbol].Any(read =>
                read != decode.Input && FunctionOwner(read) != 0);
            // Function bodies are dormant here; their module-scope call nodes remain in the scan.
            bool SafeLocalInitializer(int callId)
            {
                // Ignore only a direct IIFE whose work stays in fresh local arrays and local variables.
                if (N(callId) is not { kind: NodeKind.Call, left: not 0, children: 0, right: 0, third: 0, fourth: 0 } call ||
                    incoming[callId] != 1 || incoming[call.left] != 1 ||
                    N(call.left) is not { kind: NodeKind.FunctionValue, left: not 0 } value ||
                    N(value.left) is not { kind: NodeKind.Function, children: 0, left: not 0 } function)
                    return false;

                int owner = value.left;
                var localSymbols = declarations.SelectMany(group => group)
                    .Where(declaration => FunctionOwner(declaration.Key) == owner)
                    .Select(declaration => declaration.Value.Storage.symbol).ToHashSet();
                var localArrays = new HashSet<int>();
                foreach (int constructId in ids.Where(id => FunctionOwner(id) == owner && N(id).kind == NodeKind.Construct))
                {
                    var construct = N(constructId);
                    if (N(construct.left).kind != NodeKind.BuiltinNamespace ||
                        BuiltinStorage(N(construct.left)) is null || construct.children == 0 ||
                        N(construct.children) is not { kind: NodeKind.Number, next: 0 }) return false;
                    int declaration = Parents.at(constructId);
                    if (N(declaration) is not { kind: NodeKind.Variable, left: var initializer, symbol: not 0 } ||
                        initializer != constructId) return false;
                    localArrays.Add(N(declaration).symbol);
                }

                bool LocalArrayReceiver(int id) => N(id) is { kind: NodeKind.Name, symbol: not 0 } receiver &&
                    localArrays.Contains(receiver.symbol);
                bool LocalTarget(int id) => N(id) is { kind: NodeKind.Name, symbol: not 0 } target &&
                    localSymbols.Contains(target.symbol) || N(id) is { kind: NodeKind.Index, left: not 0 } index &&
                    LocalArrayReceiver(index.left);

                foreach (int id in ids.Where(id => FunctionOwner(id) == owner))
                {
                    var node = N(id);
                    bool safe = node.kind switch
                    {
                        NodeKind.Number or NodeKind.String or NodeKind.Boolean or NodeKind.Null or NodeKind.Undefined or
                            NodeKind.Binary or NodeKind.Unary or NodeKind.Conditional or NodeKind.Sequence or NodeKind.Block or
                            NodeKind.Variable or NodeKind.Return or NodeKind.If or NodeKind.While or NodeKind.Do or NodeKind.For or
                            NodeKind.Break or NodeKind.Continue or NodeKind.Expression => true,
                        NodeKind.Function => id == owner,
                        NodeKind.Name => localSymbols.Contains(node.symbol),
                        NodeKind.Construct => N(node.left).kind == NodeKind.BuiltinNamespace &&
                            BuiltinStorage(N(node.left)) is not null && node.children != 0 &&
                            N(node.children) is { kind: NodeKind.Number, next: 0 },
                        NodeKind.BuiltinNamespace => N(Parents.at(id)) is { kind: NodeKind.Construct, left: var target } && target == id,
                        NodeKind.Index => LocalArrayReceiver(node.left),
                        NodeKind.Property => is_text(node.name, "length", c) && LocalArrayReceiver(node.left),
                        NodeKind.Assign => LocalTarget(node.left),
                        NodeKind.Update => N(node.left) is { kind: NodeKind.Name, symbol: not 0 } updated &&
                            localSymbols.Contains(updated.symbol),
                        _ => false
                    };
                    if (!safe) return false;
                }
                return true;
            }
            bool InertClassDefinition(int callId)
            {
                var call = N(callId);
                if (call is not { kind: NodeKind.Call, left: not 0, children: 0, right: 0, third: 0, fourth: 0 } ||
                    !is_text(get_token(call.token, c).text, "class definition", c) ||
                    N(call.left) is not { kind: NodeKind.FunctionValue, left: not 0 } value ||
                    N(value.left) is not { kind: NodeKind.Function, children: 0, left: not 0, right: 0, third: 0 } factory ||
                    N(factory.left) is not { kind: NodeKind.Block, children: not 0 } body)
                    return false;

                var binding = N(body.children);
                if (binding is not { kind: NodeKind.Variable, symbol: not 0, left: not 0, right: 0, third: 0,
                    fourth: 0, next: not 0 } ||
                    N(binding.left) is not { kind: NodeKind.ClassValue, left: not 0, third: 0, fourth: not 0 } klass ||
                    N(klass.fourth) is not { kind: NodeKind.Undefined, left: 0, right: 0, third: 0, fourth: 0, children: 0 } marker ||
                    !is_text(get_token(marker.token, c).text, "instance", c) ||
                    N(binding.next) is not { kind: NodeKind.ClassStatic, left: not 0, right: not 0, third: 0,
                        fourth: 0, children: 0, next: not 0 } statics ||
                    N(statics.left) is not { kind: NodeKind.Name } staticTarget || staticTarget.symbol != binding.symbol ||
                    N(statics.next) is not { kind: NodeKind.Return, left: not 0, next: 0 } returned ||
                    N(returned.left) is not { kind: NodeKind.Name } result || result.symbol != binding.symbol)
                    return false;

                bool DeferredFunction(int reference, bool empty)
                {
                    if (reference == 0 || N(reference) is not { kind: NodeKind.FunctionValue, left: not 0 } literal ||
                        N(literal.left) is not { kind: NodeKind.Function, left: not 0 } function ||
                        N(function.left) is not { kind: NodeKind.Block } block)
                        return false;
                    return !empty || block.children == 0;
                }
                if (!DeferredFunction(klass.left, false) ||
                    klass.right != 0 && !DeferredFunction(klass.right, false) ||
                    !DeferredFunction(statics.right, true)) return false;
                for (int memberId = klass.children; memberId != 0; memberId = N(memberId).next)
                {
                    var member = N(memberId);
                    if (member.kind != NodeKind.Property || member.name == 0 || member.right != 0 ||
                        member.third != 0 || member.fourth != 0 || member.children != 0 ||
                        !DeferredFunction(member.left, false)) return false;
                }
                return true;
            }
            bool interveningEffect = capturedByFunction && ids.Any(id =>
            {
                var node = N(id);
                if (FunctionOwner(id) != 0 ||
                    node.kind is not (NodeKind.Call or NodeKind.Construct or NodeKind.Property or NodeKind.Index or NodeKind.Assign) ||
                    !ModuleBindingPrecedes(declaration, id, incoming, c)) return false;
                int statement = ModuleStatement(id);
                if (statement == 0) return false;
                int order = moduleOrder[statement];
                if (order <= declarationOrder || order >= decodeOrder) return false;
                if (node.kind == NodeKind.Call && SafeLocalInitializer(id)) return false;
                if (node.kind == NodeKind.Call && InertClassDefinition(id)) return false;
                if (node.kind == NodeKind.Construct && SafeModuleConstructor(id)) return false;
                return true;
            });
            if (!interveningEffect) EmptyTextDecoderInputs.Add(decode.Input);
        }
        if (constructors.Count == 0 && byteLiterals.Count == 0 && byteCopies.Count == 0 &&
            c.ArrayParameterHints.Count == 0 && Uint8ArrayParameters.Count == 0 && !hasRecordKeyLoop) return;
        FindRecordSortCaptures(c, names, incoming);
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var functions = MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming,
                parameter => CanUseOptionalArray(parameter) || CanUseArrayDefault(parameter), CanUseArrayDefault)
            .Concat(ModuleArrows.Values)
            .Concat(ClosedMethodCallSites())
            .Concat(PlainClasses.ClosedConstructorCallSites(c, parameter => c.ArrayParameterHints.ContainsKey(parameter) ||
                PlainClasses.ConstructorRecordParameters.Contains(N(parameter).symbol)))
            .Concat(ArrayCallbackSites())
            .GroupBy(group => group.Function.symbol)
            .ToDictionary(group => group.Key, group =>
            {
                var sites = group.ToArray();
                var function = sites[0].Function;
                if (sites.Any(site => site.Function.left != function.left || site.Function.children != function.children))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A typed array parameter has conflicting call targets.");
                var calls = sites.SelectMany(site => site.Calls.Select((call, index) =>
                    (Call: call, Arguments: site.Arguments[index])))
                    .GroupBy(site => site.Call).ToArray();
                if (calls.Any(call => call.Skip(1).Any(site =>
                        !site.Arguments.SequenceEqual(call.First().Arguments))))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A typed array call has conflicting arguments.");
                return new MlirPlainClasses.RootCallSites(function,
                    calls.Select(call => call.Key).ToArray(),
                    calls.Select(call => call.First().Arguments).ToArray());
            });
        var calls = functions.Values
            .SelectMany(group => group.Calls.Select((call, index) => (call, index, group)))
            // A delegate field can hold different targets on different instances.
            .ToLookup(site => site.call);
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(FunctionOwner);
        var returned = new Dictionary<int, string>();
        var optional = new Dictionary<int, string>();
        var optionalParametersWithCheckedReads = new HashSet<int>();
        var nullableLocals = new HashSet<int>();
        var guardedLocals = new HashSet<int>();
        var guardedInitializers = new Dictionary<int, string>();
        var stringOrByteViews = new Dictionary<int, int>();
        var missingLiterals = new Dictionary<int, string>();
        var guardedReads = new Dictionary<int, string>();
        var projections = new Dictionary<int, string>();
        var fallbacks = new HashSet<int>();
        var recordFields = new Dictionary<int, string>();
        var returnedRecordArrayProducers = new Dictionary<int, int[]>();
        var recordArrayTests = new HashSet<int>();
        var guardedRecordFields = new Dictionary<(int Receiver, int Name), HashSet<int>>();
        var decodeInputs = new HashSet<int>();
        var openByteViewParameters = new HashSet<int>();
        var byteArrayToNumbers = new HashSet<int>();
        var byteJoinReceivers = new HashSet<int>();
        var byteCodeUnitCalls = new Dictionary<int, int>();
        var assertions = new HashSet<int>();
        var presenceComparisons = new Dictionary<int, (int Operand, bool PresentOnTrue)>();
        var uninitialized = new HashSet<int>();
        var values = new Dictionary<int, string>();
        var bindings = new Dictionary<int, string>();
        var required = new Dictionary<int, string>();
        foreach (int call in ids)
            if (ByteCodeUnitSource(N(call), c) is int source && source != 0)
                required.TryAdd(source, Uint8ArrayStorage);
        var patternBindings = new Dictionary<int, (int Pattern, string Storage, int[] Producers)>();
        Dictionary<int, OwnedTupleColumn> tupleColumns = null;
        var tupleElements = new HashSet<int>();
        var queuedTupleColumns = new HashSet<OwnedTupleColumn>();
        ByteRecordPlans byteRecordPlans = null;
        var activeByteRecords = new HashSet<ByteRecordPlan>();
        var byteRecordBranches = new Dictionary<int, bool>();
        var byteRecordReads = new HashSet<int>();
        var byteRecordSnapshotReads = new HashSet<int>();
        var requiredByteListFields = new Dictionary<int, int>();
        var optionalLengths = new HashSet<int>();
        var pending = new Queue<int>();
        var viewSuccessors = new Dictionary<int, List<int>>();
        foreach (var (left, right) in PlainClasses.EquivalentPayloadArraySlots)
        {
            string storage = PlainClasses.PayloadArraySlots[left];
            LinkArrayValue(storage, left, right);
            LinkArrayValue(storage, right, left);
        }
        foreach (var (id, storage) in constructors)
        {
            Queue(id, storage);
        }
        foreach (int id in byteLiterals.Keys) Queue(id, Uint8ArrayStorage);
        foreach (int symbol in Uint8ArrayParameters)
        {
            int declaration = declarations[symbol].Count() == 1 ? declarations[symbol].Single().Key : 0;
            int owner = declaration == 0 ? 0 : N(FunctionOwner(declaration)).symbol;
            bool callbackTarget = TypedCallbackTargets.Contains(owner);
            bool bound = callbackTarget ? Bind(symbol, Uint8ArrayStorage) : BindParameterInFunction(symbol, Uint8ArrayStorage);
            if (!bound) return;
        }
        foreach (var (id, storage) in recordFields) Queue(id, storage);
        foreach (var (initializer, field) in PlainClasses.PayloadArrayInitializers)
        {
            if (!Require(initializer, field.Storage)) return;
            if (field.PayloadSlot != 0) LinkArrayValue(field.Storage, initializer, field.PayloadSlot);
        }
        // Only seed aliases that the nullable-local proof can audit for presence.
        foreach (var (site, field) in PlainClasses.PayloadArrayAccesses)
            if (N(site).kind == NodeKind.Property)
            {
                if (field.PayloadSlot != 0) LinkArrayValue(field.Storage, field.PayloadSlot, site);
                if (N(Parents.at(site)) is { kind: NodeKind.Variable } local &&
                    local.left == site && !Queue(site, field.Storage)) return;
            }
        var copySources = new HashSet<int>();
        var byteSets = new Dictionary<int, ByteSet>();
        var arrayViews = new Dictionary<int, ArrayView>();
        var byteConversions = new Dictionary<int, ByteArrayConversion>();
        var classArrayWrites = new Dictionary<int, string>();
        foreach (var (slot, field) in PlainClasses.ArrayFields)
        {
            if (field.Initializer != 0 && !RequireStore(field.Initializer)) return;
            foreach (int write in field.Writes)
            {
                classArrayWrites.Add(write, field.Storage);
                if (!RequireStore(N(write).right)) return;
            }
            foreach (int read in field.Reads)
            {
                if (!Queue(read, field.Storage)) return;
                LinkArrayValue(field.Storage, slot, read);
            }

            bool RequireStore(int source)
            {
                LinkArrayValue(field.Storage, source, slot);
                return Require(source, field.Storage);
            }
        }
        foreach (var (id, copy) in byteCopies)
        {
            if (!ExactByteWindow(copy, incoming, c) || !Require(copy.Source, Uint8ArrayStorage))
                return;
            Queue(id, Uint8ArrayStorage);
            copySources.Add(copy.Source);
        }

        if (hasRecordKeyLoop)
            foreach (var record in ByteRecordCandidates().Absent)
                ActivateByteRecord(record);

        bool tryHints = c.ArrayParameterHints.Count != 0;
        foreach (var decode in TextDecoderCalls.Values)
        {
            if (decode.Input == 0 || N(decode.Input) is not { kind: NodeKind.Name, symbol: not 0 } input ||
                declarations[input.symbol].Count() != 1) continue;
            var (declaration, binding) = declarations[input.symbol].Single();
            if (!binding.IsParameter || !c.ArrayParameterHints.TryGetValue(declaration, out var family) ||
                family != OwnedArrayFamily.Uint8) continue;

            // A declared Uint8Array parameter has a typed ABI even when the
            // function is exported and has no closed set of internal callers.
            // The worklist still validates every use in the body. Open byte
            // array boundaries use views to preserve subarray offset/length.
            int owner = N(FunctionOwner(declaration)).symbol;
            bool hasClosedCallSites = functions.ContainsKey(owner);
            if ((hasClosedCallSites
                    ? !BindParameterInFunction(input.symbol, Uint8ArrayStorage)
                    : CanUseOptionalArray(binding.Source) || CanUseArrayDefault(binding.Source) ||
                      !Bind(input.symbol, Uint8ArrayStorage)) ||
                !Queue(decode.Input, Uint8ArrayStorage)) return;
            if (!hasClosedCallSites) openByteViewParameters.Add(declaration);
        }
        while (true)
        {
            if (!pending.TryDequeue(out int id))
            {
                if (QueueRequiredInput() is bool queued)
                {
                    if (!queued) return;
                    continue;
                }
                if (QueueTupleBindings()) continue;
                if (!tryHints) break;
                tryHints = false;
                if (!SeedHintedOptionalArrayParameters()) return;
                continue;
            }
            if (incoming[id] != 1) return;
            string storage = values[id];
            int parent = Parents.at(id);
            var use = N(parent);
            if (PlainClasses.TupleMapUnwrapOperands.Contains(id)) continue;
            if (use.kind == NodeKind.Property && use.left == id &&
                PlainClasses.TupleMapBareElements.Contains(id) && PlanTupleElement(id)) continue;
            if (use.children == id && (IsArrayBufferViewTest(use, c) || MlirPlainClasses.IsCertifiedArrayTest(use, c)))
                continue;
            bool directArgument = use.kind is NodeKind.Call or NodeKind.Construct && use.left != id && calls.Contains(parent);
            bool typedCallbackArrayArgument = use.kind == NodeKind.Call && TypedCallbackArrayArgument(parent, id, storage);
            bool localAssignment = use.kind == NodeKind.Assign && use.right == id &&
                N(use.left).kind == NodeKind.Name && PlainAssignment(use, c);
            if (byteRecordReads.Contains(id) && use.kind == NodeKind.Variable && use.left == id &&
                !byteRecordSnapshotReads.Contains(id))
            {
                // Check the actual initializer even if a different assignment
                // already caused the worklist to bind this local.
                if (!use.constant || !names[use.symbol].All(read => GuardArrayRead(read, storage))) return;
            }
            if (byteRecordReads.Contains(id) && use.kind != NodeKind.Variable && !GuardArrayRead(id, storage))
            {
                if (byteRecordSnapshotReads.Contains(id))
                {
                    // A key from the record's own snapshot still names a byte view.
                    if (use.right == id && PlainAssignment(use, c) && PlanByteRecordWrite(parent, storage)) continue;
                    if (use.kind == NodeKind.Array && PlanTupleElement(id)) continue;
                    if (!directArgument && !localAssignment) return;
                }
                else if (use.kind != NodeKind.Call || !directArgument || !GuardByteRecordArgument(parent, id, storage))
                    return;
            }
            if (copySources.Contains(id)) continue;
            if (use.right == id && PlainClasses.ArrayFields.TryGetValue(parent, out var classField) &&
                classField.Initializer == id) continue;
            if (storage == Uint8ArrayStorage && TryFindByteSetUse(id, incoming, c, out int set, out var transfer))
            {
                if (byteSets.TryAdd(set, transfer) &&
                    (!Require(transfer.Target, Uint8ArrayStorage) || !Require(transfer.Window.Source, Uint8ArrayStorage))) return;
                continue;
            }
            if (storage == Uint8ArrayStorage && TextDecoderCalls.TryGetValue(parent, out var decode) && decode.Input == id)
            {
                decodeInputs.Add(id);
                continue;
            }
            if (storage == Uint8ArrayStorage && incoming[parent] == 1 && ArrayFromSource(use, c) == id)
            {
                byteArrayToNumbers.Add(parent);
                continue;
            }
            if (storage == Uint8ArrayStorage && use.kind == NodeKind.Property && incoming[parent] == 1)
            {
                int call = Parents.at(parent);
                if (incoming[call] == 1 && N(call).left == parent && MethodReceiver(N(call), "join", c) == id)
                {
                    byteJoinReceivers.Add(id);
                    continue;
                }
            }
            int byteCodeUnitCall = use.kind == NodeKind.Spread ? Parents.at(parent) : parent;
            if (storage == Uint8ArrayStorage && byteCodeUnitCall != 0 && incoming[byteCodeUnitCall] == 1 &&
                ByteCodeUnitSource(N(byteCodeUnitCall), c) == id)
            {
                if (byteCodeUnitCalls.TryGetValue(byteCodeUnitCall, out int source) && source != id) return;
                byteCodeUnitCalls.TryAdd(byteCodeUnitCall, id);
                continue;
            }
            int windowCall = use.kind == NodeKind.Property ? Parents.at(parent) : 0;
            if (ViewStorageForArray(storage) is {} viewStorage && windowCalls.TryGetValue(windowCall, out var window) &&
                window.Source == id && ExactByteWindow(window, incoming, c))
            {
                arrayViews.TryAdd(windowCall, new(window, viewStorage));
                if (!Queue(windowCall, storage)) return;
            }
            else if (possibleConversions.GetValueOrDefault(parent) == id)
            {
                byteConversions.Add(parent, new(id, storage));
                if (!Queue(parent, Uint8ArrayStorage)) return;
            }
            else if (use.right == id && IsGuardedArrayInitializer(parent, use))
            {
                guardedInitializers.TryAdd(parent, storage);
                if (!Queue(parent, storage)) return;
                LinkArrayValue(storage, id, parent);
            }
            else if (use is { kind: NodeKind.Variable, right: 0, third: 0, fourth: 0 } &&
                use.left == id && Declarations.TryGetValue(parent, out var declaration) && !declaration.IsVar)
            {
                LinkArrayValue(storage, id, parent);
                if (declaration.IsParameter)
                {
                    if (!CanUseArrayDefault(use) || !BindParameterInFunction(use.symbol, storage)) return;
                }
                else if (!Bind(use.symbol, storage)) return;
            }
            else if (localAssignment)
            {
                var target = N(use.left);
                var bound = Bindings.TryGetValue(target.symbol, out var binding) && binding.IsParameter
                    ? BindParameterInFunction(target.symbol, storage)
                    : Bind(target.symbol, storage);
                if (!bound || !Queue(parent, storage)) return;
                int slot = declarations[target.symbol].Single().Key;
                LinkArrayValue(storage, id, slot);
                LinkArrayValue(storage, slot, parent);
            }
            else if (use.left == id && use.kind == NodeKind.Assert &&
                is_text(get_token(use.token, c).text, "non-null assertion", c))
            {
                assertions.Add(parent);
                if (!Queue(parent, storage)) return;
                LinkArrayValue(storage, id, parent);
            }
            else if (use.left == id && TypeAssertion(use) && ByteCodeUnitAssertion(parent))
            {
                if (!Queue(parent, storage)) return;
                LinkArrayValue(storage, id, parent);
            }
            else if (use.left == id && TypeAssertion(use) &&
                OwnedArrayStorage(c.TypedArrayAssertionHints.GetValueOrDefault(parent)) == storage)
            {
                assertions.Add(parent);
                if (!Queue(parent, storage)) return;
                LinkArrayValue(storage, id, parent);
            }
            else if (use is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 } &&
                (use.right == id || use.third == id))
            {
                if (!Require(use.right, storage) || !Require(use.third, storage) || !Queue(parent, storage)) return;
                LinkArrayValue(storage, id, parent);
            }
            else if (use.right == id && IsArrayFallback(use) && N(use.left) is { kind: NodeKind.Name } input)
            {
                if (!Bindings.TryGetValue(input.symbol, out var binding)) return;
                if (binding.IsParameter)
                {
                    if (!CanUseOptionalArray(binding.Source) || !BindParameterInFunction(input.symbol, storage)) return;
                }
                else if (!PlainProperty(binding.Source.left) || !Bind(input.symbol, storage)) return;
                LinkArrayValue(storage, id, parent);
            }
            else if (use.right == id && IsArrayFallback(use) && PlainProperty(use.left))
            {
                if (!recordFields.TryAdd(use.left, storage) || !Queue(parent, storage)) return;
                fallbacks.Add(parent);
                LinkArrayValue(storage, id, parent);
            }
            else if (use.right == id && IsArrayFallback(use) && OptionalRecordProjectionField(use.left) != 0)
            {
                if ((!AbsentOptionReads.Contains(use.left) && !PlanOptionalRecordProjection(use.left, storage)) ||
                    !Queue(parent, storage)) return;
                fallbacks.Add(parent);
                LinkArrayValue(storage, id, parent);
            }
            else if (use.right == id && classArrayWrites.TryGetValue(parent, out string fieldStorage))
            {
                if (fieldStorage != storage || !Queue(parent, storage)) return;
                LinkArrayValue(storage, id, parent);
            }
            else if (use.right == id && PlainAssignment(use, c) && N(use.left).kind is NodeKind.Index or NodeKind.Property &&
                PlanByteRecordWrite(parent, storage)) continue;
            else if (use is { kind: NodeKind.Property } && use.left == id && PlanByteRecordWrite(parent, storage)) continue;
            else if (use.right == id && PlainAssignment(use, c) && PlainProperty(use.left))
            {
                if (!recordFields.TryAdd(parent, storage)) return;
                LinkArrayValue(storage, id, parent);
            }
            else if (incoming[parent] == 1 && PlainSequence(use) && (use.left == id || use.right == id))
            {
                if (use.right == id)
                {
                    if (!Queue(parent, storage)) return;
                    LinkArrayValue(storage, id, parent);
                }
            }
            else if (use.kind == NodeKind.Return && use.left == id)
            {
                if (!BindReturn(parent, storage)) return;
                LinkArrayValue(storage, id, FunctionOwner(parent));
            }
            else if (use.kind == NodeKind.Array && PlanTupleElement(id)) continue;
            else if (typedCallbackArrayArgument) continue;
            else if (directArgument)
            {
                foreach (var site in calls[parent])
                {
                    int position = Array.IndexOf(site.group.Arguments[site.index], id);
                    if (position < 0) return;
                    int parameter = site.group.Function.children;
                    for (int index = 0; index < position; index++) parameter = N(parameter).next;
                    if (!BindParameter(site.group, position, N(parameter), storage)) return;
                    if (ViewStorageForArray(storage) != null)
                        LinkArrayValue(storage, id, declarations[N(parameter).symbol].Single().Key);
                }
            }
            else if (!IsFixedViewElement(id) && !OwnedArrayUse(id, c, allowRecordField: true)) return;
        }
        if (!BindArrayPresenceParameters()) return;
        var deferredSources = new HashSet<int>();
        foreach (var (copy, transfer) in byteSets.ToArray())
        {
            int source = transfer.Window.Source;
            if (transfer.Window.Subarray != 0 || values.ContainsKey(source) || N(source) is not { kind: NodeKind.Name } name ||
                declarations[name.symbol].Count() != 1) continue;
            var (declaration, binding) = declarations[name.symbol].Single();
            if (!binding.IsParameter || !CanUseOptionalArray(binding.Source) ||
                !functions.ContainsKey(N(FunctionOwner(declaration)).symbol)) continue;
            foreach (int read in names[name.symbol])
            {
                int length = Parents.at(read);
                if (N(length).left != read || ByteLengthSource(length, c, incoming) != name.symbol) continue;
                int snapshot = Parents.at(length);
                if (!Declarations.TryGetValue(snapshot, out var local) ||
                    local is not { IsParameter: false, IsVar: false, Scope: > 0, Source:
                        { kind: NodeKind.Variable, constant: true, left: not 0 } initializer } ||
                    initializer.left != length || Captured.Contains(initializer.symbol) ||
                    !BindingPrecedes(snapshot, copy, incoming, c) ||
                    !InsideTruthyArm(copy, initializer.symbol, c, incoming)) continue;
                // The byte-array worklist could not prove this source. Defer just
                // this requirement until the closed union parameter ABI is known.
                byteSets[copy] = transfer with { LengthGuard = initializer.symbol };
                deferredSources.Add(source);
                break;
            }
        }
        if (tupleElements.Any(id => !queuedTupleColumns.Contains(tupleColumns[id])) ||
            required.Any(entry => values.GetValueOrDefault(entry.Key) != entry.Value && !deferredSources.Contains(entry.Key)) ||
            aliases.Any(alias => alias.Conversions.Any(site => !byteConversions.ContainsKey(site)))) return;
        var viewRecordFields = LinkGuardedRecordFields();
        viewRecordFields.UnionWith(requiredByteListFields.Keys);
        // Representation follows values into their destinations. In particular a
        // view parameter does not force the caller's original array off byte[].
        var viewValues = arrayViews.Keys.ToHashSet();
        viewValues.UnionWith(openByteViewParameters);
        viewValues.UnionWith(byteRecordReads);
        viewValues.UnionWith(requiredByteListFields.Keys);
        var views = new Queue<int>(viewValues);
        while (views.TryDequeue(out int current))
            if (viewSuccessors.TryGetValue(current, out var destinations))
                foreach (int destination in destinations)
                    if (viewValues.Add(destination)) views.Enqueue(destination);
        if (returnedRecordArrayProducers.Values.Any(producers =>
            producers.Select(viewValues.Contains).Distinct().Count() != 1)) return;
        viewRecordFields.UnionWith(returnedRecordArrayProducers.Keys.Where(viewValues.Contains));
        var tupleViews = tupleElements.Where(viewValues.Contains).Select(id => tupleColumns[id])
            .Where(column => column.AllowsViews).Distinct().SelectMany(column => column.Producers).ToHashSet();
        if (viewValues.Count != 0 &&
            (PlainClasses.RawPayloadArraySlots.Overlaps(viewValues) ||
             PlainClasses.PayloadArrayAccesses.Any(access => PlainClasses.Writes.ContainsKey(access.Key) &&
                viewValues.Contains(access.Value.PayloadSlot)) ||
             bindings.Keys.Any(symbol => viewValues.Contains(declarations[symbol].Single().Key) &&
                (optionalParametersWithCheckedReads.Contains(symbol) || nullableLocals.Contains(symbol) ||
                 uninitialized.Contains(symbol) || CanBorrowCapturedReference(symbol))) ||
             recordFields.Keys.Any(id => viewValues.Contains(id) && !viewRecordFields.Contains(id) &&
                 !(PlainClasses.PayloadArrayAccesses.TryGetValue(id, out var field) && viewValues.Contains(field.PayloadSlot))) ||
             tupleElements.Any(id => viewValues.Contains(id) && !tupleViews.Contains(id)) ||
             patternBindings.Values.Any(binding => binding.Producers.Any(id =>
                 viewValues.Contains(id) && !tupleViews.Contains(id))))) return;
        PlanUnobservedArrayMissingKeys(c, names, declarations, incoming, functions.Values, bindings, constructors, viewValues);
        foreach (var (id, view) in arrayViews) OwnedArrayViews.Add(id, view);
        foreach (var (slot, field) in PlainClasses.ArrayFields)
            ClassArrayFieldStorage.Add(slot, viewValues.Contains(slot) ? ViewStorageForArray(field.Storage) : field.Storage);
        foreach (var (slot, storage) in PlainClasses.PayloadArraySlots)
            if (viewValues.Contains(slot)) PayloadArrayViewStorage.Add(slot, ViewStorageForArray(storage));
        foreach (int id in viewValues)
            if (values.TryGetValue(id, out string storage)) viewValueStorage.Add(id, ViewStorageForArray(storage));
        typedDecodeInputs.UnionWith(decodeInputs);
        ByteArrayToNumbers.UnionWith(byteArrayToNumbers);
        ByteJoinReceivers.UnionWith(byteJoinReceivers);
        foreach (var (call, source) in byteCodeUnitCalls) ByteCodeUnitCalls.Add(call, source);
        foreach (var (symbol, storage) in bindings)
            TypedArrayBindings.Add(symbol, viewValues.Contains(declarations[symbol].Single().Key)
                ? ViewStorageForArray(storage) : storage);
        foreach (var (id, storage) in constructors) OwnedIntegerConstructions.Add(id, storage);
        foreach (var (id, bytes) in byteLiterals) Uint8ArrayLiterals.TryAdd(id, bytes);
        foreach (var (id, copy) in byteCopies) OwnedByteCopies.Add(id, copy);
        foreach (var (id, transfer) in byteSets) OwnedByteSets.Add(id, transfer);
        foreach (var (id, conversion) in byteConversions) OwnedByteConversions.Add(id, conversion);
        foreach (var (symbol, storage) in returned)
        {
            string physical = viewValues.Contains(get_symbol(symbol, c).function) ? ViewStorageForArray(storage) : storage;
            OwnedArrayReturns.Add(symbol, physical);
            foreach (int call in functions[symbol].Calls) ownedArrayCalls.Add(call, physical);
        }
        UninitializedOwnedArrays.UnionWith(uninitialized);
        OptionalOwnedArrayParameters.UnionWith(optional.Keys);
        NullableOwnedArrayLocals.UnionWith(nullableLocals);
        NullableOwnedArrayLocals.UnionWith(guardedLocals);
        foreach (var (id, storage) in guardedInitializers)
            GuardedOwnedArrayInitializers.Add(id, viewValues.Contains(id) ? ViewStorageForArray(storage) ?? storage : storage);
        foreach (var (symbol, initializer) in stringOrByteViews)
        {
            StringOrByteViewLocals.Add(symbol);
            StringOrByteViewInitializers.Add(initializer);
        }
        foreach (var (id, storage) in missingLiterals) MissingOwnedArrayLiterals.Add(id, storage);
        foreach (var (id, storage) in guardedReads) GuardedOwnedArrayReads.Add(id, storage);
        foreach (var (id, storage) in projections) OptionalOwnedArrayProjections.Add(id, storage);
        foreach (var (symbol, binding) in patternBindings)
            RequiredRecordArrayBindings.Add(symbol, (binding.Pattern, binding.Producers.Any(tupleViews.Contains)
                ? ViewStorageForArray(binding.Storage) : binding.Storage));
        foreach (int id in tupleElements)
            OwnedArrayTupleElements.Add(id, tupleViews.Contains(id) ? ViewStorageForArray(values[id]) : values[id]);
        foreach (var record in activeByteRecords)
        {
            ByteRecordReturns.UnionWith(record.Functions);
            ByteRecordBindings.UnionWith(record.Bindings);
            OptionalByteRecordParameters.UnionWith(record.OptionalParameters);
            foreach (var (read, field) in record.Fields) ByteRecordFields.Add(read, field);
            ByteRecordCreations.UnionWith(record.Creations);
            ByteRecordReads.UnionWith(record.Reads);
            ByteRecordWrites.UnionWith(record.Writes.Keys.Where(site => N(site).kind == NodeKind.Assign));
            if (record.KeyCalls.Length != 0 || record.KeyLoops.Length != 0)
            {
                EnumerableByteRecordCreations.UnionWith(record.Creations);
                ByteRecordKeyCalls.UnionWith(record.KeyCalls);
                ByteRecordKeyLoops.UnionWith(record.KeyLoops);
            }
        }
        foreach (var (branch, outcome) in byteRecordBranches) KnownBranches.Add(branch, outcome);
        OwnedArrayFallbacks.UnionWith(fallbacks);
        OptionalOwnedArrayLengths.UnionWith(optionalLengths);
        if (optionalLengths.Count != 0)
            foreach (var binding in Declarations.Values)
                if (binding is { Scope: > 0, IsParameter: false, IsVar: false, Source:
                    { kind: NodeKind.Variable, constant: true, left: not 0 } local } &&
                    optionalLengths.Contains(local.left) && declarations[local.symbol].Count() == 1 &&
                    !Captured.Contains(local.symbol))
                    OptionalOwnedArrayLengthBindings.Add(local.symbol);
        foreach (var (id, storage) in recordFields)
            OwnedArrayRecordFields.Add(id, viewValues.Contains(id) ? ViewStorageForArray(storage) : storage);
        if (requiredByteListFields.Count != 0 || PlainClasses.TupleMapBareElements.Count != 0 ||
            PlainClasses.TupleMapUnwrapOperands.Count != 0)
        {
            // Branch plans already prove that every write supplies a present byte array.
            var presentSnapshots = activeByteRecords.Where(record => record.Branches.Count != 0)
                .SelectMany(record => record.SnapshotReads).ToHashSet();
            var tupleProjectionSources = queuedTupleColumns
                .SelectMany(column => column.Reads.Select(read => (Read: read, column.Producers)))
                .ToLookup(projection => projection.Read, projection => projection.Producers);
            var present = new Dictionary<int, bool>();
            foreach (var (read, index) in requiredByteListFields) RequiredByteListFields.Add(read, index);
            if (requiredByteListFields.Count != 0)
                foreach (var (id, storage) in values)
                {
                    var property = N(Parents.at(id));
                    if (storage == Uint8ArrayStorage && property.kind == NodeKind.Property && property.left == id &&
                        N(Parents.at(Parents.at(id))).kind == NodeKind.Object && PresentListValue(id, budget: 16))
                        PresentByteListInitializers.Add(id);
                }
            foreach (var map in PlainClasses.TupleMapCandidates)
                if (map.HasUntupledEntries || map.Unwraps.Length != 0)
                    PresentTupleMapPayloads.UnionWith(map.PayloadProducers.Where(id => PresentListValue(id, budget: 16)));

            bool PresentListValue(int id, int budget)
            {
                if (budget == 0 || incoming[id] != 1 || values.GetValueOrDefault(id) != Uint8ArrayStorage) return false;
                if (!present.TryAdd(id, false)) return present[id];
                bool proven = byteCopies.ContainsKey(id) || byteConversions.ContainsKey(id) || presentSnapshots.Contains(id) ||
                    PresentByteValue(id, budget) || FollowValue(id, budget - 1);
                present[id] = proven;
                return proven;
            }

            bool FollowValue(int id, int budget)
            {
                if (tupleProjectionSources.Contains(id))
                    return tupleProjectionSources[id].All(producers =>
                        producers.Length != 0 && producers.All(producer => PresentListValue(producer, budget)));
                if (arrayViews.TryGetValue(id, out var window)) return PresentListValue(window.Window.Source, budget);
                var node = N(id);
                if (node.kind == NodeKind.Conditional)
                    return PresentListValue(node.right, budget) && PresentListValue(node.third, budget);
                if (node.kind == NodeKind.Call && calls[id].Count() == 1)
                {
                    var call = calls[id].Single().group;
                    int owner = get_symbol(call.Function.symbol, c).function;
                    return returned.ContainsKey(call.Function.symbol) && returns[owner].Any() &&
                        returns[owner].All(exit => PresentListValue(N(exit).left, budget));
                }
                if (node.kind != NodeKind.Name || declarations[node.symbol].Count() != 1 ||
                    Captured.Contains(node.symbol)) return false;
                var (declaration, binding) = declarations[node.symbol].Single();
                if (binding.Source.kind == NodeKind.Binding && patternBindings.TryGetValue(node.symbol, out var pattern))
                    return Parents.at(declaration) == pattern.Pattern && pattern.Storage == Uint8ArrayStorage &&
                        BindingPrecedes(pattern.Pattern, id, incoming, c) && pattern.Producers.Length != 0 &&
                        pattern.Producers.All(producer => PresentListValue(producer, budget));
                if (!binding.IsParameter)
                {
                    if (binding.IsVar || binding.Source is not { left: not 0 } local) return false;
                    bool initialized = binding.Scope == 0
                        ? local.constant && module.Contains(declaration) && ModuleBindingPrecedes(declaration, id, incoming, c)
                        : BindingPrecedes(declaration, id, incoming, c) &&
                          (local.constant || local.kind == NodeKind.Variable && presentSnapshots.Contains(local.left) && names[node.symbol].All(read =>
                            MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true) ||
                            InDeadBranch(read, byteRecordBranches, c, incoming)));
                    return initialized && PresentListValue(local.left, budget);
                }
                if (optional.ContainsKey(node.symbol) ||
                    !functions.TryGetValue(N(FunctionOwner(declaration)).symbol, out var group)) return false;
                int position = 0;
                for (int parameter = group.Function.children; parameter != 0; parameter = N(parameter).next, position++)
                    if (parameter == declaration)
                        return group.Arguments.All(arguments => PresentListValue(arguments[position], budget));
                return false;
            }
        }
        GuardedRecordArrayTests.UnionWith(recordArrayTests);
        OwnedArrayAssertions.UnionWith(assertions);
        foreach (var (id, comparison) in presenceComparisons) OwnedArrayPresenceComparisons.Add(id, comparison);
        foreach (var (symbol, _) in aliases)
        {
            OwnedArrayConstructorAliases.Add(symbol);
            Captured.Remove(symbol);
        }

        ArrayAllocation? PlanAllocation(Node construct, string storage)
        {
            if (NumericLength(construct, c)) return new(storage);
            if (storage is Uint16ArrayStorage or Int32ArrayStorage && NumericArrayLiteral(construct.children))
                return new(storage);
            if (storage != Uint8ArrayStorage || construct.children == 0 ||
                N(construct.children) is { next: not 0 } or { kind: NodeKind.Spread }) return null;
            if (TryEncodeByteLiteral(construct, c, out string bytes)) return new(storage, Bytes: bytes);
            if (ByteWindowArgument(construct.children, c) is {} copy) return new(storage, Window: copy);
            return new(storage, ArraySource: construct.children);
        }

        bool NumericArrayLiteral(int id)
        {
            if (N(id) is not { kind: NodeKind.Array, next: 0 } literal) return false;
            for (int item = literal.children; item != 0; item = N(item).next)
                if (!scalar_class_literal(item, TypeKind.Number, c)) return false;
            return true;
        }

        void AddAllocation(int id, ArrayAllocation allocation)
        {
            if (allocation.Bytes != null) byteLiterals.Add(id, allocation.Bytes);
            else if (allocation.Window is {} window) byteCopies.Add(id, window);
            else if (allocation.ArraySource != 0) possibleConversions.Add(id, allocation.ArraySource);
            else constructors.Add(id, allocation.Storage);
        }

        string BuiltinStorage(Node target)
        {
            string Direct(Node builtin)
            {
                if (builtin.kind != NodeKind.BuiltinNamespace) return null;
                int name = get_token(builtin.token, c).text;
                if (is_text(name, "Uint8Array", c)) return Uint8ArrayStorage;
                if (is_text(name, "Uint16Array", c)) return Uint16ArrayStorage;
                return is_text(name, "Int32Array", c) ? Int32ArrayStorage : null;
            }
            if (Direct(target) is { } direct) return direct;
            if (target.kind != NodeKind.Name || target.symbol == 0 || declarations[target.symbol].Count() != 1)
                return null;
            var (declaration, binding) = declarations[target.symbol].Single();
            if (!module.Contains(declaration) || binding.Scope != 0 || binding.IsVar || binding.IsParameter ||
                !binding.Source.constant || binding.Source.kind != NodeKind.Variable || binding.Source.left == 0 ||
                N(binding.Source.left).kind != NodeKind.BuiltinNamespace)
                return null;
            return Direct(N(binding.Source.left));
        }

        static bool PlainConstruction(Node node) =>
            node is { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0 };

        bool Queue(int id, string storage)
        {
            if (!values.TryAdd(id, storage)) return values[id] == storage;
            pending.Enqueue(id);
            return true;
        }

        void LinkArrayValue(string storage, int source, int destination)
        {
            if (ViewStorageForArray(storage) == null) return;
            if (!viewSuccessors.TryGetValue(source, out var links)) viewSuccessors.Add(source, links = []);
            links.Add(destination);
        }

        bool Require(int id, string storage) => required.TryAdd(id, storage) || required[id] == storage;

        bool SeedHintedOptionalArrayParameters()
        {
            foreach (var group in functions.Values)
            {
                int position = 0;
                for (int id = group.Function.children; id != 0; id = N(id).next, position++)
                {
                    var parameter = N(id);
                    bool capturedByDirectLocalArrow = Captured.Contains(parameter.symbol) &&
                        CanBorrowCapturedReference(parameter.symbol);
                    if (!c.ArrayParameterHints.TryGetValue(id, out var family) || optional.ContainsKey(parameter.symbol) ||
                        !CanUseOptionalArray(parameter) ||
                        !capturedByDirectLocalArrow &&
                        !group.Arguments.Any(arguments => OptionalRecordProjectionField(arguments[position]) != 0) &&
                        !OmittedArrayPropertyUses(group, position, parameter.symbol)) continue;
                    string storage = OwnedArrayStorage(family);
                    if (!BindParameter(group, position, parameter, storage)) return false;
                }
            }
            return true;
        }

        bool OmittedArrayPropertyUses(MlirPlainClasses.RootCallSites group, int position, int symbol)
        {
            if (Captured.Contains(symbol) || !group.Arguments.All(arguments =>
                IsMissingOwnedArrayArgument(arguments[position], c))) return false;
            bool propertyRead = false;
            foreach (int reference in names[symbol])
            {
                if (incoming[reference] != 1) return false;
                if (GuardedArrayReadReceiver(reference) != 0)
                {
                    propertyRead = true;
                    continue;
                }
                var use = N(Parents.at(reference));
                if (use.left != reference || !IsNegation(use) && use.kind is not (NodeKind.If or NodeKind.Conditional))
                    return false;
            }
            return propertyRead;
        }

        // Null means the remaining inputs need a different proof.
        bool? QueueRequiredInput()
        {
            foreach (var (reference, storage) in required)
            {
                if (values.ContainsKey(reference)) continue;
                if (storage == Uint8ArrayStorage && QueueRequiredByteListField(reference)) return true;
                if (PlainProperty(reference) && calls[Parents.at(reference)].Any(site =>
                    site.group.Arguments[site.index].Contains(reference)) &&
                    QueueGuardedRecordField(reference, reference, storage)) return true;
                if (PlainProperty(reference) && QueueRequiredReturnedRecordProperty(reference, storage)) return true;
                if (storage == Uint8ArrayStorage && N(reference).kind is NodeKind.Property or NodeKind.Assert &&
                    TryFindByteSetUse(reference, incoming, c, out int set, out _) &&
                    byteSets.TryGetValue(set, out var transfer) && transfer.Window.Source == reference &&
                    QueueRequiredGuardedField(reference, reference, storage)) return true;
                if (N(reference) is not { kind: NodeKind.Name } name ||
                    patternBindings.ContainsKey(name.symbol) || bindings.ContainsKey(name.symbol) ||
                    TypedArrayBindings.ContainsKey(name.symbol) || declarations[name.symbol].Count() != 1) continue;
                var (declaration, binding) = declarations[name.symbol].Single();
                if (binding.IsParameter && !binding.Source.constant && OrdinaryForwardingParameter(binding.Source) &&
                    c.ArrayParameterHints.TryGetValue(declaration, out var family) && OwnedArrayStorage(family) == storage &&
                    functions.ContainsKey(N(FunctionOwner(declaration)).symbol))
                    return BindParameterInFunction(name.symbol, storage);
                if (QueueGuardedRecordWindow(declaration, binding, storage)) return true;
                int pattern = Parents.at(declaration);
                var destructure = N(pattern);
                int key = MlirPlainClasses.RecordPatternKey(binding.Source, c);
                if (key == 0 || binding.IsVar || binding.IsParameter || incoming[declaration] != 1 || incoming[pattern] != 1 ||
                    !MlirPlainClasses.CanDestructureRecord(pattern, destructure.left, destructure, c, this) ||
                    incoming[destructure.left] != 1 || calls[destructure.left].Count() != 1) continue;
                var site = calls[destructure.left].Single();
                if (!MlirPlainClasses.AlwaysReturnsOrThrows(site.group.Function.left, c)) continue;

                int owner = get_symbol(site.group.Function.symbol, c).function;
                var producers = returns[owner].Select(statement => RecordArrayProducer(statement, owner, key)).ToArray();
                if (producers.Length == 0 || producers.Any(id => values.GetValueOrDefault(id) != storage) ||
                    names[name.symbol].Any(read => values.TryGetValue(read, out string found) && found != storage)) continue;

                patternBindings.Add(name.symbol, (pattern, storage, producers));
                foreach (int read in names[name.symbol]) Queue(read, storage);
                return true;
            }
            return null;
        }

        bool QueueRequiredByteListField(int read)
        {
            if (!PlainProperty(read) || incoming[read] != 1 || recordFields.ContainsKey(read)) return false;
            int receiver = N(read).left;
            var name = N(receiver);
            if (incoming[receiver] != 1 || name.kind != NodeKind.Name || Captured.Contains(name.symbol) ||
                declarations[name.symbol].Count() != 1) return false;
            var (declaration, binding) = declarations[name.symbol].Single();
            if (binding is not { Scope: > 0, IsParameter: false, IsVar: false, Source:
                { kind: NodeKind.Variable, constant: true, left: not 0 } local } ||
                !BindingPrecedes(declaration, read, incoming, c)) return false;
            var index = N(local.left);
            var source = N(index.left);
            if (index is not { kind: NodeKind.Index, right: not 0 } || incoming[local.left] != 1 ||
                source.kind != NodeKind.Name || declarations[source.symbol].Count() != 1) return false;
            var (listDeclaration, list) = declarations[source.symbol].Single();
            if (list.Scope <= 0 || FunctionOwner(listDeclaration) != FunctionOwner(declaration) ||
                Captured.Contains(source.symbol) || list.IsParameter || list.IsVar ||
                list.Source is not { kind: NodeKind.Variable, constant: true, left: not 0 } sourceList ||
                N(sourceList.left).kind != NodeKind.Array || !BindingPrecedes(listDeclaration, local.left, incoming, c)) return false;
            requiredByteListFields.Add(read, local.left);
            recordFields.Add(read, Uint8ArrayStorage);
            return Queue(read, Uint8ArrayStorage);
        }

        bool PlanTupleElement(int element)
        {
            tupleColumns ??= FindOwnedTupleColumns(c, names, functionValues, returns, declarations, incoming);
            return tupleColumns.ContainsKey(element) && tupleElements.Add(element);
        }

        bool PlanByteRecordWrite(int assignment, string storage)
        {
            return storage == Uint8ArrayStorage && ByteRecordCandidates().ByWrite.TryGetValue(assignment, out var record) &&
                ActivateByteRecord(record);
        }

        ByteRecordPlans ByteRecordCandidates() => byteRecordPlans ??=
            FindByteRecords(c, names, functionValues, returns, declarations, module, incoming,
                value => PresentByteValue(value, budget: 16));

        bool ActivateByteRecord(ByteRecordPlan record)
        {
            if (activeByteRecords.Contains(record)) return true;
            if (record.Writes.Values.Any(value => required.TryGetValue(value, out string expected) && expected != Uint8ArrayStorage) ||
                record.Reads.Any(values.ContainsKey)) return false;
            activeByteRecords.Add(record);
            foreach (var (branch, outcome) in record.Branches) byteRecordBranches.TryAdd(branch, outcome);
            byteRecordSnapshotReads.UnionWith(record.SnapshotReads);
            foreach (int value in record.Writes.Values) Require(value, Uint8ArrayStorage);
            foreach (int read in record.Reads)
            {
                byteRecordReads.Add(read);
                Queue(read, Uint8ArrayStorage);
            }
            return true;
        }

        bool PresentByteValue(int id, int budget)
        {
            if (id == 0 || budget == 0 || incoming[id] != 1) return false;
            if (constructors.GetValueOrDefault(id) == Uint8ArrayStorage || byteLiterals.ContainsKey(id)) return true;
            var value = N(id);
            if (value.kind == NodeKind.Name && !Captured.Contains(value.symbol) &&
                declarations[value.symbol].Count() == 1)
            {
                var (declaration, binding) = declarations[value.symbol].Single();
                return !binding.IsParameter && !binding.IsVar &&
                    binding.Source is { kind: NodeKind.Variable, constant: true, left: not 0 } local &&
                    (BindingPrecedes(declaration, id, incoming, c) ||
                        binding.Scope == 0 && module.Contains(declaration) && ModuleBindingPrecedes(declaration, id, incoming, c)) &&
                    PresentByteValue(local.left, budget - 1);
            }
            return windowCalls.TryGetValue(id, out var window) && ExactByteWindow(window, incoming, c) &&
                PresentByteValue(window.Source, budget - 1);
        }

        bool QueueTupleBindings()
        {
            foreach (int element in tupleElements)
            {
                var column = tupleColumns[element];
                string storage = values[element];
                if (queuedTupleColumns.Contains(column) || column.Producers.Any(id => values.GetValueOrDefault(id) != storage))
                    continue;
                if (column.Bindings.Any(binding => patternBindings.ContainsKey(binding.Symbol) || bindings.ContainsKey(binding.Symbol) ||
                    names[binding.Symbol].Any(read => values.TryGetValue(read, out string known) && known != storage ||
                        required.TryGetValue(read, out string expected) && expected != storage))) continue;
                if (column.Reads.Any(read => values.TryGetValue(read, out string known) && known != storage ||
                    required.TryGetValue(read, out string expected) && expected != storage)) continue;
                queuedTupleColumns.Add(column);
                foreach (int read in column.Reads)
                {
                    Queue(read, storage);
                    foreach (int producer in column.Producers) LinkArrayValue(storage, producer, read);
                }
                foreach (var (pattern, symbol) in column.Bindings)
                {
                    patternBindings.Add(symbol, (pattern, storage, column.Producers));
                    foreach (int read in names[symbol])
                    {
                        Queue(read, storage);
                        if (column.AllowsViews)
                            foreach (int producer in column.Producers) LinkArrayValue(storage, producer, read);
                    }
                }
                return true;
            }
            return false;
        }

        bool QueueGuardedRecordWindow(int declaration, MlirLexicalBinding binding, string storage)
        {
            if (ViewStorageForArray(storage) is not {} view || incoming[declaration] != 1 ||
                binding is not { Scope: > 0, IsVar: false, IsParameter: false, Source:
                    { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } } ||
                Captured.Contains(binding.Source.symbol)) return false;

            int initializer = binding.Source.left;
            if (windowCalls.TryGetValue(initializer, out var window))
                return ExactByteWindow(window, incoming, c) && QueueRequiredGuardedField(window.Source, declaration, storage);

            var guard = N(initializer);
            if (incoming[initializer] != 1 ||
                guard is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                !is_text(get_token(guard.token, c).text, "&&", c) ||
                !windowCalls.TryGetValue(guard.right, out window) || !ExactByteWindow(window, incoming, c) ||
                !QueueRequiredGuardedField(window.Source, declaration, storage, guard.left)) return false;

            guardedInitializers.Add(initializer, view);
            return true;
        }

        bool QueueRequiredGuardedField(int source, int start, string storage, int condition = 0)
        {
            if (incoming[source] == 1 && N(source) is
                { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } assertion &&
                is_text(get_token(assertion.token, c).text, "non-null assertion", c))
                source = assertion.left;
            return PlainProperty(source) && !values.ContainsKey(source) && QueueGuardedRecordField(source, start, storage, condition);
        }

        bool QueueGuardedRecordField(int fieldId, int start, string storage, int condition = 0)
        {
            var field = N(fieldId);
            int receiverId = MlirPlainClasses.RecordReceiverNameNode(field.left, incoming, c);
            if (receiverId == 0)
                return condition == 0 && QueueImmediateClassRecordField(fieldId, start, storage);
            var receiver = N(receiverId);
            if (Captured.Contains(receiver.symbol) ||
                declarations[receiver.symbol].Count() != 1 || names[receiver.symbol].Any(read =>
                    !MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true))) return false;
            if (condition != 0) return UseGuard(condition);
            for (int child = start, parent = Parents.at(child); parent != 0; child = parent, parent = Parents.at(child))
            {
                var branch = N(parent);
                if (incoming[child] != 1 || branch.kind == NodeKind.Function) return false;
                if (branch.kind == NodeKind.If && branch.right == child && UseGuard(branch.left)) return true;
            }
            return false;

            bool UseGuard(int expression)
            {
                int testId = PlainProperty(expression) ? expression : OptionalRecordProjectionField(expression);
                if (testId == 0 || incoming[testId] != 1) return false;
                var test = N(testId);
                int testReceiver = MlirPlainClasses.RecordReceiverNameNode(test.left, incoming, c);
                if (test.name != field.name || testReceiver == 0 || N(testReceiver).symbol != receiver.symbol) return false;

                if (!RegisterGuardedField(testId, fieldId, storage)) return false;
                recordArrayTests.Add(testId);
                var key = (receiver.symbol, field.name);
                if (!guardedRecordFields.TryGetValue(key, out var uses)) guardedRecordFields.Add(key, uses = []);
                uses.Add(testId);
                uses.Add(fieldId);
                return Queue(fieldId, storage);
            }
        }

        bool QueueImmediateClassRecordField(int fieldId, int declaration, string storage)
        {
            int block = Parents.at(declaration);
            int branch = Parents.at(block);
            var test = N(branch);
            if (incoming[block] != 1 || incoming[branch] != 1 ||
                N(block) is not { kind: NodeKind.Block } body || body.children != declaration ||
                test.kind != NodeKind.If || test.right != block || !PlainProperty(test.left) ||
                !PlainClasses.PayloadArrayAccesses.TryGetValue(fieldId, out var field) || field.Storage != storage ||
                !ReferenceEquals(field, PlainClasses.PayloadArrayAccesses.GetValueOrDefault(test.left)))
                return false;

            int owner = N(fieldId).left;
            int testedOwner = N(test.left).left;
            if (!PlainProperty(owner) || !PlainProperty(testedOwner) ||
                !PlainClasses.Reads.TryGetValue(owner, out var slot) || slot.Nested == null ||
                !ReferenceEquals(slot, PlainClasses.Reads.GetValueOrDefault(testedOwner))) return false;

            var receiver = N(N(owner).left);
            var testedReceiver = N(N(testedOwner).left);
            if (receiver is not { kind: NodeKind.ResolveThis, constant: false, left: not 0 } ||
                testedReceiver is not { kind: NodeKind.ResolveThis, constant: false, left: not 0 } ||
                N(receiver.left) is not { kind: NodeKind.Name, symbol: not 0 } name ||
                N(testedReceiver.left) is not { kind: NodeKind.Name } testedName || name.symbol != testedName.symbol)
                return false;

            // The direct field loads occur before the first initializer can run
            // any code, so writes elsewhere cannot invalidate this guard.
            return RegisterGuardedField(test.left, fieldId, storage) && Queue(fieldId, storage);
        }

        bool RegisterGuardedField(int test, int read, string storage)
        {
            if (recordFields.TryGetValue(test, out string existing) && existing != storage ||
                recordFields.TryGetValue(read, out existing) && existing != storage) return false;
            recordFields.TryAdd(test, storage);
            recordFields.TryAdd(read, storage);
            return true;
        }

        HashSet<int> LinkGuardedRecordFields()
        {
            var linked = new HashSet<int>();
            foreach (var (key, uses) in guardedRecordFields)
            {
                var (declaration, binding) = declarations[key.Receiver].Single();
                if (!binding.IsParameter || !functions.TryGetValue(N(FunctionOwner(declaration)).symbol, out var group))
                    continue;
                var parameters = MlirPlainClasses.CallbackNodes(c, group.Function.children).ToArray();
                int position = Array.FindIndex(parameters, parameter => N(parameter).symbol == key.Receiver);
                if (position < 0) continue;
                int slot = uses.First();
                string storage = recordFields[slot];
                if (uses.Any(read => recordFields[read] != storage)) continue;
                var producers = new HashSet<int>();
                var checkedInputs = new HashSet<int>();
                if (!group.Arguments.All(site => FieldInputs(site[position], key.Name, producers, checkedInputs, 64))) continue;

                // Connect producers to one representative, so a view reaching that
                // slot also reaches every guarded read of the same parameter field.
                foreach (int source in producers) LinkArrayValue(storage, source, slot);
                foreach (int read in uses)
                    if (read != slot) LinkArrayValue(storage, slot, read);
                linked.UnionWith(uses);
            }
            return linked;
        }

        bool FieldInputs(int id, int fieldName, HashSet<int> producers, HashSet<int> checkedInputs, int remaining)
        {
            if (IsMissingOwnedArrayArgument(id, c)) return true;
            if (remaining <= 0 || incoming[id] != 1) return false;
            if (!checkedInputs.Add(id)) return true;
            var value = N(id);
            if (value is { kind: NodeKind.Name } && declarations[value.symbol].Count() == 1)
            {
                var (_, binding) = declarations[value.symbol].Single();
                return binding is { IsVar: false, IsParameter: false, Source: { constant: true, left: not 0 } source } &&
                    FieldInputs(source.left, fieldName, producers, checkedInputs, remaining - 1);
            }
            if (value is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 })
                return FieldInputs(value.right, fieldName, producers, checkedInputs, remaining - 1) &&
                    FieldInputs(value.third, fieldName, producers, checkedInputs, remaining - 1);
            if (value is not { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false }) return false;
            int sourceId = 0;
            for (int child = value.children; child != 0; child = N(child).next)
            {
                var field = N(child);
                if (field is not { kind: NodeKind.Property, left: not 0, name: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false }) return false;
                if (field.name != fieldName) continue;
                if (sourceId != 0) return false;
                sourceId = field.left;
            }
            if (sourceId != 0 && !IsMissingOwnedArrayValue(sourceId, c)) producers.Add(sourceId);
            return true;
        }

        int RecordArrayProducer(int statement, int owner, int key)
        {
            int result = N(statement).left;
            if (incoming[statement] != 1 || result == 0 || incoming[result] != 1) return 0;
            for (int parent = Parents.at(statement); parent != owner; parent = Parents.at(parent))
                if (parent == 0 || N(parent).kind == NodeKind.Try) return 0;
            if (N(result) is not { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false } record) return 0;
            int producer = 0;
            for (int child = record.children; child != 0; child = N(child).next)
            {
                var field = N(child);
                if (field is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false }) return 0;
                if (field.name != key) continue;
                if (producer != 0 || incoming[field.left] != 1) return 0;
                producer = field.left;
            }
            return producer;
        }

        bool QueueRequiredReturnedRecordProperty(int read, string storage)
        {
            if (N(read) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0,
                children: 0 } property || incoming[read] != 1 || recordFields.ContainsKey(read) ||
                N(property.left) is not { kind: NodeKind.Name, symbol: not 0 } receiver ||
                !Bindings.TryGetValue(receiver.symbol, out var binding) || binding.IsVar || binding.IsParameter ||
                !binding.Storage.constant || binding.Source is not
                    { kind: NodeKind.Variable or NodeKind.Binding, left: not 0, right: 0, third: 0, fourth: 0 } declaration ||
                binding.Scope > 0 && Captured.Contains(receiver.symbol) ||
                declarations[receiver.symbol].Count() != 1 || N(declaration.left) is not
                    { kind: NodeKind.Call, left: not 0 } factoryCall || calls[declaration.left].Count() != 1)
                return false;

            // The record local itself must not escape or be written. Each use
            // must be a property read so this layout proof covers the whole
            // record value, not just the selected byte field.
            foreach (int use in names[receiver.symbol])
            {
                var parent = N(Parents.at(use));
                if (parent is not { kind: NodeKind.Property, left: not 0 } ||
                    !MlirPlainClasses.ReadOnlyUse(use, c, Parents)) return false;
            }

            var site = calls[declaration.left].Single();
            if (!MlirPlainClasses.AlwaysReturnsOrThrows(site.group.Function.left, c)) return false;
            int owner = get_symbol(site.group.Function.symbol, c).function;
            int[] producers = returns[owner].Select(statement => RecordArrayProducer(statement, owner, property.name)).ToArray();
            if (producers.Length == 0 || producers.Any(id => id == 0 || values.GetValueOrDefault(id) != storage)) return false;

            recordFields.Add(read, storage);
            returnedRecordArrayProducers.Add(read, producers);
            foreach (int producer in producers) LinkArrayValue(storage, producer, read);
            return Queue(read, storage);
        }

        bool IsArrayFallback(Node node) =>
            node is { left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
            (node.kind == NodeKind.Nullish ||
             node.kind == NodeKind.Binary && is_text(get_token(node.token, c).text, "||", c));

        bool IsGuardedArrayInitializer(int id, Node node)
        {
            if (guardedInitializers.ContainsKey(id)) return true;
            return incoming[id] == 1 && node is
                { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(node.token, c).text, "&&", c) &&
                Declarations.TryGetValue(Parents.at(id), out var binding) &&
                binding is { Scope: > 0, IsVar: false, IsParameter: false, Source:
                    { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } } &&
                binding.Source.left == id && !Captured.Contains(binding.Source.symbol);
        }

        bool PlainProperty(int id) => incoming[id] == 1 && N(id) is
            { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 };

        bool CanUseOptionalArray(Node parameter) =>
            parameter.constant && OrdinaryForwardingParameter(parameter) &&
            (!Captured.Contains(parameter.symbol) || CanBorrowCapturedReference(parameter.symbol)) &&
            names.Contains(parameter.symbol) && names[parameter.symbol].All(ReadsInBody);

        bool CanUseArrayDefault(Node parameter) =>
            parameter is { left: not 0, constant: true } && OrdinaryForwardingParameter(parameter with { left = 0 }) &&
            !Captured.Contains(parameter.symbol) && names[parameter.symbol].All(ReadsInBody);

        IEnumerable<MlirPlainClasses.RootCallSites> ClosedMethodCallSites()
        {
            foreach (var group in PlainClasses.Calls.Where(call => PlainClasses.ClosureMethods.ContainsKey(call.Value) ||
                    PlainClasses.Methods.Contains(call.Value))
                .Concat(PlainClasses.StaticCallTargets())
                .ToLookup(call => call.Value, call => call.Key))
            {
                var method = N(get_symbol(group.Key, c).function);
                if (PlainClasses.Methods.Contains(group.Key) && method.fourth != 0)
                    method = method with { children = N(method.fourth).next };
                var parameters = MlirPlainClasses.CallbackNodes(c, method.children).Select(N).ToArray();
                if (parameters.Length == 0 || !parameters.All(OrdinaryForwardingParameter)) continue;
                var sites = group.ToArray();
                var arguments = sites.Select(site => MlirPlainClasses.CallbackNodes(c, N(site).children).ToArray()).ToArray();
                bool allowSurplus = sites.All(PlainClasses.ClassMethodCalls.Contains) &&
                    MlirPlainClasses.CanDiscardSurplusMethodArguments(method, c);
                if (arguments.Any(actuals => !MlirPlainClasses.MethodArgumentsFit(parameters, actuals.Length, c,
                        allowSurplus: allowSurplus))) continue;
                for (int i = 0; i < arguments.Length; i++)
                    if (arguments[i].Length != parameters.Length)
                        Array.Resize(ref arguments[i], parameters.Length);
                yield return new(method, sites, arguments);
            }
        }

        IEnumerable<MlirPlainClasses.RootCallSites> ArrayCallbackSites()
        {
            var targets = PlainClasses.ArrayCallbackCalls.SelectMany(entry =>
                entry.Value.Select(target => (Call: entry.Key, Target: target))).ToLookup(site => site.Target.symbol);
            foreach (var group in targets)
            {
                var sites = group.Select(site => site.Call).ToArray();
                var arguments = sites.Select(call => MlirPlainClasses.CallbackNodes(c, N(call).children).ToArray()).ToArray();
                yield return new(group.First().Target, sites, arguments);
            }
        }

        bool ReadsInBody(int read)
        {
            for (int id = read; id != 0; id = Parents.at(id))
            {
                if (Declarations.TryGetValue(id, out var declaration) && declaration.IsParameter) return false;
                if (N(id).kind == NodeKind.Function) return true;
            }
            return false;
        }

        bool BindParameterInFunction(int symbol, string storage)
        {
            if (declarations[symbol].Count() != 1 ||
                !functions.TryGetValue(N(FunctionOwner(declarations[symbol].Single().Key)).symbol, out var group)) return false;
            int position = 0;
            for (int parameter = group.Function.children; parameter != 0; parameter = N(parameter).next, position++)
                if (N(parameter).symbol == symbol) return BindParameter(group, position, N(parameter), storage);
            return false;
        }

        bool BindParameter(MlirPlainClasses.RootCallSites group, int position, Node parameter, string storage)
        {
            bool hasArrayDefault = CanUseArrayDefault(parameter);
            bool mayBeMissing = hasArrayDefault || CanUseOptionalArray(parameter);
            if (mayBeMissing)
            {
                if (!optional.TryAdd(parameter.symbol, storage)) return optional[parameter.symbol] == storage;
                foreach (var arguments in group.Arguments)
                {
                    int argument = arguments[position];
                    if (!MissingArrayArgument(argument) && !PlanOptionalRecordProjection(argument, storage) &&
                        !Require(argument, storage)) return false;
                }
                if (hasArrayDefault)
                {
                    if (!Require(parameter.left, storage) || !Bind(parameter.symbol, storage)) return false;
                }
                else
                {
                    if (TypedArrayBindings.ContainsKey(parameter.symbol) || !bindings.TryAdd(parameter.symbol, storage)) return false;
                    int slot = declarations[parameter.symbol].Single().Key;
                    foreach (int read in names[parameter.symbol]) LinkArrayValue(storage, slot, read);
                    bool presentOnEntry = group.Arguments.All(arguments =>
                        !MissingArrayArgument(arguments[position]) && !projections.ContainsKey(arguments[position]));
                    if (!ProveOptionalArrayUses(get_symbol(group.Function.symbol, c).function, group.Function.left,
                        parameter.symbol, storage, presentOnEntry,
                        group.Arguments.All(arguments => !projections.ContainsKey(arguments[position])))) return false;
                }
                return true;
            }
            return Bind(parameter.symbol, storage) && group.Arguments.All(arguments => Require(arguments[position], storage));

            bool MissingArrayArgument(int id) => IsMissingOwnedArrayArgument(id, c) || AbsentOptionReads.Contains(id);
        }

        int OptionalRecordProjectionField(int id)
        {
            if (id == 0) return 0;
            var node = N(id);
            if (incoming[id] != 1 || node is not
                { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                !is_text(get_token(node.token, c).text, "&&", c)) return 0;
            var record = N(node.left);
            var member = N(node.right);
            int receiver = MlirPlainClasses.RecordReceiverNameNode(member.left, incoming, c);
            if (record.kind != NodeKind.Name || !PlainProperty(node.right) || incoming[node.left] != 1 ||
                receiver == 0 || N(receiver).symbol != record.symbol || declarations[record.symbol].Count() != 1 ||
                declarations[record.symbol].Single().Value is not { IsParameter: true } binding ||
                !MlirPlainClasses.OptionalRecordCandidate(binding.Source, c)) return 0;
            return node.right;
        }

        bool PlanOptionalRecordProjection(int id, string storage)
        {
            if (AbsentOptionReads.Contains(id)) return false;
            int field = OptionalRecordProjectionField(id);
            if (field == 0) return false;
            if (projections.TryGetValue(id, out string existing)) return existing == storage;
            if (!recordFields.TryAdd(field, storage)) return false;
            projections.Add(id, storage);
            return true;
        }

        bool BindArrayPresenceParameters()
        {
            if (projections.Count == 0) return true;
            // A presence-only parameter cannot discover array storage from
            // its body. Reuse a layout the main worklist already proved.
            var fields = new Dictionary<(int Receiver, int Name), string>();
            foreach (var (projection, storage) in projections)
            {
                var field = FieldKey(N(projection).right);
                if (!fields.TryAdd(field, storage) && fields[field] != storage) fields[field] = null;
            }
            foreach (var group in functions.Values)
            {
                int position = 0;
                for (int id = group.Function.children; id != 0; id = N(id).next, position++)
                {
                    var parameter = N(id);
                    if (optional.ContainsKey(parameter.symbol) || bindings.ContainsKey(parameter.symbol) ||
                        TypedArrayBindings.ContainsKey(parameter.symbol) || Captured.Contains(parameter.symbol) ||
                        !CanUseOptionalArray(parameter) || !names[parameter.symbol].All(PresenceTest)) continue;

                    string storage = null;
                    foreach (var arguments in group.Arguments)
                    {
                        int argument = arguments[position];
                        if (IsMissingOwnedArrayArgument(argument, c)) continue;
                        int field = OptionalRecordProjectionField(argument);
                        var incomingStorage = field == 0 ? null : fields.GetValueOrDefault(FieldKey(field));
                        if (incomingStorage == null || (storage != null && storage != incomingStorage))
                        {
                            storage = null;
                            break;
                        }
                        storage = incomingStorage;
                    }
                    if (storage != null && !BindParameter(group, position, parameter, storage)) return false;
                }
            }
            return true;

            (int Receiver, int Name) FieldKey(int id) =>
                (N(MlirPlainClasses.RecordReceiverNameNode(N(id).left, incoming, c)).symbol, N(id).name);

            bool PresenceTest(int reference)
            {
                var use = N(Parents.at(reference));
                return incoming[reference] == 1 && use.left == reference &&
                    (IsNegation(use) || use.kind is NodeKind.If or NodeKind.Conditional);
            }
        }

        bool ProveOptionalArrayUses(int owner, int body, int symbol, string storage, bool presentOnEntry, bool allowOptionalLength)
        {
            var reads = new HashSet<int>();
            var writes = new HashSet<int>();
            allowOptionalLength &= !Captured.Contains(symbol);
            if (CanBorrowCapturedReference(symbol))
                foreach (int call in ArrayCaptureCallSites(symbol))
                    if (!LocalArrayCaptureEnsuresPresent(call, symbol, storage)) reads.Add(call);
                    else writes.Add(call);
            foreach (int reference in names[symbol])
            {
                if (incoming[reference] != 1) return false;
                int parent = Parents.at(reference);
                var use = N(parent);
                if (use.left == reference && PlainAssignment(use, c))
                {
                    if (!Require(use.right, storage)) return false;
                    if (FunctionOwner(reference) == owner) writes.Add(parent);
                }
                else if (use.left == reference && IsArrayFallback(use))
                {
                    fallbacks.Add(parent);
                    if (!Require(use.right, storage) || !Queue(parent, storage)) return false;
                    LinkArrayValue(storage, declarations[symbol].Single().Key, parent);
                }
                else if (incoming[parent] == 1 && PresenceComparison(use) is {} comparison && comparison.Operand == reference)
                    presenceComparisons.TryAdd(parent, comparison);
                else if (use.left == reference && OptionalLength(parent))
                    optionalLengths.Add(parent);
                else if (use.children == reference &&
                    (IsArrayBufferViewTest(use, c) || MlirPlainClasses.IsCertifiedArrayTest(use, c)))
                {
                    if (!Queue(reference, storage)) return false;
                }
                else if (use.left != reference || !IsNegation(use) &&
                    use.kind is not (NodeKind.If or NodeKind.Conditional))
                {
                    if (!Queue(reference, storage)) return false;
                    if (FunctionOwner(reference) == owner) reads.Add(reference);
                }
            }

            return ReadsHaveValue(0, presentOnEntry, reads, writes, c, incoming, parameterBody: body,
                presenceOnTrue: condition => PresenceOnTrue(condition, condition),
                guardRead: Captured.Contains(symbol) ? null : CheckOptionalRead);

            bool LocalArrayCaptureEnsuresPresent(int call, int capturedSymbol, string arrayStorage)
            {
                var arrow = localArrowCandidates.Values.SingleOrDefault(candidate =>
                    candidate.Sites.Calls.Contains(call) && candidate.Captures.Any(capture => capture.symbol == capturedSymbol));
                if (arrow == null || arrow.Sites.Function.right != 0 || arrow.Sites.Function.internal_continuation) return false;
                int function = get_symbol(arrow.Sites.Function.symbol, c).function;
                if (function == 0 || N(function) is not { kind: NodeKind.Function, left: not 0 } declaration) return false;

                var arrowReads = new HashSet<int>();
                var arrowWrites = new HashSet<int>();
                foreach (int reference in names[capturedSymbol])
                {
                    if (FunctionOwner(reference) != function) continue;
                    int parent = Parents.at(reference);
                    var use = N(parent);
                    if (use.left == reference && PlainAssignment(use, c))
                    {
                        int source = use.right;
                        if (IsMissingOwnedArrayValue(source, c) || !Require(source, arrayStorage) ||
                            !ProvenPresentArraySource(source, capturedSymbol, arrayStorage, [])) return false;
                        arrowWrites.Add(parent);
                    }
                    else if (incoming[parent] == 1 && PresenceComparison(use) is { } comparison &&
                        comparison.Operand == reference)
                        presenceComparisons.TryAdd(parent, comparison);
                    else if (use.left == reference && OptionalLength(parent))
                        optionalLengths.Add(parent);
                    else if (use.left == reference &&
                        (IsNegation(use) || use.kind is NodeKind.If or NodeKind.Conditional))
                    {
                        // The test itself is safe while the array is absent.
                    }
                    else
                    {
                        if (!Queue(reference, arrayStorage)) return false;
                        arrowReads.Add(reference);
                    }
                }

                return ReadsHaveValue(0, false, arrowReads, arrowWrites, c, incoming,
                    parameterBody: declaration.left, presenceOnTrue: condition => PresenceOnTrue(condition, condition),
                    requiredOnExit: true);
            }

            bool ProvenPresentArraySource(int source, int capturedSymbol, string arrayStorage, HashSet<int> visited)
            {
                if (source == 0 || !visited.Add(source) || IsMissingOwnedArrayValue(source, c)) return false;
                if (constructors.GetValueOrDefault(source) == arrayStorage || byteLiterals.ContainsKey(source)) return true;
                if (N(source) is not { kind: NodeKind.Name, symbol: not 0 } name || name.symbol == capturedSymbol ||
                    declarations[name.symbol].Count() != 1) return false;
                var (_, binding) = declarations[name.symbol].Single();
                return !binding.IsParameter && !binding.IsVar && binding.Storage.constant &&
                    binding.Source is { kind: NodeKind.Variable or NodeKind.Binding, left: not 0,
                        right: 0, third: 0, fourth: 0 } &&
                    ProvenPresentArraySource(binding.Source.left, capturedSymbol, arrayStorage, visited);
            }

            bool CheckOptionalRead(int reference)
            {
                if (!GuardArrayRead(reference, storage)) return false;
                optionalParametersWithCheckedReads.Add(symbol);
                return true;
            }

            bool? PresenceOnTrue(int id, int test, bool allowSnapshot = true)
            {
                var node = N(id);
                if (IsNegation(node)) return !PresenceOnTrue(node.left, test, allowSnapshot);
                if (id != 0 && incoming[id] == 1 && PresenceComparison(node) is {} comparison) return comparison.PresentOnTrue;
                if (id != 0 && incoming[id] == 1 && IsArrayBufferViewTest(node, c) && ArrayName(node.children)) return true;
                if (OptionalLength(id)) return true;
                if (node.kind != NodeKind.Name) return null;
                if (node.symbol == symbol) return true;
                if (!allowSnapshot || declarations[node.symbol].Count() != 1 || Captured.Contains(node.symbol)) return null;
                var (declarationId, declaration) = declarations[node.symbol].Single();
                if (declaration.IsParameter || declaration.IsVar ||
                    declaration.Source is not { kind: NodeKind.Variable, constant: true, left: not 0 } snapshot ||
                    !EarlierStatement(declarationId, test)) return null;
                var initializer = N(snapshot.left);
                if (!IsNegation(initializer) && PresenceComparison(initializer) == null && !OptionalLength(snapshot.left))
                    return null;

                // Every write stores a proven non-null array. A snapshot that
                // saw a present array therefore still proves presence.
                return PresenceOnTrue(snapshot.left, test, allowSnapshot: false);
            }

            (int Operand, bool PresentOnTrue)? PresenceComparison(Node comparison)
            {
                if (comparison is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 })
                    return null;
                int token = get_token(comparison.token, c).text;
                bool present = is_text(token, "!==", c);
                if (!present && !is_text(token, "===", c)) return null;
                if (ArrayName(comparison.left) && IsMissingOwnedArrayArgument(comparison.right, c))
                    return (comparison.left, present);
                if (ArrayName(comparison.right) && IsMissingOwnedArrayArgument(comparison.left, c))
                    return (comparison.right, present);
                return null;
            }

            bool ArrayName(int id) => N(id) is { kind: NodeKind.Name } name && name.symbol == symbol;

            bool OptionalLength(int id)
            {
                if (!allowOptionalLength || incoming[id] != 1 ||
                    N(id) is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } expression ||
                    !is_text(get_token(expression.token, c).text, "&&", c) || !ArrayName(expression.left) ||
                    incoming[expression.left] != 1 || incoming[expression.right] != 1 ||
                    N(expression.right) is not { kind: NodeKind.Property, left: not 0, right: 0,
                        third: 0, fourth: 0, children: 0 } length) return false;
                return incoming[length.left] == 1 && ArrayName(length.left) && is_text(length.name, "length", c);
            }

            bool EarlierStatement(int declaration, int test)
            {
                int block = Parents.at(declaration);
                while (N(block) is { kind: NodeKind.Block, name: 0 })
                {
                    declaration = block;
                    block = Parents.at(block);
                }
                if (N(block).kind != NodeKind.Block) return false;
                while (test != 0 && Parents.at(test) != block) test = Parents.at(test);
                for (int later = N(declaration).next; later != 0; later = N(later).next)
                    if (later == test) return true;
                return false;
            }
        }

        bool IsNegation(Node node) => node.kind == NodeKind.Unary &&
            is_text(get_token(node.token, c).text, "!", c);

        bool BindNullableLocal(int declaration, MlirLexicalBinding binding, string storage)
        {
            int symbol = binding.Storage.symbol;
            int initializer = binding.Source.left;
            if (binding.IsVar || binding.Scope <= 0 || Captured.Contains(symbol) ||
                binding.Source is not { kind: NodeKind.Variable, right: 0, third: 0, fourth: 0 } ||
                !recordFields.TryAdd(initializer, storage)) return false;
            nullableLocals.Add(symbol);
            var reads = new HashSet<int>();
            var writes = new HashSet<int>();
            var clears = new HashSet<int>();
            foreach (int reference in names[symbol])
            {
                int parent = Parents.at(reference);
                var use = N(parent);
                if (incoming[reference] != 1 || parent == 0) return false;
                if (use.left == reference && PlainAssignment(use, c))
                {
                    if (IsMissingOwnedArrayValue(use.right, c))
                    {
                        if (!DiscardedAssignment(parent, c, incoming) || incoming[use.right] != 1 ||
                            !missingLiterals.TryAdd(use.right, storage)) return false;
                        clears.Add(parent);
                    }
                    else
                    {
                        if (!Require(use.right, storage)) return false;
                        writes.Add(parent);
                    }
                    continue;
                }
                if (use.left == reference && IsArrayFallback(use))
                {
                    if (!Require(use.right, storage) || !Queue(parent, storage)) return false;
                    fallbacks.Add(parent);
                    continue;
                }
                if (use.left == reference && (IsNegation(use) || use.kind is
                        NodeKind.If or NodeKind.Conditional or NodeKind.While or NodeKind.Do ||
                        use.kind == NodeKind.Binary && is_text(get_token(use.token, c).text, "&&", c)) ||
                    use.kind == NodeKind.For && use.right == reference) continue;
                if (!Queue(reference, storage)) return false;
                // The same absence marker can be stored back to a closed
                // record. Any other value use has to prove presence.
                if (use.right != reference || !PlainAssignment(use, c) || !PlainProperty(use.left) ||
                    !DiscardedAssignment(parent, c, incoming)) reads.Add(reference);
            }
            return ReadsHaveValue(declaration, false, reads, writes, c, incoming, presenceOnTrue: Presence, clears: clears,
                guardRead: reference => GuardArrayRead(reference, storage));

            bool? Presence(int id)
            {
                var node = N(id);
                if (IsNegation(node)) return !Presence(node.left);
                return node.kind == NodeKind.Name && node.symbol == symbol ? true : null;
            }
        }

        bool GuardArrayRead(int reference, string storage)
        {
            int receiver = GuardedArrayReadReceiver(reference);
            if (receiver == 0) return false;
            guardedReads.TryAdd(receiver, storage);
            return true;
        }

        bool GuardByteRecordArgument(int call, int argument, string storage)
        {
            // A missing entry is passed to the helper as a missing view. Only
            // the helper's actual dereference should throw.
            foreach (var site in calls[call])
            {
                int position = Array.IndexOf(site.group.Arguments[site.index], argument);
                if (position < 0) return false;
                int parameter = site.group.Function.children;
                for (int i = 0; i < position && parameter != 0; i++) parameter = N(parameter).next;
                var formal = N(parameter);
                if (formal.kind != NodeKind.Variable || formal.constant || !OrdinaryForwardingParameter(formal) ||
                    Captured.Contains(formal.symbol) || declarations[formal.symbol].Count() != 1 ||
                    !names[formal.symbol].All(read => GuardArrayRead(read, storage))) return false;
            }
            return true;
        }

        int GuardedArrayReadReceiver(int reference)
        {
            int receiver = reference;
            int parent = Parents.at(receiver);
            while (incoming[parent] == 1 && N(parent) is { kind: NodeKind.Assert } assertion &&
                   assertion.left == receiver && is_text(get_token(assertion.token, c).text, "non-null assertion", c))
            {
                receiver = parent;
                parent = Parents.at(receiver);
            }
            var member = N(parent);
            if (incoming[parent] != 1 || member.left != receiver || member.third != 0 ||
                member.fourth != 0 || member.children != 0 ||
                !MlirPlainClasses.ReadOnlyUse(parent, c, Parents, stopAtOuterProperty: true)) return 0;
            if (member is { kind: NodeKind.Index, right: not 0 })
            {
                var key = N(member.right);
                if (key.kind != NodeKind.Undefined &&
                    (key.type == 0 || get_type(key.type, c).kind != TypeKind.Number)) return 0;
            }
            else if (member is not { kind: NodeKind.Property, right: 0 } || !is_text(member.name, "length", c)) return 0;
            return receiver;
        }

        bool Bind(int symbol, string storage)
        {
            if (declarations[symbol].Count() != 1 || TypedArrayBindings.ContainsKey(symbol)) return false;
            var (id, binding) = declarations[symbol].Single();
            if (binding.Scope == 0 ? !module.Contains(id) : Captured.Contains(symbol) &&
                !CapturedOnlyByLocalArrows(symbol) && !CapturedOnlyByRecordSorts(symbol) &&
                !TypedClosures.Values.Any(closure => closure.ByteCaptureConstants != null &&
                    closure.CaptureRead != 0 && N(closure.CaptureRead).symbol == symbol)) return false;
            if (!bindings.TryAdd(symbol, storage)) return bindings[symbol] == storage;
            foreach (int use in names[symbol]) LinkArrayValue(storage, id, use);
            bool borrow = CanBorrowCapturedReference(symbol);
            if (!binding.IsParameter && !byteRecordReads.Contains(binding.Source.left) && PlainProperty(binding.Source.left))
                return BindNullableLocal(id, binding, storage);
            if (!binding.IsParameter && guardedInitializers.ContainsKey(binding.Source.left))
            {
                var guardedReadsOfLocal = new HashSet<int>();
                foreach (int reference in names[symbol])
                {
                    if (!BindingPrecedes(id, reference, incoming, c)) return false;
                    if (MlirPlainClasses.IsTruthRead(reference, c, Parents, incoming)) continue;
                    guardedReadsOfLocal.Add(reference);
                }
                // Only truth tests may observe the absent arm. Uses that can
                // observe the array itself must run after a successful test.
                if (!ReadsHaveValue(id, false, guardedReadsOfLocal, [], c, incoming, presenceOnTrue: GuardedPresence))
                {
                    if (storage != Uint8ArrayStorage) return false;
                    guardedInitializers.Remove(binding.Source.left);
                    bindings.Remove(symbol);
                    stringOrByteViews.Add(symbol, binding.Source.left);
                    return true;
                }
                if (!guardedReadsOfLocal.All(reference => Queue(reference, storage))) return false;
                guardedLocals.Add(symbol);
                return true;

                bool? GuardedPresence(int test)
                {
                    var node = N(test);
                    if (IsNegation(node)) return !GuardedPresence(node.left);
                    return node.kind == NodeKind.Name && node.symbol == symbol ? true : null;
                }
            }
            if (binding.Storage.constant && !binding.IsParameter)
                return names[symbol].All(read => Queue(read, storage));
            if (!binding.IsParameter && (binding.Scope <= 0 || binding.IsVar || binding.Source is not
                { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 })) return false;

            int initializer = binding.Source.left;
            if (!binding.IsParameter)
            {
                if (N(initializer) is { kind: NodeKind.Undefined, constant: true, left: 0 } missing &&
                    is_text(get_token(missing.token, c).text, "undefined", c))
                    uninitialized.Add(symbol);
                else if (!Require(initializer, storage)) return false;
            }

            var reads = new HashSet<int>();
            var writes = new HashSet<int>();
            int owner = FunctionOwner(id);
            bool localArrowCapture = CapturedOnlyByLocalArrows(symbol);
            if (localArrowCapture) reads.UnionWith(ArrayCaptureCallSites(symbol));
            foreach (int reference in names[symbol])
            {
                if (incoming[reference] != 1) return false;
                if (InDeadBranch(reference, byteRecordBranches, c, incoming)) continue;
                int parent = Parents.at(reference);
                var use = N(parent);
                if (use.left == reference && PlainAssignment(use, c))
                {
                    if (!Require(use.right, storage)) return false;
                    if (!localArrowCapture || FunctionOwner(reference) == owner) writes.Add(parent);
                }
                else
                {
                    if (!Queue(reference, storage)) return false;
                    if (!localArrowCapture || FunctionOwner(reference) == owner) reads.Add(reference);
                }
            }
            // Required parameters and parameters with an array default are
            // present on entry. Every assignment above requires another array.
            return binding.IsParameter && !borrow || ReadsHaveValue(id, !uninitialized.Contains(symbol), reads, writes, c, incoming,
                parameterBody: binding.IsParameter ? N(owner).left : 0);
        }

        int FunctionOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }

        bool BindReturn(int id, string storage)
        {
            int owner = FunctionOwner(id);
            if (owner == 0) return false;
            int symbol = N(owner).symbol;
            if (OwnedArrayReturns.ContainsKey(symbol) || PlainClasses.RecordResults.ContainsKey(symbol) ||
                !functions.TryGetValue(symbol, out var sites)) return false;
            if (!returned.TryAdd(symbol, storage)) return returned[symbol] == storage;
            if (!MlirPlainClasses.AlwaysReturnsOrThrows(N(owner).left, c)) return false;
            foreach (int statement in returns[owner])
            {
                int expression = N(statement).left;
                if (expression == 0 || !Require(expression, storage)) return false;
                for (int parent = Parents.at(statement); parent != owner; parent = Parents.at(parent))
                    if (N(parent).kind == NodeKind.Try) return false;
            }
            foreach (int call in sites.Calls)
            {
                if (!Queue(call, storage)) return false;
                LinkArrayValue(storage, owner, call);
            }
            return true;
        }
    }

    internal static bool IsMissingOwnedArrayArgument(int id, Compiler c) => id == 0 || IsExplicitUndefined(id, c);

    internal static bool IsExplicitUndefined(int id, Compiler c) =>
        id != 0 && get_node(id, c) is { kind: NodeKind.Undefined, left: 0 } node &&
            is_text(get_token(node.token, c).text, "undefined", c);

    internal static bool IsMissingOwnedArrayValue(int id, Compiler c)
    {
        if (id == 0 || get_node(id, c) is not { left: 0, right: 0, third: 0, fourth: 0, children: 0 } node)
            return false;
        int token = get_token(node.token, c).text;
        return node.kind == NodeKind.Null && is_text(token, "null", c) ||
            node.kind == NodeKind.Undefined && is_text(token, "undefined", c);
    }
}

internal sealed partial class MlirFrontend
{
    static readonly (string Type, string Family, string RuntimeName)[] OwnedArrayFamilies =
    [
        (MlirCapturePlan.Uint16ArrayStorage, "uint16", "Uint16"),
        (MlirCapturePlan.Int32ArrayStorage, "int32", "Int32")
    ];

    static string IntegerArrayFamily(string storage) => storage switch
    {
        MlirCapturePlan.Uint8ArrayStorage => "uint8",
        MlirCapturePlan.Uint16ArrayStorage => "uint16",
        MlirCapturePlan.Int32ArrayStorage => "int32",
        _ => "uint32"
    };

    void DeclareOwnedArrayHelpers()
    {
        DeclareByteViewHelpers();
        DeclareByteRecordHelpers();
        module.AppendLine($"  func.func private @__tsnet_read_uint32_bits({MlirCapturePlan.Uint32ArrayStorage}, f64) -> i32");
        module.AppendLine($"  func.func private @__tsnet_read_uint32_bits_at({MlirCapturePlan.Uint32ArrayStorage}, i32) -> i32");
        module.AppendLine($"  func.func private @__tsnet_write_uint32_bits({MlirCapturePlan.Uint32ArrayStorage}, f64, i32)");
        module.AppendLine($"  func.func private @__tsnet_write_uint32_bits_at({MlirCapturePlan.Uint32ArrayStorage}, i32, i32)");
        if (captures.ByteJoinReceivers.Count != 0)
        {
            module.AppendLine($"  func.func private @__tsnet_check_byte_join_receiver({RawByteArray})");
            module.AppendLine($"  func.func private @__tsnet_join_byte_array({RawByteArray}, !tsnet.string) -> !tsnet.string");
            module.AppendLine($"  func.func private @__tsnet_join_byte_view({ByteViewStorage}, !tsnet.string) -> !tsnet.string");
        }
        if (captures.ByteArrayToNumbers.Count != 0)
        {
            module.AppendLine($"  func.func private @__tsnet_number_array_from_bytes({RawByteArray}) -> {NumericArrayStorage}");
            module.AppendLine($"  func.func private @__tsnet_number_array_from_byte_view({ByteViewStorage}) -> {NumericArrayStorage}");
        }
        var optionalArrays = captures.OptionalOwnedArrayParameters.Concat(captures.NullableOwnedArrayLocals)
                     .Select(symbol => MlirCapturePlan.ArrayStorageForView(captures.TypedArrayBindings[symbol]))
                     .Concat(captures.OwnedArrayRecordFields.Values.Select(MlirCapturePlan.ArrayStorageForView))
                     .Concat(captures.PlainClasses.PayloadArrayAccesses.Values.Select(field => field.Storage))
                     .Concat(captures.GuardedOwnedArrayReads.Values).Distinct().ToArray();
        foreach (string type in optionalArrays)
        {
            string family = IntegerArrayFamily(type);
            module.AppendLine($"  func.func private @__tsnet_missing_{family}_array() -> {type}");
            module.AppendLine($"  func.func private @__tsnet_null_{family}_array() -> {type}");
            if (captures.GuardedOwnedArrayReads.ContainsValue(type))
            {
                module.AppendLine($"  func.func private @__tsnet_require_{family}_array_index({type}, !tsnet.number) -> {type}");
                module.AppendLine($"  func.func private @__tsnet_checked_{family}_array_length({type}) -> f64");
            }
        }
        var ownedArrays = captures.OwnedIntegerConstructions.Values.Concat(captures.TypedArrayBindings.Values)
            .Where(MlirCapturePlan.OwnedIntegerStorage);
        if (captures.HasOwnedByteArrays) ownedArrays = ownedArrays.Append(RawByteArray);
        foreach (string type in optionalArrays.Concat(ownedArrays).Distinct())
            module.AppendLine($"  func.func private @__tsnet_{IntegerArrayFamily(type)}_array_present({type}) -> i1");
        if (captures.OwnedByteCopies.Count != 0)
            module.AppendLine("  func.func private @__tsnet_copy_byte_window(!tsnet.uint8_array, !tsnet.number, !tsnet.number) -> !tsnet.uint8_array");
        if (captures.OwnedByteSets.Count != 0)
            module.AppendLine("  func.func private @__tsnet_set_byte_window(!tsnet.uint8_array, !tsnet.uint8_array, !tsnet.number, !tsnet.number, !tsnet.number)");
        if (captures.OwnedByteConversions.Count != 0)
        {
            module.AppendLine("  func.func private @__tsnet_clone_byte_array(!tsnet.uint8_array) -> !tsnet.uint8_array");
            module.AppendLine("  func.func private @__tsnet_uint16_array_to_bytes(!tsnet.uint16_array) -> !tsnet.uint8_array");
            module.AppendLine("  func.func private @__tsnet_int32_array_to_bytes(!tsnet.int32_array) -> !tsnet.uint8_array");
        }
        if (captures.HasOwnedByteArrays)
        {
            module.AppendLine("  func.func private @__tsnet_try_typed_forward_byte_copy(!tsnet.uint8_array, f64, i1, f64, f64) -> i1");
            module.AppendLine("  func.func private @__tsnet_uint8_array_length(!tsnet.uint8_array) -> f64");
            module.AppendLine("  func.func private @__tsnet_write_uint8_array(!tsnet.uint8_array, f64, f64)");
            if (captures.OwnedIntegerConstructions.ContainsValue(MlirCapturePlan.Uint8ArrayStorage))
                module.AppendLine("  func.func private @__tsnet_new_uint8_array(f64) -> !tsnet.uint8_array");
        }
        foreach (var (type, family, _) in OwnedArrayFamilies)
        {
            bool constructs = captures.OwnedIntegerConstructions.ContainsValue(type);
            if (!constructs && !captures.TypedArrayBindings.ContainsValue(type)) continue;
            if (constructs) module.AppendLine($"  func.func private @__tsnet_new_{family}_array(f64) -> {type}");
            module.AppendLine($"  func.func private @__tsnet_{family}_array_length({type}) -> f64");
            module.AppendLine($"  func.func private @__tsnet_read_{family}_array({type}, f64) -> !tsnet.number");
            module.AppendLine($"  func.func private @__tsnet_read_{family}_bits({type}, f64) -> i32");
            module.AppendLine($"  func.func private @__tsnet_read_{family}_bits_at({type}, i32) -> i32");
            module.AppendLine($"  func.func private @__tsnet_write_{family}_bits_at({type}, i32, i32)");
            module.AppendLine($"  func.func private @__tsnet_write_{family}_array({type}, f64, f64)");
            if (type == MlirCapturePlan.Uint16ArrayStorage)
                module.AppendLine($"  func.func private @__tsnet_update_uint16_array({type}, f64, i32)");
        }
    }

    static void BindOwnedArrayHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        BindByteViewHelpers(bindings);
        BindByteRecordHelpers(bindings);
        bindings.Add("__tsnet_read_uint32_bits", new("Tsnet.Runtime", "", "Js", "MlirReadUint32Bits"));
        bindings.Add("__tsnet_read_uint32_bits_at", new("Tsnet.Runtime", "", "Js", "MlirReadUint32BitsAt"));
        bindings.Add("__tsnet_write_uint32_bits", new("Tsnet.Runtime", "", "Js", "MlirWriteUint32Bits"));
        bindings.Add("__tsnet_write_uint32_bits_at", new("Tsnet.Runtime", "", "Js", "MlirWriteUint32BitsAt"));
        bindings.Add("__tsnet_check_byte_join_receiver", new("Tsnet.Runtime", "", "Js", "MlirCheckByteJoinReceiver"));
        bindings.Add("__tsnet_join_byte_array", new("Tsnet.Runtime", "", "Js", "MlirJoinByteArray"));
        bindings.Add("__tsnet_join_byte_view", new("Tsnet.Runtime", "", "Js", "MlirJoinByteView"));
        bindings.Add("__tsnet_try_typed_forward_byte_copy", new("Tsnet.Runtime", "", "Js", "MlirTryTypedForwardByteCopy"));
        bindings.Add("__tsnet_number_array_from_bytes", new("Tsnet.Runtime", "", "TypedNumberArray", "FromBytes"));
        bindings.Add("__tsnet_number_array_from_byte_view", new("Tsnet.Runtime", "", "TypedNumberArray", "FromByteView"));
        BindPresence("uint8", "Uint8");
        bindings.Add("__tsnet_copy_byte_window", new("Tsnet.Runtime", "", "Js", "MlirCopyByteWindow"));
        bindings.Add("__tsnet_set_byte_window", new("Tsnet.Runtime", "", "Js", "MlirSetByteWindow"));
        bindings.Add("__tsnet_clone_byte_array", new("Tsnet.Runtime", "", "Js", "MlirCloneByteArray"));
        bindings.Add("__tsnet_uint16_array_to_bytes", new("Tsnet.Runtime", "", "Js", "MlirUint16ArrayToBytes"));
        bindings.Add("__tsnet_int32_array_to_bytes", new("Tsnet.Runtime", "", "Js", "MlirInt32ArrayToBytes"));
        bindings.Add("__tsnet_uint8_array_length", new("Tsnet.Runtime", "", "Js", "MlirUint8ArrayLength"));
        bindings.Add("__tsnet_new_uint8_array", new("Tsnet.Runtime", "", "Js", "MlirNewUint8Array"));
        bindings.Add("__tsnet_write_uint8_array", new("Tsnet.Runtime", "", "Js", "MlirWriteUint8Array"));
        bindings.Add("__tsnet_update_uint16_array", new("Tsnet.Runtime", "", "Js", "MlirUpdateUint16Array"));
        foreach (var (_, family, runtimeName) in OwnedArrayFamilies)
        {
            BindPresence(family, runtimeName);
            bindings.Add($"__tsnet_new_{family}_array", new("Tsnet.Runtime", "", "Js", $"MlirNew{runtimeName}Array"));
            bindings.Add($"__tsnet_{family}_array_length", new("Tsnet.Runtime", "", "Js", $"Mlir{runtimeName}ArrayLength"));
            bindings.Add($"__tsnet_read_{family}_array", new("Tsnet.Runtime", "", "Js", $"MlirRead{runtimeName}Array"));
            bindings.Add($"__tsnet_read_{family}_bits", new("Tsnet.Runtime", "", "Js", $"MlirRead{runtimeName}Bits"));
            bindings.Add($"__tsnet_read_{family}_bits_at", new("Tsnet.Runtime", "", "Js", $"MlirRead{runtimeName}BitsAt"));
            bindings.Add($"__tsnet_write_{family}_bits_at", new("Tsnet.Runtime", "", "Js", $"MlirWrite{runtimeName}BitsAt"));
            bindings.Add($"__tsnet_write_{family}_array", new("Tsnet.Runtime", "", "Js", $"MlirWrite{runtimeName}Array"));
        }

        void BindPresence(string family, string runtimeName)
        {
            bindings.Add($"__tsnet_missing_{family}_array", new("Tsnet.Runtime", "", "Js", $"MlirMissing{runtimeName}Array"));
            bindings.Add($"__tsnet_null_{family}_array", new("Tsnet.Runtime", "", "Js", $"MlirNull{runtimeName}Array"));
            bindings.Add($"__tsnet_{family}_array_present", new("Tsnet.Runtime", "", "Js", $"Mlir{runtimeName}ArrayPresent"));
            bindings.Add($"__tsnet_require_{family}_array_index", new("Tsnet.Runtime", "", "Js", $"MlirRequire{runtimeName}ArrayIndex"));
            bindings.Add($"__tsnet_checked_{family}_array_length", new("Tsnet.Runtime", "", "Js", $"MlirChecked{runtimeName}ArrayLength"));
        }
    }

    sealed partial class Body
    {
        Value OptionalOwnedArrayProjection(Node node, string storage)
        {
            if (!owner.captures.PlainClasses.Reads.TryGetValue(node.right, out var field) || field.Storage != storage)
                throw RejectTyped(node, "Optional array argument needs a typed record field");
            var receiver = Expression(node.left);
            return Merge(Truthy(receiver, N(node.left)), () => ReadClrField(receiver, field), () => MissingOwnedArray(storage), node);
        }

        Value OwnedArrayFallback(Node node)
        {
            var value = Expression(node.left);
            return Merge(OwnedArrayPresent(value), () => value, () => Expression(node.right), node);
        }

        Value OptionalOwnedArrayLength(Node node)
        {
            var source = Expression(node.left);
            return Merge(OwnedArrayPresent(source),
                () => TypedArrayRead(new(source, default, false), N(node.right)),
                () => Constant(0) with { Defined = Boolean(false).Name }, node);
        }

        Value OwnedArrayPresent(Value value) => MlirCapturePlan.ArrayViewStorage(value.Type)
            ? Call($"__tsnet_{ViewFamily(value.Type)}_view_present", "i1", value)
            : Call($"__tsnet_{IntegerArrayFamily(value.Type)}_array_present", "i1", value);

        Value TestArrayView(Node call, bool testForView)
        {
            // This path is only used in typed assemblies. Dynamic builtin
            // writes or aliases cause the assembly to use compatibility mode.
            var argument = N(call.children);
            if (argument.kind is NodeKind.Null or NodeKind.Undefined)
            {
                if (argument.left != 0) DiscardExpression(argument.left);
                return Boolean(false);
            }
            if (!testForView && argument.kind == NodeKind.Array &&
                MlirPlainClasses.CallbackNodes(C, argument.children).All(element => N(element).kind != NodeKind.Spread))
            {
                foreach (int element in MlirPlainClasses.CallbackNodes(C, argument.children))
                    DiscardExpression(element);
                return Boolean(true);
            }
            var value = Expression(call.children);
            if (MlirCapturePlan.OwnedIntegerStorage(value.Type) || MlirCapturePlan.ArrayViewStorage(value.Type))
                return testForView ? OwnedArrayPresent(value) : Boolean(false);
            if (!testForView && value.Type is NumericArrayStorage or StringArrayStorage)
                return Not(ScalarArrayIsMissing(value));
            if (!testForView && argument.kind == NodeKind.Name &&
                owner.captures.PlainClasses.TupleMapTags.TryGetValue(argument.symbol, out var tag))
                return ReadClrField(value, tag);
            if (!testForView && (owner.captures.PlainClasses.TupleMapReads.Contains(call.children) ||
                argument.kind == NodeKind.Name && owner.captures.PlainClasses.TupleMapAliases.Contains(argument.symbol)))
                return Boolean(true);
            if (testForView && (value.Type is "f64" or "i1" or "!tsnet.string" or "void" or
                NumericArrayStorage or StringArrayStorage or RegExpArrayStorage or ByteRecordStorage or
                MlirCapturePlan.PrimitiveValueStorage || value.Type.StartsWith("!tsnet.clr_record", StringComparison.Ordinal)))
                return Boolean(false);
            throw RejectTyped(call, "The array test needs proven typed storage");
        }

        Value MissingOwnedArrayArgument(Node parameter) => MissingOwnedArray(owner.StorageType(parameter));

        Value MissingOwnedArray(string storage, bool explicitNull = false)
        {
            string raw = MlirCapturePlan.ArrayStorageForView(storage);
            var missing = Call($"__tsnet_{(explicitNull ? "null" : "missing")}_{IntegerArrayFamily(raw)}_array", raw);
            return raw == storage ? missing : AsOptionalArrayView(missing, storage, default);
        }

        Value ConstructOwnedIntegerArray(Node node, string storage)
        {
            var argument = node.children == 0 ? default : N(node.children);
            string family = IntegerArrayFamily(storage);
            if (argument.kind == NodeKind.Array)
            {
                int count = 0;
                for (int item = argument.children; item != 0; item = N(item).next) count++;
                var array = Call($"__tsnet_new_{family}_array", storage, Constant(count));
                int index = 0;
                for (int item = argument.children; item != 0; item = N(item).next)
                    Effect($"__tsnet_write_{family}_array", array, Constant(index++), Expression(item));
                return array;
            }
            Value length;
            if (argument.kind == NodeKind.Undefined)
            {
                if (argument.left != 0) Expression(argument.left);
                length = Constant(0);
            }
            else length = node.children == 0 ? Constant(0) : NumericValue(Convert(Expression(node.children), "f64", node), node);
            return Call($"__tsnet_new_{family}_array", storage, length);
        }
    }
}
