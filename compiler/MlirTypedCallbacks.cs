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
    sealed record CallbackGroup(int Parameter, int[] Calls, Dictionary<int, MlirLexicalBinding> Bindings,
        Node[] Targets);

    static List<CallbackGroup> FindCallbacks(Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, int> functionValues, int[] incoming,
        HashSet<int> moduleDeclarations, Dictionary<int, int[][]> directCalls)
    {
        var groups = new List<CallbackGroup>();
        Node N(int id) => get_node(id, c);
        IEnumerable<int> Nodes(int first)
        {
            for (int id = first; id != 0; id = N(id).next) yield return id;
        }
        bool ExactCall(int id, int target) => id != 0 && incoming[id] <= 1 && incoming[target] == 1 &&
            N(id) is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call && call.left == target;
        var declarations = captures.Declarations.ToLookup(p => p.Value.Storage.symbol);

        foreach (var (symbol, sites) in directCalls)
        {
            var helper = captures.RootFunctions[symbol];
            int ordinal = -1;
            foreach (int entry in Nodes(helper.children))
            {
                ordinal++;
                int parameter = N(entry).symbol;
                if (captures.Captured.Contains(parameter) || declarations[parameter].Count() != 1) continue;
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
                    if (incoming[argument] != 1) return false;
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
                        captures.TypedClosures.ContainsKey(target.symbol) || captures.LoopClosureSnapshots.ContainsKey(target.symbol))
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
