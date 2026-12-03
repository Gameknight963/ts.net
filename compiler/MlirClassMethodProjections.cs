using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    readonly Dictionary<(int Type, int Name), (int Function, int Field)> projectedNumberMethods = [];

    void RecordNumberFieldProjection(Node klass, Node method, Node function, int name)
    {
        if (klass.fourth == 0 || klass.third != 0) return;
        int type = get_node(klass.fourth, compiler).type;
        var fields = ClassFieldPlan.For(compiler);
        if (!fields.Eligible.Contains(type)) return;
        int member = field(type, name, compiler);
        if (member == 0 || !fields.Members[type].Contains(member) ||
            get_type(get_field(member, compiler).type, compiler).kind != TypeKind.Number) return;
        projectedNumberMethods[(type, method.name)] = (function.symbol, name);
    }

    (int Function, int Field)? FindNumberFieldProjection(int type, int name) =>
        projectedNumberMethods.TryGetValue((type, name), out var method) ? method : null;
}
