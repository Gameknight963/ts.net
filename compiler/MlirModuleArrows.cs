using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, MlirPlainClasses.RootCallSites> ModuleArrows = [];
    internal readonly Dictionary<int, int> ModuleArrowBindings = [];

    void PlanModuleArrows(Compiler c)
    {
        var candidates = ModuleVariableDeclarations(c.statements, c).Where(id =>
        {
            var binding = get_node(id, c);
            return binding is { constant: true, left: not 0, right: 0, third: 0, fourth: 0 } &&
                get_node(binding.left, c) is { kind: NodeKind.FunctionValue } value &&
                is_text(get_token(value.token, c).text, "arrow function", c);
        }).ToArray();
        if (candidates.Length == 0) return;

        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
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
    }
}
