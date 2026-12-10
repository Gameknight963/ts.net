using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal static IEnumerable<int> ModuleVariableDeclarations(int first, Compiler c)
    {
        for (int id = first; id != 0; id = get_node(id, c).next)
        {
            var node = get_node(id, c);
            if (node.kind == NodeKind.Block && node.name == 0)
            {
                foreach (int child in ModuleVariableDeclarations(node.children, c)) yield return child;
            }
            else if (node.kind == NodeKind.Variable) yield return id;
        }
    }

    void PlanStaticBindings(Compiler compiler)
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
            if (node.kind != NodeKind.Variable || node.left == 0 || node.fourth != 0 ||
                !Captured.Contains(node.symbol) || declarationCounts.GetValueOrDefault(node.symbol) != 1 ||
                !Declarations.TryGetValue(id, out var declaration) || declaration.Scope != 0 ||
                declaration.IsVar || declaration.IsParameter || declaration.Source.kind != NodeKind.Variable)
                return;

            var kind = get_type(node.type, compiler).kind;
            bool literalConstant = node.constant && scalar_class_literal(node.left, kind, compiler);
            string type = ErrorBindings.Contains(node.symbol) ? ErrorStorage :
                TextEncoderBindings.Contains(node.symbol) ? "i1" :
                TextDecoderBindings.Contains(node.symbol) ? TextDecoderStorage :
                ByteRecordBindings.Contains(node.symbol) ? ByteRecordStorage :
                RegExpBindings.Contains(node.symbol) ? RegExpStorage :
                RegExpMatchBindings.Contains(node.symbol) ? RegExpMatchStorage :
                NumericCollectionBindings.TryGetValue(node.symbol, out string collection) ? collection :
                ReturnedClosureBindings.TryGetValue(node.symbol, out int closure)
                ? (TypedClosures[closure].ByteCaptureConstants != null ? Uint8ArrayStorage : UnaryClosureType) : kind switch
            {
                TypeKind.Number => literalConstant ? "f64" : "!tsnet.number",
                TypeKind.Boolean => literalConstant ? "i1" : "!tsnet.optional_boolean",
                TypeKind.String => literalConstant ? "!tsnet.string" : "!tsnet.optional_string",
                _ => TypedArrayBindings.GetValueOrDefault(node.symbol)
            };
            if (type != null) StaticBindings.Add(node.symbol, type);
        }

        for (int id = compiler.statements; id != 0; id = N(id).next) Select(id);
        if (StaticBindings.Count == 0) return;
        for (int id = 1; id <= compiler.node_store.count(); id++)
        {
            var name = N(id);
            if (name.kind != NodeKind.Name || !StaticBindings.ContainsKey(name.symbol)) continue;
            bool bindingTarget = true;
            for (int child = id, parent = Parents.at(id); parent != 0; child = parent, parent = Parents.at(parent))
            {
                var context = N(parent);
                if (context.kind == NodeKind.Function) break;
                if (context.kind is NodeKind.Property or NodeKind.Index) bindingTarget = false;
                bool target = bindingTarget && context.left == child;
                // The pattern can write a binding. Its source expression only reads it.
                if (context.kind == NodeKind.Destructure && context.left != child ||
                    target && context.kind is (NodeKind.ForOf or NodeKind.ForIn) ||
                    target && (context.kind is NodeKind.Assign or NodeKind.Update) && Bindings[name.symbol].Storage.constant)
                {
                    StaticBindings.Remove(name.symbol);
                    break;
                }
            }
        }
        Captured.ExceptWith(StaticBindings.Keys);
    }
}
