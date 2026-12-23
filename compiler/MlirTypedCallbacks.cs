using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> TypedCallbackTargets = [];
    internal readonly HashSet<int> VoidCallbackTargets = [];
    internal readonly Dictionary<int, Node> TypedCallbackBindings = [];
    internal readonly Dictionary<int, Node> TypedCallbackCalls = [];
    internal readonly Dictionary<int, int> TypedCallbackSignatureCalls = [];
    internal readonly Dictionary<int, (Node Signature, int Read, int Arguments)> TypedOptionalCallbackCalls = [];
    internal readonly HashSet<int> DirectCallbackCalls = [];
    internal readonly Dictionary<int, int> CallbackReceiverBindings = [];
    internal readonly Dictionary<int, MlirPlainClasses.ClosureObject> VisitorStates = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field> VisitorStateFields = [];
    internal readonly HashSet<int> VisitorStateCallbacks = [];
    internal readonly HashSet<int> StaticCallbacks = [];
    internal readonly HashSet<int> ProjectedCallbackArguments = [];
    internal readonly HashSet<int> ProjectedCallbackReads = [];
    internal readonly HashSet<int> ProjectedCallbackBindings = [];
    internal readonly Dictionary<int, (Node Signature, Node Target)> ProjectedCallbackOptionValues = [];
    internal readonly HashSet<int> AbsentCallbackChoices = [];
    internal readonly HashSet<int> IgnoredCallbackArrows = [];
    internal readonly HashSet<int> ComparedCallbackCalls = [];
    internal readonly HashSet<int> CallbackBooleanLocals = [];
    internal readonly Dictionary<int, Node[]> IgnoredCallbackParameters = [];
    internal readonly Dictionary<int, int[]> IgnoredCallbackParameterTypes = [];
    internal readonly HashSet<int> InactiveWrapperCreations = [];
    internal readonly HashSet<int> InactiveWrapperCalls = [];
}

internal sealed partial class MlirPlainClasses
{
    internal sealed record CallbackProjection(int Alias, int Read, Dictionary<int, int> Values,
        Dictionary<int, bool> Options, bool RequiresDelegate = false);

    internal sealed record CallbackGroup(int Parameter, int[] Calls, Dictionary<int, MlirLexicalBinding> Bindings,
        Node[] Targets, CallbackProjection Projection = null, bool ReturnsVoid = false,
        Dictionary<int, Node> NamedArguments = null, Dictionary<int, int> BooleanResults = null,
        Dictionary<int, int> SupplierParameters = null,
        Dictionary<int, PrimitiveUse> PrimitiveParameters = null,
        Dictionary<int, Node[]> IgnoredParameters = null,
        HashSet<int> UndefinedBooleanTargets = null)
    {
        internal bool PresenceOnly => Projection is { RequiresDelegate: false } && Targets.Length == 1;

        internal void Select(MlirCapturePlan captures)
        {
            static void Add<T>(Dictionary<int, T> values, int key, T value)
            {
                if (!values.TryAdd(key, value) && !EqualityComparer<T>.Default.Equals(values[key], value))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. Conflicting callback plans share a value.");
            }
            static void AddParameters(Dictionary<int, Node[]> values, int key, Node[] parameters)
            {
                if (!values.TryAdd(key, parameters) && !values[key].SequenceEqual(parameters))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. Conflicting callback plans share parameters.");
            }
            var signature = Targets[0];
            if (Projection == null) Add(captures.TypedCallbackBindings, Parameter, signature);
            else
            {
                bool direct = PresenceOnly;
                var targets = Targets.ToDictionary(target => target.symbol);
                captures.ProjectedCallbackArguments.Add(Parameter);
                SelectOptionBinding(Parameter);
                if (Projection.Alias != 0)
                {
                    SelectOptionBinding(Projection.Alias);
                    captures.ProjectedCallbackReads.Add(Projection.Read);
                }
                foreach (var (expression, target) in Projection.Values)
                    if (!Bindings.ContainsKey(target))
                        Add(captures.ProjectedCallbackOptionValues, expression, (direct ? default : signature, targets.GetValueOrDefault(target)));
                foreach (var (symbol, isStatic) in Projection.Options)
                {
                    SelectOptionBinding(symbol);
                    if (!isStatic) continue;
                    if (direct) Add(captures.StaticBindings, symbol, "i1");
                    else captures.StaticCallbacks.Add(symbol);
                    captures.Captured.Remove(symbol);
                }

                void SelectOptionBinding(int symbol)
                {
                    if (direct) captures.ProjectedCallbackBindings.Add(symbol);
                    else Add(captures.TypedCallbackBindings, symbol, signature);
                }
            }
            if (NamedArguments != null)
                foreach (var (expression, target) in NamedArguments)
                    Add(captures.ProjectedCallbackOptionValues, expression, (signature, target));
            if (BooleanResults != null)
                foreach (var (call, local) in BooleanResults)
                {
                    captures.ComparedCallbackCalls.Add(call);
                    if (local != 0) captures.CallbackBooleanLocals.Add(local);
                }
            if (IgnoredParameters != null)
                foreach (var (symbol, parameters) in IgnoredParameters)
                    AddParameters(captures.IgnoredCallbackParameters, symbol, parameters);
            if (UndefinedBooleanTargets != null)
                foreach (int symbol in UndefinedBooleanTargets)
                    Add(captures.ClosedScalarReturns, symbol, "i1");
            foreach (int call in Calls)
            {
                Add(captures.TypedCallbackCalls, call, signature);
                if (Targets.Length == 1 && !captures.CallbackReceiverBindings.ContainsKey(signature.symbol) &&
                    !captures.VisitorStateCallbacks.Contains(signature.symbol))
                    captures.DirectCallbackCalls.Add(call);
            }
            foreach (var target in Targets)
            {
                captures.TypedCallbackTargets.Add(target.symbol);
                if (ReturnsVoid) captures.VoidCallbackTargets.Add(target.symbol);
                // Every reference to this root is a proved callback argument.
                if ((Projection != null || NamedArguments != null) && captures.RootFunctions.ContainsKey(target.symbol))
                    captures.Captured.Remove(target.symbol);
            }
            foreach (var (symbol, binding) in Bindings)
            {
                Add(captures.TypedCallbackBindings, symbol, signature);
                if (binding.Scope != 0) continue;
                captures.StaticCallbacks.Add(symbol);
                captures.Captured.Remove(symbol);
            }
        }
    }

    internal readonly record struct RootCallSites(Node Function, int[] Calls, int[][] Arguments);

    static int[] ConstructorArguments(Compiler c, int first, int emptyOptions) =>
        emptyOptions != 0 ? [emptyOptions, first] : CallbackNodes(c, first).ToArray();

    internal IEnumerable<RootCallSites> ClosedClassCallSites(Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, int[] incoming, bool supportsRecordPatterns = false, bool supportsListDefaults = false)
    {
        var calls = ClassMethodCalls.Select(call => KeyValuePair.Create(call, Calls[call])).Concat(StaticCallTargets());
        return ClosedClassCallSites(c, captures, names, incoming, calls, ClassMethodCalls.Contains,
            supportsRecordPatterns, supportsListDefaults);
    }

    static IEnumerable<RootCallSites> ClosedClassCallSites(Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, int[] incoming, IEnumerable<KeyValuePair<int, int>> calls,
        Func<int, bool> instanceCall, bool supportsRecordPatterns = false, bool supportsListDefaults = false)
    {
        foreach (var group in calls.ToLookup(call => call.Value, call => call.Key))
        {
            var function = get_node(get_symbol(group.Key, c).function, c);
            if (function.right != 0 || function.internal_continuation) continue;
            int first = function.fourth == 0 ? function.children : get_node(function.fourth, c).next;
            var references = group.Select(call => get_node(call, c).left);
            bool SupportedDefault(Node parameter) => DefaultMethodOptions(parameter, c) || ScalarLiteralDefault(parameter, c) ||
                supportsListDefaults && EmptyArrayDefault(parameter, c);
            if (OrdinaryCallSites(c, captures, group.Key, function with { children = first }, names, incoming,
                canOmit: parameter => CanOmitMethodParameter(parameter, c) || SupportedDefault(parameter),
                supportsDefault: SupportedDefault, references: references, supportsRecordPatterns: supportsRecordPatterns,
                allowSurplus: group.All(instanceCall) && CanDiscardSurplusMethodArguments(function, c)) is {} sites)
                yield return sites;
        }
    }

    internal IEnumerable<RootCallSites> ClosedConstructorCallSites(Compiler c, Func<int, bool> includesParameter)
    {
        foreach (var group in Constructions.Where(entry => entry.Value.Body != 0).ToLookup(entry => entry.Value.Body))
        {
            var constructor = get_node(get_symbol(group.Key, c).function, c);
            int firstParameter = get_node(constructor.fourth, c).next;
            var parameters = CallbackNodes(c, firstParameter).ToArray();
            if (!parameters.Any(includesParameter)) continue;
            var sites = group.Select(entry => entry.Key).ToArray();
            var arguments = sites.Select(site =>
            {
                var actuals = ConstructorArguments(c, get_node(site, c).children, Constructions[site].CallbackFirstOptions);
                // Class selection already rejected excess arguments.
                if (actuals.Length < parameters.Length) Array.Resize(ref actuals, parameters.Length);
                return actuals;
            }).ToArray();
            yield return new(constructor with { children = firstParameter }, sites, arguments);
        }
    }

    internal static IEnumerable<RootCallSites> FindRootCallSites(Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, int> functionValues, int[] incoming,
        Func<Node, bool> canOmit = null, Func<Node, bool> supportsDefault = null, bool includeFixedFunctionFields = false,
        bool supportsRecordPatterns = false)
    {
        foreach (var sites in captures.ModuleArrows.Values) yield return sites;
        foreach (var sites in captures.ImmediateArrows.Values) yield return sites;
        foreach (var (symbol, function) in captures.RootFunctions)
        {
            if (function.right != 0 || function.fourth != 0 || function.internal_continuation ||
                captures.WrittenFunctions.Contains(symbol) ||
                functionValues.Contains(symbol)) continue;
            var references = captures.ModuleFunctionAliasCalls.TryGetValue(symbol, out var calls)
                ? calls.Select(call => get_node(call, c).left) : null;
            if (includeFixedFunctionFields &&
                captures.PlainClasses.FixedFunctionFieldReferences.TryGetValue(symbol, out var fieldReferences))
                references = fieldReferences;
            if (OrdinaryCallSites(c, captures, symbol, function, names, incoming, canOmit, supportsDefault, references,
                supportsRecordPatterns) is {} sites)
                yield return sites;
        }
    }

    internal static RootCallSites? OrdinaryCallSites(Compiler c, MlirCapturePlan captures, int binding, Node function,
        ILookup<int, int> names, int[] incoming, Func<Node, bool> canOmit = null, Func<Node, bool> supportsDefault = null,
        IEnumerable<int> references = null, bool supportsRecordPatterns = false, bool allowSurplus = false)
    {
        Node N(int id) => get_node(id, c);
        var parameters = CallbackNodes(c, function.children).ToArray();
        if (!parameters.All(id => OrdinaryForwardingParameter(N(id)) ||
            captures.EmptyOptionParameters.Contains(N(id).symbol) || supportsDefault?.Invoke(N(id)) == true ||
            supportsRecordPatterns && RecordPatternParameter(N(id), c))) return null;
        var sites = new List<int[]>();
        var callIds = new List<int>();
        foreach (int name in references ?? names[binding])
        {
            if (captures.IsOmittedStackCaptureRead(name) || captures.InEarlyDeadBranch(name, c, incoming)) continue;
            int id = captures.Parents.at(name);
            var call = id != 0 ? N(id) : default;
            if (incoming[name] != 1 || id == 0 || incoming[id] > 1 || call.kind != NodeKind.Call ||
                call.left != name || call.right != 0 || call.third != 0 || call.fourth != 0) return null;
            var arguments = CallbackNodes(c, call.children).ToArray();
            if ((arguments.Length > parameters.Length && !allowSurplus) ||
                arguments.Any(arg => N(arg).kind == NodeKind.Spread)) return null;
            // The caller may prove another ABI that can carry a missing argument.
            for (int index = arguments.Length; index < parameters.Length; index++)
            {
                var parameter = N(parameters[index]);
                if (!parameter.constant || !(parameter.type != 0 && get_type(parameter.type, c).kind == TypeKind.Number ||
                    captures.EmptyOptionParameters.Contains(parameter.symbol) || OptionalRecordCandidate(parameter, c) ||
                    canOmit?.Invoke(parameter) == true))
                    return null;
            }
            if (arguments.Length != parameters.Length) Array.Resize(ref arguments, parameters.Length);
            sites.Add(arguments);
            callIds.Add(id);
        }
        return sites.Count == 0 ? null : new(function, callIds.ToArray(), sites.ToArray());
    }

    internal static bool OptionalRecordCandidate(Node parameter, Compiler c) =>
        parameter.constant && OrdinaryForwardingParameter(parameter) && parameter.type != 0 &&
        get_type(parameter.type, c).kind is TypeKind.Any or TypeKind.Shape;

    internal static bool OrdinaryDefaultParameter(Node parameter) =>
        parameter.left != 0 && parameter.constant && OrdinaryForwardingParameter(parameter with { left = 0 });

    internal static bool ScalarLiteralDefault(Node parameter, Compiler c) =>
        OrdinaryDefaultParameter(parameter) && parameter.type != 0 &&
        (get_type(parameter.type, c).kind, get_node(parameter.left, c).kind) is
            (TypeKind.Number, NodeKind.Number) or (TypeKind.Boolean, NodeKind.Boolean);

    internal static IEnumerable<int> CallbackNodes(Compiler c, int first)
    {
        for (int id = first; id != 0; id = get_node(id, c).next) yield return id;
    }

    static Node InlineCallback(int value, Compiler c, ILookup<int, int> names,
        ILookup<int, int> functionValues, int[] incoming)
    {
        var expression = get_node(value, c);
        if (incoming[value] != 1 || expression is not { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0,
            constant: false, right: 0, third: 0, fourth: 0, children: 0 } ||
            functionValues[expression.symbol].Count() != 1 || names.Contains(expression.symbol) ||
            expression.left != get_symbol(expression.symbol, c).function) return default;
        var target = get_node(expression.left, c);
        return target.symbol == expression.symbol ? target : default;
    }

    internal static List<CallbackGroup> FindCallbacks(Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, int> functionValues, int[] incoming,
        HashSet<int> moduleDeclarations, IEnumerable<RootCallSites> directCalls, bool regexResults = false,
        IReadOnlySet<int> closureCaptures = null,
        IReadOnlyDictionary<int, (int Condition, int Arm)> guardedCreations = null,
        IReadOnlySet<int> discardedReturns = null,
        IReadOnlyDictionary<int, int[]> callbackFieldActuals = null,
        IReadOnlySet<int> suppliers = null, IReadOnlySet<int> primitiveArguments = null,
        IReadOnlyDictionary<(int Argument, int Formal), string> routedScalars = null,
        IReadOnlyDictionary<int, int> inspectorInputs = null, bool includeTypedTargets = false)
    {
        var groups = new List<CallbackGroup>();
        Node N(int id) => get_node(id, c);
        IEnumerable<int> Nodes(int first) => CallbackNodes(c, first);
        bool ExactCall(int id, int target) => id != 0 && incoming[id] <= 1 && incoming[target] == 1 &&
            N(id) is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call && call.left == target;
        var declarations = captures.Declarations.ToLookup(p => p.Value.Storage.symbol);
        var fieldInitializers = callbackFieldActuals?.Values.SelectMany(fields => fields).ToHashSet();
        HashSet<int> valueReturningFunctions = null;

        foreach (var (helper, _, sites) in directCalls)
        {
            int ordinal = -1;
            foreach (int entry in Nodes(helper.children))
            {
                ordinal++;
                int parameter = N(entry).symbol;
                if (captures.Captured.Contains(parameter) && closureCaptures?.Contains(parameter) != true ||
                    !includeTypedTargets && captures.TypedCallbackBindings.ContainsKey(parameter) ||
                    captures.ProjectedCallbackBindings.Contains(parameter) ||
                    declarations[parameter].Count() != 1) continue;
                var uses = names[parameter].ToArray();
                if (uses.Length == 0) continue;
                var calls = uses.Select(captures.Parents.at).ToArray();
                var argumentIds = sites.Select(site => site[ordinal]).ToHashSet();
                CallbackProjection projection = null;
                if (!uses.Zip(calls).All(pair => ExactCall(pair.Second, pair.First)))
                {
                    if (regexResults ||
                        (ProjectGuardedParameter(N(entry), uses, argumentIds) ??
                         (closureCaptures == null ? ProjectOption(N(entry), uses, argumentIds) : null))
                        is not {} option) continue;
                    (projection, calls, argumentIds) = option;
                }
                var bindings = new Dictionary<int, MlirLexicalBinding>();
                var targets = new Dictionary<int, Node>();
                var routedTargets = routedScalars != null && projection is { RequiresDelegate: true }
                    ? new List<(int Argument, Node Target, Node[] Formals)>() : null;
                Dictionary<int, Node> namedArguments = null;
                TypeKind[] signature = null;
                Node signatureTarget = default;
                TypeKind resultKind = TypeKind.Void;
                Dictionary<int, int> supplierParameters = null;
                Dictionary<int, PrimitiveUse> primitiveParameters = null;
                bool discardedResults = (projection == null || projection.Alias == 0) && !regexResults && calls.All(call =>
                    IsDiscardedExpression(call, c, captures, incoming, discardedReturns));
                var booleanResults = !discardedResults && !regexResults && closureCaptures != null
                    ? ComparedBooleanResults(calls) : null;
                bool joinBooleanResults = routedTargets != null && (discardedResults || booleanResults != null);
                HashSet<int> voidTargets = null;
                if (!argumentIds.All(IncludeTarget)) continue;
                if (bindings.Keys.Any(binding => !names[binding].All(argumentIds.Contains))) continue;
                if (calls.Any(call => Nodes(N(call).children).Count() < signature.Length ||
                    Nodes(N(call).children).Any(arg => N(arg).kind == NodeKind.Spread))) continue;
                if (routedTargets != null && !UnifyPrimitiveParameters()) continue;
                var undefinedBooleanTargets = resultKind == TypeKind.Boolean ? voidTargets : null;
                if (undefinedBooleanTargets != null && undefinedBooleanTargets.Any(symbol =>
                    !MlirCapturePlan.HasOnlyBareReturns(targets[symbol].left, c) ||
                    captures.VoidDirectArrows.Contains(symbol) || captures.PlainClasses.VoidFunctions.Contains(symbol) ||
                    captures.ClosedScalarReturns.ContainsKey(symbol))) continue;
                var orderedTargets = targets.Values.Prepend(signatureTarget).DistinctBy(target => target.symbol).ToArray();
                Dictionary<int, Node[]> ignored = null;
                if (routedTargets != null)
                {
                    var longest = Nodes(signatureTarget.children).Select(N).ToArray();
                    foreach (var (_, target, formals) in routedTargets)
                        if (formals.Length < longest.Length)
                            (ignored ??= []).TryAdd(target.symbol, longest[formals.Length..]);
                }
                groups.Add(new(parameter, calls, bindings, orderedTargets, projection,
                    resultKind == TypeKind.Void, namedArguments,
                    resultKind is TypeKind.Void or TypeKind.Boolean ? booleanResults : null, supplierParameters,
                    primitiveParameters, ignored, undefinedBooleanTargets));

                bool IncludeTarget(int argument)
                {
                    if (argument == 0 || incoming[argument] != 1) return false;
                    int value = argument;
                    var actual = N(argument);
                    if (actual.kind == NodeKind.Name)
                    {
                        if (!regexResults && captures.RootFunctions.TryGetValue(actual.symbol, out var root))
                        {
                            if (captures.WrittenFunctions.Contains(root.symbol) || declarations.Contains(root.symbol) ||
                                functionValues.Contains(root.symbol) || !names[root.symbol].All(argumentIds.Contains) ||
                                !IncludeFunction(root, argument)) return false;
                            if (projection == null) (namedArguments ??= []).Add(argument, root);
                            return true;
                        }
                        if (projection != null &&
                            (!projection.RequiresDelegate || fieldInitializers?.Contains(argument) != true)) return false;
                        var definitions = declarations[actual.symbol];
                        if (definitions.Count() != 1) return false;
                        var (id, binding) = definitions.Single();
                        var source = binding.Source;
                        if (binding.IsVar || binding.IsParameter || source.kind != NodeKind.Variable ||
                            !source.constant || source.left == 0 || source.fourth != 0 ||
                            (binding.Scope == 0 ? !moduleDeclarations.Contains(id) : captures.Captured.Contains(actual.symbol)))
                            return false;
                        if (projection != null && (source.right != 0 || source.third != 0 || source.children != 0 ||
                            binding.Scope != 0 && (CallbackOwner(id, c, captures) != CallbackOwner(argument, c, captures) ||
                                !captures.BindingPrecedes(id, argument, incoming, c))))
                            return false;
                        bindings.TryAdd(actual.symbol, binding);
                        value = source.left;
                    }
                    else if (actual.kind != NodeKind.FunctionValue) return false;
                    var target = InlineCallback(value, c, names, functionValues, incoming);
                    return target.symbol != 0 && IncludeFunction(target, argument);
                }

                bool IncludeFunction(Node target, int argument)
                {
                    bool ordinaryPrototype = !regexResults && captures.RootFunctions.ContainsKey(target.symbol) &&
                        target.third != 0 && N(target.third) is { kind: NodeKind.Undefined } marker &&
                        is_text(get_token(marker.token, c).text, "function prototype", c);
                    if (target.kind != NodeKind.Function || target.left == 0 ||
                        target.right != 0 || target.third != 0 && !ordinaryPrototype ||
                        target.fourth != 0 || target.internal_continuation ||
                        !includeTypedTargets && captures.TypedCallbackTargets.Contains(target.symbol) ||
                        captures.TypedClosures.ContainsKey(target.symbol) ||
                        captures.LoopClosureSnapshots.ContainsKey(target.symbol) ||
                        captures.IgnoredCallbackParameters.ContainsKey(target.symbol))
                        return false;
                    var parameters = Nodes(target.children).Select(N).ToArray();
                    if (parameters.Length > 16 || parameters.Any(p => p.constant || !OrdinaryForwardingParameter(p)))
                        return false;
                    var types = parameters.Select(p => get_type(p.type, c).kind).ToArray();
                    var output = get_type(target.type, c).kind;
                    if (output is TypeKind.Any or TypeKind.Void)
                    {
                        // Contextual void can hide an actual return value.
                        output = (discardedResults || booleanResults != null) && !ReturnsValue(target)
                            ? TypeKind.Void : TypeKind.Shape;
                    }
                    if (output is not (TypeKind.Number or TypeKind.Boolean or TypeKind.String or TypeKind.Shape or TypeKind.Void) &&
                        !(regexResults && output == TypeKind.RegExp))
                        return false;
                    for (int position = 0; position < parameters.Length; position++)
                    {
                        if (types[position] is TypeKind.Shape or TypeKind.Number or TypeKind.Boolean or TypeKind.String)
                            continue;
                        var formal = parameters[position];
                        int index = position;
                        if (types[position] is TypeKind.Any or TypeKind.Unknown && primitiveArguments != null &&
                            declarations[formal.symbol].Count() == 1 && !captures.Captured.Contains(formal.symbol) &&
                            !captures.ClosedScalarParameters.ContainsKey(formal.symbol) &&
                            calls.All(call => N(Nodes(N(call).children).ElementAtOrDefault(index)) is
                                { kind: NodeKind.Name } supplied && primitiveArguments.Contains(supplied.symbol)) &&
                            PrimitiveCallbackReads(formal.symbol, names[formal.symbol], c, captures, incoming, inspectorInputs) is {} reads)
                        {
                            (primitiveParameters ??= []).TryAdd(formal.symbol, reads);
                            continue;
                        }
                        if (types[position] != TypeKind.Any || suppliers == null || captures.Captured.Contains(formal.symbol) ||
                            captures.TypedCallbackBindings.ContainsKey(formal.symbol) ||
                            captures.ProjectedCallbackBindings.Contains(formal.symbol))
                            return false;
                        var actuals = calls.Select(call => Nodes(N(call).children).ElementAtOrDefault(position))
                            .Distinct().ToArray();
                        if (actuals.Length != 1 || !suppliers.Contains(actuals[0]) || !names.Contains(formal.symbol) ||
                            names[formal.symbol].Any(read => !ExactCall(captures.Parents.at(read), read) ||
                                N(captures.Parents.at(read)).children != 0 ||
                                captures.TypedCallbackCalls.ContainsKey(captures.Parents.at(read)))) return false;
                        (supplierParameters ??= []).TryAdd(formal.symbol, actuals[0]);
                    }
                    if (regexResults && (output != TypeKind.RegExp || types.Contains(TypeKind.Shape))) return false;
                    if (signature != null)
                    {
                        if (routedTargets == null && !types.SequenceEqual(signature)) return false;
                        if (output != resultKind && (!joinBooleanResults || output is not (TypeKind.Void or TypeKind.Boolean) ||
                            resultKind is not (TypeKind.Void or TypeKind.Boolean))) return false;
                    }
                    if (joinBooleanResults && output == TypeKind.Void) (voidTargets ??= []).Add(target.symbol);
                    if (signature == null || output != TypeKind.Void) resultKind = output;
                    if (signature == null || types.Length > signature.Length)
                    {
                        signature = types;
                        signatureTarget = target;
                    }
                    routedTargets?.Add((argument, target, parameters));
                    targets.TryAdd(target.symbol, target);
                    return true;
                }

                bool UnifyPrimitiveParameters()
                {
                    var routes = routedTargets.Select(route =>
                        (route.Argument, Owner: get_symbol(route.Target.symbol, c).function,
                            route.Formals)).ToArray();
                    for (int position = 0; position < signature.Length; position++)
                    {
                        int index = position;
                        var parameters = routes.Where(route => index < route.Formals.Length)
                            .Select(route => (route.Argument, route.Owner, Formal: route.Formals[index])).ToArray();
                        int primitiveCount = parameters.Count(route => primitiveParameters?.ContainsKey(route.Formal.symbol) == true);
                        if (primitiveCount == parameters.Length ||
                            primitiveCount == 0 && parameters.All(route => get_type(route.Formal.type, c).kind == signature[index]))
                            continue;

                        var supplied = calls.Select(call => N(Nodes(N(call).children).ElementAt(index))).ToArray();
                        int wrapperFormal = supplied[0].symbol;
                        if (primitiveArguments?.Contains(wrapperFormal) != true ||
                            supplied.Any(actual => actual.kind != NodeKind.Name || actual.symbol != wrapperFormal)) return false;
                        foreach (var (argument, targetOwner, formal) in parameters)
                        {
                            var kind = get_type(formal.type, c).kind;
                            if (kind is TypeKind.Any or TypeKind.Unknown && primitiveParameters?.ContainsKey(formal.symbol) == true)
                                continue;
                            var storage = kind switch
                            {
                                TypeKind.Number => "!tsnet.number",
                                TypeKind.String => "!tsnet.optional_string",
                                TypeKind.Boolean => "!tsnet.optional_boolean",
                                _ => null
                            };
                            if (storage == null || routedScalars.GetValueOrDefault((argument, wrapperFormal)) != storage ||
                                declarations[formal.symbol].Count() != 1 || captures.Captured.Contains(formal.symbol) ||
                                captures.ClosedScalarParameters.ContainsKey(formal.symbol)) return false;
                            var reads = names[formal.symbol];
                            if (!reads.All(read => incoming[read] == 1 && ReadOnlyUse(read, c, captures.Parents) &&
                                CallbackOwner(read, c, captures) == targetOwner)) return false;
                            (primitiveParameters ??= []).TryAdd(formal.symbol, new(reads.ToDictionary(read => read, _ => kind), [],
                                MayBeUndefined: true));
                        }
                    }
                    return true;
                }
            }
        }
        return groups;

        Dictionary<int, int> ComparedBooleanResults(int[] calls)
        {
            var observed = new Dictionary<int, int>();
            foreach (int call in calls)
            {
                if (IsDiscardedExpression(call, c, captures, incoming, discardedReturns)) continue;
                if (IsBooleanComparison(call))
                {
                    observed.Add(call, 0);
                    continue;
                }
                int declaration = captures.Parents.at(call);
                if (incoming[call] != 1 || incoming[declaration] != 1 ||
                    !captures.Declarations.TryGetValue(declaration, out var binding) ||
                    binding.IsVar || binding.IsParameter || binding.Scope == 0 ||
                    binding.Source is not { kind: NodeKind.Variable, right: 0, third: 0, fourth: 0 } local ||
                    local.left != call || captures.Captured.Contains(local.symbol) ||
                    declarations[local.symbol].Count() != 1 || !names.Contains(local.symbol) ||
                    !names[local.symbol].All(read => IsBooleanComparison(read) &&
                        captures.BindingPrecedes(declaration, read, incoming, c))) return null;
                observed.Add(call, local.symbol);
            }
            return observed.Count == 0 ? null : observed;
        }

        bool IsBooleanComparison(int value)
        {
            int parent = captures.Parents.at(value);
            if (parent == 0 || incoming[value] != 1 || incoming[parent] != 1 ||
                N(parent) is not { kind: NodeKind.Binary, third: 0, fourth: 0, children: 0 } comparison)
                return false;
            int other = comparison.left == value ? comparison.right : comparison.right == value ? comparison.left : 0;
            int op = get_token(comparison.token, c).text;
            return other != 0 && N(other).kind == NodeKind.Boolean &&
                (is_text(op, "===", c) || is_text(op, "!==", c));
        }

        bool ReturnsValue(Node function)
        {
            valueReturningFunctions ??= ValueReturningFunctions(c, captures);
            return valueReturningFunctions.Contains(get_symbol(function.symbol, c).function);
        }

        (CallbackProjection Projection, int[] Calls, HashSet<int> Arguments)? ProjectGuardedParameter(
            Node parameter, int[] reads, HashSet<int> actuals)
        {
            if (!OptionalRecordCandidate(parameter, c)) return null;
            var creation = guardedCreations?.GetValueOrDefault(parameter.symbol) ?? default;
            var calls = new List<int>();
            foreach (int read in reads)
            {
                if (incoming[read] != 1) return null;
                int parent = captures.Parents.at(read);
                if (N(parent) is { kind: NodeKind.If } test && test.left == read &&
                    incoming[parent] == 1) continue;
                if (parent != 0 && parent == creation.Condition && N(parent).left == read) continue;
                if (!ExactCall(parent, read) || !Guarded(parent)) return null;
                calls.Add(parent);
            }
            if (calls.Count == 0) return null;
            var values = new Dictionary<int, int>();
            var arguments = new HashSet<int>();
            bool requiresDelegate = false;
            foreach (int actual in actuals)
            {
                if (actual == 0) continue;
                if (callbackFieldActuals?.TryGetValue(actual, out var fieldActuals) == true)
                {
                    requiresDelegate = true;
                    if (!fieldActuals.All(AddValue)) return null;
                    continue;
                }
                if (!AddValue(actual)) return null;
            }
            return arguments.Count == 0 ? null : (new(0, 0, values, [], requiresDelegate), calls.ToArray(), arguments);

            bool AddValue(int expression)
            {
                if (incoming[expression] != 1) return false;
                if (MlirCapturePlan.IsExplicitUndefined(expression, c))
                {
                    values.TryAdd(expression, 0);
                    return true;
                }
                var value = N(expression);
                if (value.kind is not (NodeKind.Name or NodeKind.FunctionValue) || value.symbol == 0) return false;
                values.TryAdd(expression, value.symbol);
                arguments.Add(expression);
                return true;
            }

            bool Guarded(int call)
            {
                for (int child = call, parent = captures.Parents.at(child); parent != 0;
                     child = parent, parent = captures.Parents.at(child))
                {
                    if (incoming[parent] != 1) return false;
                    var test = N(parent);
                    if (test.kind == NodeKind.Function) return parent == creation.Arm;
                    if (test.kind == NodeKind.If && test.right == child &&
                        N(test.left) is { kind: NodeKind.Name } condition && condition.symbol == parameter.symbol)
                        return true;
                }
                return false;
            }
        }

        (CallbackProjection Projection, int[] Calls, HashSet<int> Arguments)? ProjectOption(
            Node parameter, int[] reads, HashSet<int> actuals)
        {
            if (!OptionalRecordCandidate(parameter, c) || reads.Length != 2 ||
                reads.Any(id => incoming[id] != 1)) return null;
            int property = captures.Parents.at(reads[0]);
            int read = captures.Parents.at(reads[1]);
            if (N(property).kind != NodeKind.Property) (property, read) = (read, property);
            var member = N(property);
            var guard = N(read);
            if (member is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                InheritedObjectProperty(member.name, c) ||
                guard.kind != NodeKind.Binary || guard.right != property ||
                N(guard.left) is not { kind: NodeKind.Name } input || input.symbol != parameter.symbol ||
                N(member.left).symbol != parameter.symbol || !is_text(get_token(guard.token, c).text, "&&", c) ||
                incoming[property] != 1 || incoming[read] != 1) return null;
            int binding = captures.Parents.at(read);
            if (!captures.Declarations.TryGetValue(binding, out var lexical) || lexical.IsParameter || lexical.IsVar ||
                lexical.Source is not { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } local ||
                local.left != read || declarations[local.symbol].Count() != 1 ||
                captures.Captured.Contains(local.symbol)) return null;

            var calls = new List<int>();
            foreach (int use in names[local.symbol])
            {
                if (!captures.BindingPrecedes(binding, use, incoming, c)) return null;
                int parent = captures.Parents.at(use);
                if (NegatesAlias(N(parent)) && N(parent).left == use) continue;
                if (!ExactCall(parent, use)) return null;
                var test = N(captures.Parents.at(parent));
                // The argument and callback are evaluated only when the option is supplied.
                if (test.kind != NodeKind.Binary || test.right != parent ||
                    !is_text(get_token(test.token, c).text, "||", c) || !NegatesAlias(N(test.left))) return null;
                calls.Add(parent);
            }
            if (calls.Count == 0) return null;

            var values = new Dictionary<int, int>();
            var arguments = new HashSet<int>();
            var options = new Dictionary<int, bool>();
            foreach (int actual in actuals)
            {
                if (actual == 0) continue;
                if (incoming[actual] != 1) return null;
                if (N(actual) is { kind: NodeKind.Name } option)
                {
                    if (declarations[option.symbol].Count() != 1 || captures.HasStaticBinding(option.symbol) ||
                        !names[option.symbol].All(actuals.Contains)) return null;
                    var (declaration, optionBinding) = declarations[option.symbol].Single();
                    if (optionBinding.IsParameter || optionBinding.IsVar || optionBinding.Source is not
                        { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0, constant: true } source ||
                        incoming[source.left] != 1) return null;
                    bool isStatic = optionBinding.Scope == 0;
                    if (isStatic ? !moduleDeclarations.Contains(declaration) :
                        captures.Captured.Contains(option.symbol) || !captures.BindingPrecedes(declaration, actual, incoming, c))
                        return null;
                    if (options.TryAdd(option.symbol, isStatic) && !AddOptionValue(source.left)) return null;
                }
                else if (!AddOptionValue(actual)) return null;
            }
            return arguments.Count != 0 ? (new(local.symbol, read, values, options), calls.ToArray(), arguments) : null;

            bool AddOptionValue(int expression)
            {
                if (incoming[expression] != 1) return false;
                var literal = N(expression);
                if (literal is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 })
                    return incoming[literal.left] == 1 && AddOptionValue(literal.right) && AddOptionValue(literal.third);
                if (MlirCapturePlan.IsExplicitUndefined(expression, c))
                {
                    values.Add(expression, 0);
                    return true;
                }
                if (literal is not
                    { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false }) return false;
                if (literal.children == 0)
                {
                    values.Add(expression, 0);
                    return true;
                }
                var field = N(literal.children);
                if (incoming[literal.children] != 1 || field is not { kind: NodeKind.Property, left: not 0, next: 0,
                    right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                    field.name != member.name || N(field.left).kind is not (NodeKind.FunctionValue or NodeKind.Name)) return false;
                values.Add(expression, N(field.left).symbol);
                arguments.Add(field.left);
                return true;
            }

            bool NegatesAlias(Node node) => node.kind == NodeKind.Unary &&
                is_text(get_token(node.token, c).text, "!", c) &&
                N(node.left) is { kind: NodeKind.Name } name && name.symbol == local.symbol;
        }
    }

    internal static bool IsDiscardedExpression(int id, Compiler c, MlirCapturePlan captures, int[] incoming,
        IReadOnlySet<int> discardedReturns = null)
    {
        for (int parent = captures.Parents.at(id); parent != 0; id = parent, parent = captures.Parents.at(parent))
        {
            if (incoming[id] != 1 || incoming[parent] != 1) return false;
            var node = get_node(parent, c);
            if (node.kind == NodeKind.Expression && node.left == id) return true;
            if (node.kind == NodeKind.Return && node.left == id && discardedReturns != null)
            {
                int owner = captures.Parents.at(parent);
                while (owner != 0 && get_node(owner, c).kind != NodeKind.Function) owner = captures.Parents.at(owner);
                return discardedReturns.Contains(owner);
            }
            if (node.kind == NodeKind.Conditional && (node.right == id || node.third == id) ||
                node.kind == NodeKind.Undefined && node.left == id) continue;
            if (node.kind != NodeKind.Binary || node.right != id) return false;
            int op = get_token(node.token, c).text;
            if (!is_text(op, "&&", c) && !is_text(op, "||", c)) return false;
        }
        return false;
    }

    internal static HashSet<int> ValueReturningFunctions(Compiler c, MlirCapturePlan captures)
    {
        int[] incoming = captures.KnownBranches.Count == 0 ? null : RecordIncomingEdges(c);
        return Enumerable.Range(1, c.node_store.count())
            .Where(id => get_node(id, c) is { kind: NodeKind.Return, left: not 0 } &&
                (incoming == null || !captures.InDeadBranch(id, c, incoming)))
            .Select(id =>
            {
                int owner = captures.Parents.at(id);
                while (owner != 0 && get_node(owner, c).kind != NodeKind.Function) owner = captures.Parents.at(owner);
                return owner;
            }).ToHashSet();
    }
}
