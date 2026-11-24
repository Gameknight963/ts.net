namespace Tsnet.Compiler;

internal sealed partial class IlBackend
{
    internal Dictionary<(int Type, int Name), (int Function, int Field)> class_field_methods;
}

internal static partial class CompilerFunctions
{
    static bool il_class_field_method(int type, int name, Compiler c, IlBackend b, out (int Function, int Field) result)
    {
        if (b.class_field_methods == null) {
            b.class_field_methods = [];
            for (int i = 1; i <= c.node_store.count(); i++) {
                Node klass = get_node(i, c);
                if (klass.kind != NodeKind.ClassValue || klass.fourth == 0 || klass.third != 0) continue;
                int owner = get_node(klass.fourth, c).type;
                if (!il_numeric_class_eligible(owner, c, b)) continue;
                for (int child = klass.children; child != 0; child = get_node(child, c).next) {
                    Node method = get_node(child, c);
                    if (method.kind != NodeKind.Property || method.constant || method.name == 0 || method.right != 0 ||
                        method.third != 0 || method.fourth != 0) continue;
                    int entry = scalar_field_function(method.left, c);
                    if (entry == 0) continue;
                    Node function = get_node(entry, c);
                    if (function.right != 0 || function.fourth == 0 || function.children != function.fourth ||
                        get_node(function.fourth, c).next != 0 || function.left == 0 || get_type(function.type, c).kind != TypeKind.Number) continue;
                    Node body = get_node(function.left, c);
                    int statement = body.kind == NodeKind.Block ? body.children : function.left;
                    if (statement == 0) continue;
                    Node returned = get_node(statement, c);
                    if (returned.kind != NodeKind.Return || returned.left == 0 || returned.next != 0) continue;
                    Node value = get_node(returned.left, c);
                    if (value.kind != NodeKind.Property || value.fourth != 0 || value.right != 0 || value.left == 0) continue;
                    Node receiver = get_node(value.left, c);
                    if (receiver.kind == NodeKind.ResolveThis && !receiver.constant) receiver = get_node(receiver.left, c);
                    if (receiver.kind != NodeKind.Name || receiver.symbol != get_node(function.fourth, c).symbol) continue;
                    int member = field(owner, value.name, c);
                    if (member == 0 || !b.numeric_class_members[owner].Contains(member) ||
                        get_type(get_field(member, c).type, c).kind != TypeKind.Number) continue;
                    b.class_field_methods[(owner, method.name)] = (function.symbol, value.name);
                }
            }
        }
        return b.class_field_methods.TryGetValue((type, name), out result);
    }

}
