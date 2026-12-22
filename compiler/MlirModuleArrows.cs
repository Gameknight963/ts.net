using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, MlirPlainClasses.RootCallSites> ModuleArrows = [];
    internal readonly Dictionary<int, int> ModuleArrowBindings = [];
    internal readonly Dictionary<int, MlirPlainClasses.RootCallSites> ImmediateArrows = [];
    internal readonly Dictionary<int, Node> ModuleFunctionAliases = [];
    internal readonly Dictionary<int, int[]> ModuleFunctionAliasCalls = [];

    void PlanModuleFunctionAliases(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var candidates = ModuleVariableDeclarations(c.statements, c)
            .Where(id => N(id) is { constant: true, left: not 0, right: 0, third: 0, fourth: 0 } declaration &&
                N(declaration.left) is { kind: NodeKind.Name, symbol: not 0 } target &&
                RootFunctions.ContainsKey(target.symbol)).ToArray();
        if (candidates.Length == 0) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var declarationCounts = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        foreach (var group in candidates.GroupBy(id => N(N(id).left).symbol))
        {
            int target = group.Key;
            var function = RootFunctions[target];
            if (function is not { left: not 0, right: 0, fourth: 0, internal_continuation: false } ||
                WrittenFunctions.Contains(target) || declarationCounts.Contains(target) || functionValues.Contains(target))
                continue;
            var aliasInitializers = new HashSet<int>();
            var aliases = new List<int>();
            var calls = new List<int>();
            foreach (int id in group)
            {
                var alias = N(id);
                if (!Declarations.TryGetValue(id, out var binding) || binding.Scope != 0 || binding.IsVar ||
                    binding.IsParameter || declarationCounts[alias.symbol].Count() != 1 || RootFunctions.ContainsKey(alias.symbol) ||
                    Parents.at(alias.left) != id || incoming[alias.left] != 1 ||
                    !names[alias.symbol].All(AddCall)) break;
                aliasInitializers.Add(alias.left);
                aliases.Add(alias.symbol);
            }
            // A const alias captures the original function. Direct calls can
            // share its code only while the original binding stays immutable.
            if (aliases.Count != group.Count() || !names[target].All(read => aliasInitializers.Contains(read) || AddCall(read)))
                continue;
            ModuleFunctionAliasCalls.Add(target, calls.ToArray());
            foreach (int alias in aliases) ModuleFunctionAliases.Add(alias, function);
            Captured.Remove(target);
            Captured.ExceptWith(aliases);

            bool AddCall(int read)
            {
                int callId = Parents.at(read);
                if (incoming[read] != 1 || callId == 0 || incoming[callId] > 1 ||
                    N(callId) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call || call.left != read)
                    return false;
                for (int arg = call.children; arg != 0; arg = N(arg).next)
                    if (N(arg).kind == NodeKind.Spread) return false;
                calls.Add(callId);
                return true;
            }
        }
    }

    void PlanDirectArrows(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var immediate = ids.Where(id => N(id) is { kind: NodeKind.Call } call &&
            N(call.left).kind == NodeKind.FunctionValue).ToArray();
        var candidates = ModuleVariableDeclarations(c.statements, c).Where(id =>
        {
            var binding = get_node(id, c);
            return binding is { constant: true, left: not 0, right: 0, third: 0, fourth: 0 } &&
                get_node(binding.left, c) is { kind: NodeKind.FunctionValue } value &&
                is_text(get_token(value.token, c).text, "arrow function", c);
        }).ToArray();
        if (candidates.Length == 0 && immediate.Length == 0) return;

        var names = ids.Where(id => N(id).kind == NodeKind.Name && !IsOmittedStackCaptureRead(id)).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarationCounts = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var ownedArrayParameters = c.ArrayParameterHints.Keys
            .Select(id => N(id).symbol).ToHashSet();
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        foreach (int id in candidates)
        {
            var binding = N(id);
            if (!Declarations.TryGetValue(id, out var declaration) || declaration.Scope != 0 ||
                declaration.IsParameter || declaration.IsVar || declarationCounts[binding.symbol].Count() != 1 ||
                RootFunctions.ContainsKey(binding.symbol) || Parents.at(binding.left) != id || incoming[binding.left] != 1) continue;
            var value = N(binding.left);
            if (value is not { symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                Parents.at(value.left) != binding.left || get_symbol(value.symbol, c).function != value.left ||
                functionValues[value.symbol].Count() != 1 || names.Contains(value.symbol)) continue;
            var function = N(value.left);
            if (function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                    constant: false, internal_continuation: false } || function.symbol != value.symbol ||
                MlirPlainClasses.OrdinaryCallSites(c, this, binding.symbol, function, names, incoming,
                    canOmit: SupportsDirectArrowParameter, supportsDefault: SupportsDirectArrowParameter) is not {} sites) continue;

            ModuleArrows.Add(binding.symbol, sites);
            ModuleArrowBindings.Add(function.symbol, binding.symbol);
            Captured.Remove(binding.symbol);
        }

        foreach (int id in immediate)
        {
            if (InDeadClosedShapeBranch(id, c, incoming)) continue;
            var call = N(id);
            var value = N(call.left);
            if (incoming[id] > 1 || call is not { right: 0, third: 0, fourth: 0 } ||
                incoming[call.left] != 1 || Parents.at(call.left) != id ||
                value is not { symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                !is_text(get_token(value.token, c).text, "arrow function", c) ||
                Parents.at(value.left) != call.left || get_symbol(value.symbol, c).function != value.left ||
                functionValues[value.symbol].Count() != 1 || names.Contains(value.symbol)) continue;
            var function = N(value.left);
            if (function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                constant: false, internal_continuation: false } || function.symbol != value.symbol) continue;

            if (MlirPlainClasses.OrdinaryCallSites(c, this, value.symbol, function, names, incoming,
                    canOmit: SupportsDefault, supportsDefault: SupportsDefault, references: [call.left]) is not { } sites ||
                MlirPlainClasses.CallbackNodes(c, function.children)
                    .Where((formal, index) => sites.Arguments[0][index] == 0).Any(formal => !SupportsDefault(N(formal))))
                continue;
            SelectStringDefaults(c, function, sites.Calls, names);
            ImmediateArrows.Add(function.symbol, sites);
        }

        bool SupportsDefault(Node parameter) => MlirPlainClasses.OrdinaryDefaultParameter(parameter) &&
            (StringDefault(parameter, c) || parameter.type != 0 &&
                get_type(parameter.type, c).kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String);

        bool SupportsDirectArrowParameter(Node parameter) => SupportsDefault(parameter) ||
            parameter.constant && OrdinaryForwardingParameter(parameter) &&
            ownedArrayParameters.Contains(parameter.symbol);
    }
}

internal sealed partial class MlirFrontend
{
    bool IsModuleLocalArrow(int function) => NoDynamic &&
        captures.ModuleArrowBindings.TryGetValue(function, out int binding) &&
        compiler.ModuleLocalArrowBindings.Contains(binding);
}
