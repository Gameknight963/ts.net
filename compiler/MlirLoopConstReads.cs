using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    readonly Dictionary<int, HashSet<int>> loopConstReads = [];
    readonly Dictionary<int, Node> numericClosureTargets = [];
    readonly Dictionary<int, Node> forwardedClosureTargets = [];

    void PlanLoopConstReads()
    {
        if (!captures.Enabled) return;
        var constants = captures.Declarations.GroupBy(pair => pair.Value.Storage.symbol)
            .Where(group => group.Count() == 1)
            .Select(group => group.Single())
            .Where(pair => {
                var binding = pair.Value;
                return binding.Source.kind == NodeKind.Variable && binding.Source.name != 0 &&
                    binding.Storage.constant && !binding.IsVar && !binding.IsParameter &&
                    captures.Captured.Contains(pair.Value.Storage.symbol) && StorageType(binding.Storage) == "!tsnet.value";
            })
            .ToDictionary(pair => pair.Value.Storage.symbol, pair => pair.Key);
        if (constants.Count == 0) return;

        var parents = captures.Parents;
        var declaringFunctions = constants.ToDictionary(pair => pair.Key, pair => scalar_owner(pair.Value, parents, compiler));
        for (int id = 1; id <= compiler.node_store.count(); id++) {
            var read = get_node(id, compiler);
            if (read.kind != NodeKind.Name) continue;
            if (is_text(read.name, "eval", compiler)) { loopConstReads.Clear(); return; }
            if (!declaringFunctions.TryGetValue(read.symbol, out int declaringFunction)) continue;
            bool inLoop = false;
            for (int parent = parents.at(id); parent != 0; parent = parents.at(parent)) {
                var node = get_node(parent, compiler);
                if (node.kind is NodeKind.For or NodeKind.While or NodeKind.Do or NodeKind.ForOf or NodeKind.ForIn)
                    inLoop = true;
                if (node.kind != NodeKind.Function) continue;
                bool ancestor = declaringFunction == 0;
                for (int outer = parents.at(parent); !ancestor && outer != 0; outer = parents.at(outer))
                    ancestor = outer == declaringFunction;
                if (inLoop && ancestor && node.right == 0 && !node.internal_continuation) {
                    if (!loopConstReads.TryGetValue(node.symbol, out var reads)) loopConstReads.Add(node.symbol, reads = []);
                    reads.Add(read.symbol);
                }
                break;
            }
        }
        foreach (int symbol in loopConstReads.Values.SelectMany(reads => reads).Distinct()) {
            var binding = get_node(constants[symbol], compiler);
            if (binding.left == 0) continue;
            var call = get_node(binding.left, compiler);
            if (call.kind == NodeKind.FunctionValue && call.left != 0) {
                var direct = get_node(call.left, compiler);
                if (direct.symbol != call.symbol || direct.fourth != 0 || direct.third != 0) continue;
                var adapter = ArgumentAdapter(direct);
                if (adapter == ArgumentAbi.ValueNumber2 ||
                    adapter == ArgumentAbi.Value1 && AbiType(direct) == "!tsnet.value")
                    forwardedClosureTargets.Add(symbol, direct);
                continue;
            }
            if (call.kind != NodeKind.Call || call.left == 0) continue;
            var target = get_node(call.left, compiler);
            if (target.kind != NodeKind.Name || !factoryClosures.TryGetValue(target.symbol, out var closure) ||
                closure.fourth != 0 || closure.third != 0 || ArgumentAdapter(closure) != ArgumentAbi.Number1 ||
                StorageType(closure) != "f64") continue;
            numericClosureTargets.Add(symbol, closure);
        }
    }
}
