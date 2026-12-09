using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> TypedCallbackTargets = [];
    internal readonly Dictionary<int, Node> TypedCallbackBindings = [];
    internal readonly Dictionary<int, Node> TypedCallbackCalls = [];
    internal readonly HashSet<int> DirectCallbackCalls = [];
    internal readonly HashSet<int> StaticCallbacks = [];
}

internal sealed partial class MlirPlainClasses
{
    internal sealed record CallbackGroup(int Parameter, int[] Calls, Dictionary<int, MlirLexicalBinding> Bindings, Node[] Targets)
    {
        internal void Select(MlirCapturePlan captures)
        {
            var signature = Targets[0];
            captures.TypedCallbackBindings.Add(Parameter, signature);
            foreach (int call in Calls)
            {
                captures.TypedCallbackCalls.Add(call, signature);
                if (Targets.Length == 1) captures.DirectCallbackCalls.Add(call);
            }
            foreach (var target in Targets) captures.TypedCallbackTargets.Add(target.symbol);
            foreach (var (symbol, binding) in Bindings)
            {
                captures.TypedCallbackBindings.Add(symbol, signature);
                if (binding.Scope != 0) continue;
                captures.StaticCallbacks.Add(symbol);
                captures.Captured.Remove(symbol);
            }
        }
    }

    internal readonly record struct RootCallSites(Node Function, int[] Calls, int[][] Arguments);

    internal static IEnumerable<RootCallSites> FindRootCallSites(Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, int> functionValues, int[] incoming,
        Func<Node, bool> canOmit = null, Func<Node, bool> supportsDefault = null)
    {
        foreach (var sites in captures.ModuleArrows.Values) yield return sites;
        foreach (var sites in captures.ImmediateArrows.Values) yield return sites;
        foreach (var (symbol, function) in captures.RootFunctions)
        {
            if (function.right != 0 || function.fourth != 0 || function.internal_continuation ||
                captures.Captured.Contains(symbol) || captures.WrittenFunctions.Contains(symbol) ||
                functionValues.Contains(symbol)) continue;
            if (OrdinaryCallSites(c, captures, symbol, function, names, incoming, canOmit, supportsDefault) is {} sites)
                yield return sites;
        }
    }

    internal static RootCallSites? OrdinaryCallSites(Compiler c, MlirCapturePlan captures, int binding, Node function,
        ILookup<int, int> names, int[] incoming, Func<Node, bool> canOmit = null, Func<Node, bool> supportsDefault = null)
    {
        Node N(int id) => get_node(id, c);
        var parameters = CallbackNodes(c, function.children).ToArray();
        if (!parameters.All(id => OrdinaryForwardingParameter(N(id)) || supportsDefault?.Invoke(N(id)) == true)) return null;
        var sites = new List<int[]>();
        var callIds = new List<int>();
        foreach (int name in names[binding])
        {
            if (captures.IsOmittedStackCaptureRead(name)) continue;
            int id = captures.Parents.at(name);
            var call = id != 0 ? N(id) : default;
            if (incoming[name] != 1 || id == 0 || incoming[id] > 1 || call.kind != NodeKind.Call ||
                call.left != name || call.right != 0 || call.third != 0 || call.fourth != 0) return null;
            var arguments = CallbackNodes(c, call.children).ToArray();
            if (arguments.Length > parameters.Length || arguments.Any(arg => N(arg).kind == NodeKind.Spread)) return null;
            // The caller may prove another ABI that can carry a missing argument.
            for (int index = arguments.Length; index < parameters.Length; index++)
            {
                var parameter = N(parameters[index]);
                if (!parameter.constant || !(parameter.type != 0 && get_type(parameter.type, c).kind == TypeKind.Number ||
                    OptionalRecordCandidate(parameter, c) || canOmit?.Invoke(parameter) == true))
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

    static IEnumerable<int> CallbackNodes(Compiler c, int first)
    {
        for (int id = first; id != 0; id = get_node(id, c).next) yield return id;
    }

    internal static List<CallbackGroup> FindCallbacks(Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, int> functionValues, int[] incoming,
        HashSet<int> moduleDeclarations, IEnumerable<RootCallSites> directCalls, bool regexResults = false,
        IReadOnlySet<int> closureCaptures = null)
    {
        var groups = new List<CallbackGroup>();
        Node N(int id) => get_node(id, c);
        IEnumerable<int> Nodes(int first) => CallbackNodes(c, first);
        bool ExactCall(int id, int target) => id != 0 && incoming[id] <= 1 && incoming[target] == 1 &&
            N(id) is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call && call.left == target;
        var declarations = captures.Declarations.ToLookup(p => p.Value.Storage.symbol);

        foreach (var (helper, _, sites) in directCalls)
        {
            int ordinal = -1;
            foreach (int entry in Nodes(helper.children))
            {
                ordinal++;
                int parameter = N(entry).symbol;
                if (captures.Captured.Contains(parameter) && closureCaptures?.Contains(parameter) != true ||
                    captures.TypedCallbackBindings.ContainsKey(parameter) ||
                    declarations[parameter].Count() != 1) continue;
                var uses = names[parameter].ToArray();
                if (uses.Length == 0) continue;
                var calls = uses.Select(captures.Parents.at).ToArray();
                if (!uses.Zip(calls).All(pair => ExactCall(pair.Second, pair.First))) continue;
                var argumentIds = sites.Select(site => site[ordinal]).ToHashSet();
                var bindings = new Dictionary<int, MlirLexicalBinding>();
                var targets = new Dictionary<int, Node>();
                TypeKind[] signature = null;
                TypeKind resultKind = TypeKind.Void;
                if (!argumentIds.All(IncludeTarget)) continue;
                if (bindings.Keys.Any(binding => !names[binding].All(argumentIds.Contains))) continue;
                if (calls.Any(call => Nodes(N(call).children).Count() != signature.Length ||
                    Nodes(N(call).children).Any(arg => N(arg).kind == NodeKind.Spread))) continue;
                groups.Add(new(parameter, calls, bindings, targets.Values.ToArray()));

                bool IncludeTarget(int argument)
                {
                    if (argument == 0 || incoming[argument] != 1) return false;
                    int value = argument;
                    var actual = N(argument);
                    if (actual.kind == NodeKind.Name)
                    {
                        var definitions = declarations[actual.symbol];
                        if (definitions.Count() != 1) return false;
                        var (id, binding) = definitions.Single();
                        var source = binding.Source;
                        if (binding.IsVar || binding.IsParameter || source.kind != NodeKind.Variable ||
                            !source.constant || source.left == 0 || source.fourth != 0 ||
                            (binding.Scope == 0 ? !moduleDeclarations.Contains(id) : captures.Captured.Contains(actual.symbol)))
                            return false;
                        bindings.TryAdd(actual.symbol, binding);
                        value = source.left;
                    }
                    else if (actual.kind != NodeKind.FunctionValue) return false;
                    var functionValue = N(value);
                    if (incoming[value] != 1 || functionValue.kind != NodeKind.FunctionValue ||
                        functionValue.symbol == 0 || functionValue.left == 0 || functionValue.constant ||
                        functionValue.right != 0 || functionValue.third != 0 || functionValue.fourth != 0 || functionValue.children != 0 ||
                        functionValues[functionValue.symbol].Count() != 1 || names.Contains(functionValue.symbol) ||
                        functionValue.left != get_symbol(functionValue.symbol, c).function) return false;
                    var target = N(functionValue.left);
                    if (target.kind != NodeKind.Function || target.symbol != functionValue.symbol || target.left == 0 ||
                        target.right != 0 || target.third != 0 || target.fourth != 0 || target.internal_continuation ||
                        captures.TypedCallbackTargets.Contains(target.symbol) || captures.TypedClosures.ContainsKey(target.symbol) ||
                        captures.LoopClosureSnapshots.ContainsKey(target.symbol))
                        return false;
                    var parameters = Nodes(target.children).Select(N).ToArray();
                    if (parameters.Length > 16 || parameters.Any(p => p.constant || !OrdinaryForwardingParameter(p)))
                        return false;
                    var types = parameters.Select(p => get_type(p.type, c).kind).ToArray();
                    var output = get_type(target.type, c).kind;
                    if (output == TypeKind.Any) output = TypeKind.Shape; // The record-flow proof validates the erased result.
                    if (types.Any(type => type is not (TypeKind.Shape or TypeKind.Number or TypeKind.Boolean or TypeKind.String)) ||
                        output is not (TypeKind.Number or TypeKind.Boolean or TypeKind.String or TypeKind.Shape))
                        return false;
                    if (regexResults && (output != TypeKind.Shape || types.Contains(TypeKind.Shape))) return false;
                    if (signature == null)
                    {
                        signature = types;
                        resultKind = output;
                    }
                    else if (output != resultKind || !types.SequenceEqual(signature)) return false;
                    targets.TryAdd(target.symbol, target);
                    return true;
                }
            }
        }
        return groups;
    }
}
