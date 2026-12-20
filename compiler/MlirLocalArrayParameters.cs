using static Tsnet.Compiler.CompilerFunctions;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> LocalArrayDefaults = [];
    internal readonly HashSet<int> ProvisionalLocalStringArrays = [];
    internal readonly HashSet<int> RequiredLocalStringArrays = [];
    readonly HashSet<int> capturedScalarArrayParameters = [];
    readonly Dictionary<int, int> readOnlyStringArguments = [];
    readonly Dictionary<int, (MlirPlainClasses.RootCallSites Sites, HashSet<int> Forwarded)> readOnlyStringParameters = [];
    sealed record LocalArrayParameter(string Storage, TypeKind Element, HashSet<int> Literals,
        HashSet<int> Forwarded, bool HasDefault, HashSet<int> Aliases = null);

    static bool SupportsLocalDefault(int id, Node parameter, Compiler c) =>
        MlirPlainClasses.ScalarLiteralDefault(parameter, c) ||
        parameter.type != 0 && MlirPlainClasses.OrdinaryDefaultParameter(parameter) &&
        c.ScalarArrayParameterHints.TryGetValue(id, out var element) &&
        ScalarArrayLiteral(parameter.left, element, c, constantItems: true);

    static bool ScalarArrayLiteral(int id, TypeKind element, Compiler c, bool constantItems = false)
    {
        if (get_node(id, c) is not { kind: NodeKind.Array, left: 0, right: 0, third: 0, fourth: 0, constant: false } literal)
            return false;
        foreach (int item in MlirPlainClasses.CallbackNodes(c, literal.children))
        {
            var value = get_node(item, c);
            if (constantItems && value.kind is not (NodeKind.Number or NodeKind.String) &&
                value is not { kind: NodeKind.Undefined, left: 0 }) return false;
            if (value.kind != NodeKind.Undefined &&
                (value.kind == NodeKind.Spread || value.type == 0 || get_type(value.type, c).kind != element))
                return false;
        }
        return true;
    }

    void PlanLocalArrayParameters(Compiler c)
    {
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => get_node(id, c).kind == NodeKind.Name)
            .ToLookup(id => get_node(id, c).symbol);
        var functionValues = ids.Where(id => get_node(id, c).kind == NodeKind.FunctionValue)
            .ToLookup(id => get_node(id, c).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var sites = MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming)
            .Concat(LocalArrowFunctions.Values.Select(arrow => arrow.Sites))
            .DistinctBy(group => group.Function.symbol);
        PublishArrayParameters(FindLocalArrayParameters(c, sites, names: names, incoming: incoming));
        if (RequiredLocalStringArrays.Any(symbol => TypedArrayBindings.GetValueOrDefault(symbol) != StringArrayStorage))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A returned record needs a proven string array parameter.");
    }

    void PublishArrayParameters(Dictionary<int, LocalArrayParameter> plans)
    {
        foreach (var (symbol, plan) in plans)
        {
            AddTypedArrayBinding(symbol, plan.Storage);
            foreach (int alias in plan.Aliases ?? []) AddTypedArrayBinding(alias, plan.Storage);
            if (Captured.Contains(symbol))
            {
                if (scheduledArrayCaptureCandidates.Contains(symbol)) pendingScheduledArrayParameters.Add(symbol);
                else capturedScalarArrayParameters.Add(symbol);
            }
            (plan.Element == TypeKind.Number ? NumericArrayLiterals : StringArrayLiterals).UnionWith(plan.Literals);
            if (plan.HasDefault) LocalArrayDefaults.Add(symbol);
        }

        void AddTypedArrayBinding(int symbol, string storage)
        {
            if (TypedArrayBindings.TryGetValue(symbol, out string existing))
            {
                if (existing != storage)
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A captured array alias has incompatible typed storage.");
                return;
            }
            TypedArrayBindings.Add(symbol, storage);
        }
    }

    void PlanProvisionalLocalStringArrays(Compiler c)
    {
        PlanReadOnlyStringArguments(c);
        foreach (var (symbol, plan) in FindLocalArrayParameters(c, localArrowCandidates.Values.Select(arrow => arrow.Sites)))
            if (plan.Storage == StringArrayStorage) ProvisionalLocalStringArrays.Add(symbol);
    }

    void PlanCapturedLocalArrayParameters(Compiler c)
    {
        if (localArrowCandidates.Count == 0) return;
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => get_node(id, c).kind == NodeKind.Name)
            .ToLookup(id => get_node(id, c).symbol);
        var functions = ids.Where(id => get_node(id, c).kind == NodeKind.FunctionValue)
            .ToLookup(id => get_node(id, c).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var sites = MlirPlainClasses.FindRootCallSites(c, this, names, functions, incoming)
            .Concat(localArrowCandidates.Values.Select(arrow => arrow.Sites))
            .DistinctBy(group => group.Function.symbol);
        var plans = FindLocalArrayParameters(c, sites, allowCaptured: true, allowNumericAliases: true)
            .Where(plan => Captured.Contains(plan.Key))
            .ToDictionary(plan => plan.Key, plan => plan.Value);
        PublishArrayParameters(plans);
    }

    internal bool IsReadOnlyLocalStringArgument(int id) => readOnlyStringArguments.ContainsKey(id);

    internal void RequireReadOnlyLocalStringArgument(int id)
    {
        if (!readOnlyStringArguments.TryGetValue(id, out int formal)) return;
        var pending = new Stack<int>();
        var visited = new HashSet<int>();
        pending.Push(formal);
        while (pending.TryPop(out int symbol))
        {
            if (!visited.Add(symbol)) continue;
            var parameter = readOnlyStringParameters[symbol];
            RequiredLocalStringArrays.Add(symbol);
            RequireLocalRecordCalls(parameter.Sites);
            foreach (int other in parameter.Forwarded) pending.Push(other);
        }
    }

    void PlanReadOnlyStringArguments(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var parameters = LocalRecordCallCandidates.SelectMany(sites =>
            MlirPlainClasses.CallbackNodes(c, sites.Function.children).Select((id, ordinal) => (id, ordinal, sites)))
            .Where(parameter => LocalArrayElement(parameter.id, c) == TypeKind.String &&
                OrdinaryForwardingParameter(N(parameter.id)) && !N(parameter.id).constant &&
                !Captured.Contains(N(parameter.id).symbol)).ToArray();
        if (parameters.Length == 0) return;

        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var argumentTargets = new Dictionary<int, int>();
        foreach (var (id, ordinal, sites) in parameters)
            foreach (var (call, arguments) in sites.Calls.Zip(sites.Arguments))
            {
                int argument = arguments[ordinal];
                if (argument != 0 && incoming[argument] == 1 && incoming[call] == 1 && Parents.at(argument) == call)
                    argumentTargets.Add(argument, N(id).symbol);
            }
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        foreach (var (id, _, sites) in parameters)
        {
            int symbol = N(id).symbol;
            var forwarded = new HashSet<int>();
            if (names[symbol].All(ReadOnlyUse))
                readOnlyStringParameters.Add(symbol, (sites, forwarded));

            bool ReadOnlyUse(int reference)
            {
                int parent = Parents.at(reference);
                if (parent == 0 || incoming[reference] != 1 || incoming[parent] != 1) return false;
                if (argumentTargets.TryGetValue(reference, out int target))
                {
                    forwarded.Add(target);
                    return true;
                }
                var use = N(parent);
                if (use.left != reference || use.third != 0 || use.fourth != 0 || use.children != 0 ||
                    !MlirPlainClasses.ReadOnlyUse(parent, c, Parents))
                    return false;
                return use.kind == NodeKind.Property && use.right == 0 && is_text(use.name, "length", c) ||
                    use.kind == NodeKind.Index && N(use.right).type != 0 && get_type(N(use.right).type, c).kind == TypeKind.Number;
            }
        }

        while (true)
        {
            var rejected = readOnlyStringParameters.Where(parameter =>
                parameter.Value.Forwarded.Any(other => !readOnlyStringParameters.ContainsKey(other)))
                .Select(parameter => parameter.Key).ToArray();
            if (rejected.Length == 0) break;
            foreach (int symbol in rejected) readOnlyStringParameters.Remove(symbol);
        }
        foreach (var (argument, symbol) in argumentTargets)
            if (readOnlyStringParameters.ContainsKey(symbol)) readOnlyStringArguments.Add(argument, symbol);
    }

    Dictionary<int, LocalArrayParameter> FindLocalArrayParameters(Compiler c,
        IEnumerable<MlirPlainClasses.RootCallSites> functions, bool inferStrings = false,
        bool allowCaptured = false, ILookup<int, int> names = null, int[] incoming = null,
        bool allowNumericAliases = false)
    {
        var candidates = functions.SelectMany(sites =>
            MlirPlainClasses.CallbackNodes(c, sites.Function.children)
                .Select((id, position) => (Id: id, Element: Element(id), Position: position, sites.Arguments)))
            .Where(candidate => candidate.Element is TypeKind.Number or TypeKind.String).ToArray();
        if (candidates.Length == 0) return [];
        names ??= Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        incoming ??= MlirPlainClasses.RecordIncomingEdges(c);
        var formals = candidates.ToDictionary(candidate => N(candidate.Id).symbol, candidate => candidate.Element);
        var plans = new Dictionary<int, LocalArrayParameter>();
        foreach (var (id, element, position, arguments) in candidates)
        {
            var parameter = N(id);
            int symbol = parameter.symbol;
            string storage = element == TypeKind.Number ? NumericArrayStorage : StringArrayStorage;
            bool unsupportedCapture = Captured.Contains(symbol) && (!allowCaptured ||
                !(CapturedOnlyByLocalArrows(symbol) || scheduledArrayCaptureCandidates.Contains(symbol)) ||
                !OrdinaryForwardingParameter(parameter));
            var aliases = new HashSet<int>();
            bool alreadyTyped = TypedArrayBindings.TryGetValue(symbol, out string existingStorage);
            if (unsupportedCapture || alreadyTyped && (!allowNumericAliases || existingStorage != storage) ||
                PlainClasses.LocalInstances.ContainsKey(symbol) || PlainClasses.Lists.ContainsKey(symbol) ||
                LocalArrowCells.ContainsKey(symbol) ||
                !names[symbol].All(read => incoming[read] == 1 &&
                    (PlainClasses.ArrayReplacementReads.Contains(read) ||
                        allowNumericAliases && element == TypeKind.Number && CaptureAlias(read) ||
                        MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true)))) continue;
            var literals = new HashSet<int>();
            var forwarded = new HashSet<int>();
            bool hasDefault = parameter.left != 0;
            if (hasDefault && (!SupportsLocalDefault(id, parameter, c) || !IncludeLiteral(parameter.left)) ||
                !arguments.All(site => IncludeArgument(site[position]))) continue;
            plans.Add(symbol, new(storage, element, literals, forwarded, hasDefault, aliases));

            bool CaptureAlias(int reference)
            {
                int declaration = Parents.at(reference);
                if (N(declaration) is not { kind: NodeKind.Variable, constant: true, left: var initializer,
                        right: 0, third: 0, fourth: 0, children: 0 } || initializer != reference ||
                    incoming[declaration] != 1 || Parents.at(reference) != declaration ||
                    !Declarations.TryGetValue(declaration, out var binding) || binding.IsVar || binding.IsParameter ||
                    binding.Source.symbol == symbol || Captured.Contains(binding.Storage.symbol) ||
                    Owner(declaration) != Owner(id) || N(binding.Source.left) is not { kind: NodeKind.Name } source ||
                    source.symbol != symbol || get_type(binding.Storage.type, c) is not
                        { kind: TypeKind.Array, element: not 0 } array ||
                    get_type(array.element, c).kind != TypeKind.Number || !aliases.Add(binding.Storage.symbol))
                    return false;
                return names[binding.Storage.symbol].All(AliasUse);
            }

            bool AliasUse(int reference)
            {
                int memberId = Parents.at(reference);
                if (incoming[reference] != 1 || memberId == 0 || incoming[memberId] != 1 ||
                    N(memberId) is not { kind: NodeKind.Property, left: var receiver, right: 0, third: 0,
                        fourth: 0, children: 0 } member || receiver != reference) return false;
                if (is_text(member.name, "length", c) &&
                    MlirPlainClasses.ReadOnlyUse(memberId, c, Parents)) return true;
                if (!is_text(member.name, "push", c)) return false;
                int callId = Parents.at(memberId);
                if (callId == 0 || Parents.at(memberId) != callId || incoming[callId] != 1 || N(callId) is not
                    { kind: NodeKind.Call, left: var callee, right: 0, third: 0, fourth: 0 } call || callee != memberId ||
                    call.children == 0 || incoming[call.children] != 1 || Parents.at(call.children) != callId ||
                    N(call.children) is not { kind: not NodeKind.Spread, next: 0 } argument || argument.type == 0 ||
                    get_type(argument.type, c).kind != TypeKind.Number) return false;
                return true;
            }

            bool IncludeArgument(int actual)
            {
                if (IsMissingOwnedArrayArgument(actual, c)) return hasDefault;
                if (N(actual) is { kind: NodeKind.Name } name)
                {
                    if (TypedArrayBindings.TryGetValue(name.symbol, out string known))
                        return known == storage && !NullableStringRowBindings.Contains(name.symbol);
                    if (!formals.TryGetValue(name.symbol, out var source) || source != element) return false;
                    forwarded.Add(name.symbol);
                    return true;
                }
                if (element == TypeKind.String && IsTypedStringArrayExpression(actual, c, requirePresent: true))
                    return true;
                return IncludeLiteral(actual);
            }

            bool IncludeLiteral(int literal)
            {
                if (!CanSelectLocalArrayLiteral(literal, element, incoming, c)) return false;
                literals.Add(literal);
                return true;
            }
        }
        // A recursive cycle can keep its array type when every entry value fits.
        // Remove failed dependencies before publishing any layouts or literals.
        while (true)
        {
            var rejected = plans.Where(plan => plan.Value.Forwarded.Any(source => !plans.ContainsKey(source)))
                .Select(plan => plan.Key).ToArray();
            if (rejected.Length == 0) break;
            foreach (int symbol in rejected) plans.Remove(symbol);
        }
        return plans;

        Node N(int id) => get_node(id, c);
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }
        TypeKind Element(int id)
        {
            if (PlainClasses.ArrayReplacementParameters.TryGetValue(N(id).symbol, out string replacement))
                return replacement == NumericArrayStorage ? TypeKind.Number : TypeKind.String;
            var element = LocalArrayElement(id, c);
            return inferStrings && element == TypeKind.Any && get_type(N(id).type, c) is
                { kind: TypeKind.Array, element: not 0 } ? TypeKind.String : element;
        }
    }

    bool CanSelectLocalArrayLiteral(int literal, TypeKind element, int[] incoming, Compiler c) =>
        incoming[literal] == 1 && ScalarArrayLiteral(literal, element, c) &&
        !PlainClasses.ListLiterals.ContainsKey(literal) && !PlainClasses.TupleLiterals.ContainsKey(literal) &&
        !PlainClasses.RecordLiterals.ContainsKey(literal) &&
        !(element == TypeKind.Number ? StringArrayLiterals : NumericArrayLiterals).Contains(literal);

    static TypeKind LocalArrayElement(int id, Compiler c) => c.ScalarArrayParameterHints.TryGetValue(id, out var hint)
        ? hint : ScalarArrayElement(get_node(id, c), c);

    static TypeKind ScalarArrayElement(Node node, Compiler c)
    {
        if (node.type == 0) return TypeKind.Any;
        var type = get_type(node.type, c);
        return type is { kind: TypeKind.Array, element: not 0 } ? get_type(type.element, c).kind : TypeKind.Any;
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value ScalarArrayIsMissing(Value argument) =>
            Call(argument.Type == NumericArrayStorage ? "__tsnet_numeric_array_is_missing" : "__tsnet_string_array_is_missing",
                "i1", argument);

        Value MissingLocalArrayArgument(Node parameter)
        {
            string storage = owner.StorageType(parameter);
            return Call(storage == NumericArrayStorage ? "__tsnet_missing_numeric_array" : "__tsnet_missing_string_array", storage);
        }
    }
}
