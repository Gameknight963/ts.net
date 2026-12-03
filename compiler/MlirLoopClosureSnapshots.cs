using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed record LoopClosureSnapshot(int Expression, int CounterRead, int Parameter);

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, LoopClosureSnapshot> LoopClosureSnapshots = [];
    internal readonly Dictionary<int, int> SnapshotLoopCounters = [];

    HashSet<int> PlanLoopClosureSnapshots(Compiler compiler)
    {
        Node N(int id) => get_node(id, compiler);
        var snapshotReads = new HashSet<int>();
        var loopBindings = new HashSet<int>();
        foreach (var binding in Bindings.Values) {
            if (binding.IsVar || binding.IsParameter || binding.Scope <= 0 || get_type(binding.Storage.type, compiler).kind != TypeKind.Number) continue;
            var loop = N(binding.Scope);
            if (loop.kind != NodeKind.For || loop.right == 0) continue;
            loopBindings.Add(binding.Storage.symbol);
            var test = N(loop.right);
            if (test.right != 0 && N(test.right) is { kind: NodeKind.Name, symbol: not 0 } bound) loopBindings.Add(bound.symbol);
        }
        if (loopBindings.Count == 0) return snapshotReads;
        var functions = new Dictionary<int, (int Site, int Count)>();
        var namedFunctions = new HashSet<int>();
        var writes = new Dictionary<int, HashSet<int>>();
        for (int id = 1; id <= compiler.node_store.count(); id++) {
            var node = N(id);
            if (node.kind == NodeKind.FunctionValue && node.symbol != 0) {
                var previous = functions.GetValueOrDefault(node.symbol);
                functions[node.symbol] = (id, previous.Count + 1);
            }
            if (node.kind != NodeKind.Name) continue;
            if (is_text(node.name, "eval", compiler)) return snapshotReads;
            if (node.symbol == 0) continue;
            int function = get_symbol(node.symbol, compiler).function;
            if (function != 0) namedFunctions.Add(function);
            if (!loopBindings.Contains(node.symbol)) continue;
            for (int child = id, parent = Parents.at(id); parent != 0; child = parent, parent = Parents.at(parent)) {
                var context = N(parent);
                if (context.kind == NodeKind.Function) break;
                if (context.kind == NodeKind.Destructure ||
                    (context.kind is NodeKind.Update or NodeKind.Assign or NodeKind.ForIn or NodeKind.ForOf && context.left == child)) {
                    if (!writes.TryGetValue(node.symbol, out var sites)) writes.Add(node.symbol, sites = []);
                    sites.Add(parent);
                    break;
                }
            }
        }

        var loops = new Dictionary<int, List<(int Function, int Expression, int Parameter, HashSet<int> Reads)>>();
        foreach (var (symbol, (site, count)) in functions) {
            if (count != 1 || RootFunctions.ContainsKey(symbol)) continue;
            var value = N(site);
            if (value.left == 0 || namedFunctions.Contains(value.left) || value.left != get_symbol(symbol, compiler).function || value.constant ||
                value.right != 0 || value.third != 0 || value.fourth != 0 || value.children != 0) continue;
            var fn = N(value.left);
            if (fn.kind != NodeKind.Function || fn.symbol != symbol || fn.left == 0 || fn.right != 0 || fn.third != 0 || fn.fourth != 0 ||
                fn.internal_continuation || get_type(fn.type, compiler).kind != TypeKind.Number) continue;
            int parameter = 0;
            if (fn.children != 0) {
                var p = N(fn.children);
                if (p.kind != NodeKind.Variable || p.next != 0 || !OrdinaryForwardingParameter(p) || get_type(p.type, compiler).kind != TypeKind.Number) continue;
                parameter = p.symbol;
            }
            var body = N(fn.left);
            if (body.kind == NodeKind.Block && body.children == 0) continue;
            var returned = body.kind == NodeKind.Block ? N(body.children) : body;
            if (returned.kind != NodeKind.Return || returned.left == 0 || returned.next != 0) continue;

            var reads = new HashSet<int>();
            int counter = 0, budget = 64;
            if (!scalar_numeric_expression(returned.left, Leaf, compiler, ref budget) || reads.Count == 0 ||
                !Bindings.TryGetValue(counter, out var binding) || binding.IsVar || binding.IsParameter || binding.Storage.constant ||
                binding.Scope <= 0 || N(binding.Scope).kind != NodeKind.For || Captured.Contains(counter)) continue;
            int loop = binding.Scope;
            var iteration = N(loop);
            if (iteration.third == 0 || writes.TryGetValue(counter, out var changes) && changes.Any(write => write != iteration.third)) continue;
            int child = site;
            for (int parent = Parents.at(child); parent != 0 && parent != loop; parent = Parents.at(child)) {
                if (N(parent).kind is NodeKind.Function or NodeKind.ClassValue) break;
                child = parent;
            }
            if (child != iteration.fourth) continue;
            int owner = scalar_owner(loop, Parents, compiler);
            if (owner != 0 && (N(owner).internal_continuation || N(owner).right != 0)) continue;
            if (!loops.TryGetValue(loop, out var closures)) loops.Add(loop, closures = []);
            closures.Add((symbol, returned.left, parameter, reads));

            bool Leaf(int id)
            {
                var node = N(id);
                if (node.kind == NodeKind.Name && parameter != 0 && node.symbol == parameter) return true;
                if (node.kind != NodeKind.Name || node.symbol == 0 || counter != 0 && node.symbol != counter) return false;
                counter = node.symbol;
                reads.Add(id);
                return true;
            }
        }
        foreach (var (loop, closures) in loops) {
            var allowed = closures.SelectMany(closure => closure.Reads).ToHashSet();
            int counter = CountedLoopCounter(loop, compiler, Parents,
                symbol => Bindings.TryGetValue(symbol, out var binding) && get_type(binding.Storage.type, compiler).kind == TypeKind.Number,
                writes.ContainsKey, allowLength: false, knownClosureRead: allowed.Contains);
            if (counter == 0 || Declarations.Values.Count(binding => binding.Storage.symbol == counter) != 1) continue;
            SnapshotLoopCounters.Add(loop, counter);
            foreach (var closure in closures) {
                if (closure.Reads.Any(id => N(id).symbol != counter)) continue;
                LoopClosureSnapshots.Add(closure.Function, new(closure.Expression, closure.Reads.First(), closure.Parameter));
                snapshotReads.UnionWith(closure.Reads);
            }
        }
        return snapshotReads;
    }
}
