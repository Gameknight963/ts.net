using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    void PlanStaticConstants(Compiler compiler)
    {
        Node N(int id) => get_node(id, compiler);
        var declarationCounts = Bindings.Keys.ToDictionary(symbol => symbol, _ => 0);
        foreach (var declaration in Declarations.Values)
            declarationCounts[declaration.Storage.symbol]++;

        void Select(int id)
        {
            var node = N(id);
            if (node.kind == NodeKind.Block && node.name == 0)
            {
                for (int child = node.children; child != 0; child = N(child).next) Select(child);
                return;
            }
            if (node.kind != NodeKind.Variable || !node.constant || node.left == 0 || node.fourth != 0 ||
                !Captured.Contains(node.symbol) || declarationCounts.GetValueOrDefault(node.symbol) != 1 ||
                !Declarations.TryGetValue(id, out var declaration) || declaration.Scope != 0)
                return;

            string type = (get_type(node.type, compiler).kind, N(node.left).kind) switch
            {
                (TypeKind.Number, NodeKind.Number) => "f64",
                (TypeKind.Boolean, NodeKind.Boolean) => "i1",
                (TypeKind.String, NodeKind.String) => "!tsnet.string",
                _ => null
            };
            if (type != null) StaticConstants.Add(node.symbol, type);
        }

        for (int id = compiler.statements; id != 0; id = N(id).next) Select(id);
        if (StaticConstants.Count == 0) return;
        for (int id = 1; id <= compiler.node_store.count(); id++)
        {
            var name = N(id);
            if (name.kind != NodeKind.Name || !StaticConstants.ContainsKey(name.symbol)) continue;
            for (int child = id, parent = Parents.at(id); parent != 0; child = parent, parent = Parents.at(parent))
            {
                var context = N(parent);
                if (context.kind == NodeKind.Function) break;
                if (context.kind == NodeKind.Destructure ||
                    context.left == child && context.kind is (NodeKind.Assign or NodeKind.Update or NodeKind.ForOf or NodeKind.ForIn))
                {
                    StaticConstants.Remove(name.symbol);
                    break;
                }
            }
        }
        Captured.ExceptWith(StaticConstants.Keys);
    }
}
