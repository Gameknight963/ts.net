using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    readonly Dictionary<int, Dictionary<int, int>> constantCaptures = [];
    readonly Dictionary<int, Node> factoryClosures = [];

    void PlanConstantCaptures()
    {
        if (!captures.Enabled) return;
        var creationSites = new Dictionary<int, List<int>>();
        var namedFunctions = new HashSet<int>();
        var declarations = new Dictionary<int, int>();
        var uses = new int[compiler.node_store.count() + 1];
        Node N(int id) => get_node(id, compiler);
        for (int id = 1; id <= compiler.node_store.count(); id++) {
            var node = N(id);
            uses[node.left]++;
            uses[node.right]++;
            uses[node.third]++;
            uses[node.fourth]++;
            uses[node.children]++;
            uses[node.next]++;
            if (node.kind == NodeKind.Name) {
                if (is_text(node.name, "eval", compiler)) return;
                if (node.symbol != 0 && get_symbol(node.symbol, compiler).function != 0)
                    namedFunctions.Add(node.symbol);
            }
            if (node.kind == NodeKind.FunctionValue && node.symbol != 0) {
                if (!creationSites.TryGetValue(node.symbol, out var sites)) creationSites[node.symbol] = sites = [];
                sites.Add(id);
            }
            if (node.kind is NodeKind.Variable or NodeKind.Binding && node.symbol != 0)
                declarations[node.symbol] = declarations.GetValueOrDefault(node.symbol) + 1;
        }

        var parents = il_node_parents(compiler);
        foreach (var (symbol, sites) in creationSites) {
            if (sites.Count != 1 || namedFunctions.Contains(symbol)) continue;
            int creation = sites[0], returned = parents.at(creation);
            if (uses[creation] != 1 || returned == 0 || N(returned).kind != NodeKind.Return || N(returned).left != creation) continue;
            int block = parents.at(returned);
            if (block == 0 || N(block).kind != NodeKind.Block) continue;
            int factory = parents.at(block);
            if (factory == 0 || N(factory).kind != NodeKind.Function || N(factory).left != block ||
                N(factory).right != 0 || N(factory).internal_continuation) continue;
            int closure = get_symbol(symbol, compiler).function;
            if (closure == 0 || N(creation).left != closure || N(closure).right != 0 || N(closure).internal_continuation) continue;

            var constants = new Dictionary<int, int>();
            void Include(int id)
            {
                var binding = N(id);
                if (binding.kind != NodeKind.Variable || binding.symbol == 0 || binding.name == 0 || !binding.constant ||
                    binding.left == 0 || binding.right != 0 || binding.third != 0 || binding.fourth != 0 || binding.children != 0 ||
                    declarations[binding.symbol] != 1 || !captures.Captured.Contains(binding.symbol) ||
                    !captures.Declarations.TryGetValue(id, out var declaration) || declaration.IsVar || declaration.IsParameter ||
                    get_type(binding.type, compiler).kind != TypeKind.Number ||
                    !scalar_class_literal(binding.left, TypeKind.Number, compiler)) return;
                constants.Add(binding.symbol, binding.left);
            }
            // Only declarations in the factory's body or its transparent
            // declaration groups dominate the direct return by construction.
            for (int statement = N(block).children; statement != 0; statement = N(statement).next) {
                if (statement == returned) {
                    if (constants.Count != 0) constantCaptures.Add(symbol, constants);
                    if (N(statement).next == 0 && captures.RootFunctions.ContainsKey(N(factory).symbol))
                        factoryClosures.TryAdd(N(factory).symbol, N(closure));
                    break;
                }
                var node = N(statement);
                if (node.kind == NodeKind.Variable) Include(statement);
                else if (node.kind == NodeKind.Block && node.name == 0) {
                    for (int child = node.children; child != 0 && N(child).kind == NodeKind.Variable; child = N(child).next)
                        Include(child);
                } else break;
            }
        }
    }
}
