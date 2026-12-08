using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Dictionary<int, Value> classAppendReferences;
        int checkedClassConstruction;

        void PrepareClassAppendLoop(Node loop, int counter, int bound)
        {
            if (bound <= 0) return;
            var body = N(loop.fourth);
            var statement = body.kind == NodeKind.Block ? N(body.children) : body;
            if (statement is not { kind: NodeKind.Expression, next: 0, left: not 0 } ||
                !owner.captures.PlainClasses.ListPushes.Contains(statement.left)) return;
            var append = N(statement.left);
            int construction = append.children;
            if (construction == 0 || N(construction).next != 0 ||
                !owner.captures.PlainClasses.Constructions.TryGetValue(construction, out var plan)) return;
            int list = N(append.left).left;
            if (list == 0 || N(list).kind != NodeKind.Name) return;

            var reads = new List<int>();
            var created = N(construction);
            for (int id = created.children; id != 0; id = N(id).next)
            {
                var argument = N(id);
                if (argument.kind == NodeKind.Name && argument.symbol == counter ||
                    argument.type != 0 && scalar_class_literal(id, get_type(argument.type, C).kind, C)) continue;
                if (argument is not { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                    N(argument.right) is not { kind: NodeKind.Name } key || key.symbol != counter ||
                    N(argument.left) is not { kind: NodeKind.Name } array || !IsTypedArray(owner.StaticBindingType(array.symbol)))
                    return;
                reads.Add(argument.left);
            }

            // The first iteration checks these references in this order. No
            // argument or constructor code can rebind one before a later read.
            var references = new Dictionary<int, Value> { [list] = Expression(list) };
            using (AtSource(created))
                Line($"\"tsnet.static_check\"() {{slot = \"{plan.ClassSymbol}\"}} : () -> ()");
            foreach (int read in reads)
                if (!references.ContainsKey(read)) references.Add(read, Expression(read));
            classAppendReferences = references;
            checkedClassConstruction = construction;
        }
    }
}
