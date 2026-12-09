using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, MlirPlainClasses.RootCallSites> ModuleArrows = [];
    internal readonly Dictionary<int, int> ModuleArrowBindings = [];
    internal readonly Dictionary<int, MlirPlainClasses.RootCallSites> ImmediateArrows = [];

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
                MlirPlainClasses.OrdinaryCallSites(c, this, binding.symbol, function, names, incoming) is not {} sites) continue;

            ModuleArrows.Add(binding.symbol, sites);
            ModuleArrowBindings.Add(function.symbol, binding.symbol);
            Captured.Remove(binding.symbol);
        }

        foreach (int id in immediate)
        {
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

            var arguments = new List<int>();
            int parameter = function.children, argument = call.children;
            while (argument != 0 && parameter != 0 &&
                OrdinaryForwardingParameter(N(parameter)) && N(argument).kind != NodeKind.Spread)
            {
                arguments.Add(argument);
                argument = N(argument).next;
                parameter = N(parameter).next;
            }
            if (parameter != 0 || argument != 0) continue;
            ImmediateArrows.Add(function.symbol, new(function, [id], [arguments.ToArray()]));
        }
    }
}

internal sealed partial class MlirFrontend
{
    bool IsModuleLocalArrow(int function) => NoDynamic &&
        captures.ModuleArrowBindings.TryGetValue(function, out int binding) &&
        compiler.ModuleLocalArrowBindings.Contains(binding);
}
