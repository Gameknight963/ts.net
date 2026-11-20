namespace Tsnet.Compiler;

internal sealed partial class IlBackend
{
    internal Dictionary<(int Type, int Name), (int Function, int Field)> class_field_methods;
    internal readonly Dictionary<(int Type, int Name, int Low, int High), int> class_method_array_guards = [];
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

    static int il_class_method_array_guard(int type, int name, int function, int lowMask, int highMask, Compiler c, IlBackend b)
    {
        var key = (type, name, lowMask, highMask);
        if (b.class_method_array_guards.TryGetValue(key, out int method)) return method;
        int klass = b.classes.at(type), functionType = b.function_class_types[function];
        if (b.class_array_fields_ref == 0)
            b.class_array_fields_ref = b.plan.method2(6, b.RuntimeToken(RuntimeMember.NumericClassInstanceType), 1, -2, -6, -6, "HasDefinedClassFields");
        int ownerMethod = b.plan.method0(6, b.RuntimeToken(RuntimeMember.NumericClassInstanceType), 1, -5, "ClassMethodOwner");
        int layoutMethod = b.plan.method0(6, b.RuntimeToken(RuntimeMember.TsObjectType), 1, -5, "ClassLayoutToken");
        method = b.plan.method2(5, klass, 0x16, -2, -7, -6, "Check_method_array_" + b.class_method_array_guards.Count);
        b.class_method_array_guards.Add(key, method);
        // Locals: counter, instance, cached layout, current layout, second layout,
        // probe misses. Remember two layouts and bound work on mixed arrays.
        // Probes invoke no source code, so failure can run the ordinary loop.
        b.plan.local(method, -6); b.plan.local(method, klass); b.plan.local(method, -5); b.plan.local(method, -5);
        b.plan.local(method, -5); b.plan.local(method, -6);
        void Emit(int op, int value = 0) => b.plan.instruction(method, op, value);
        Emit(0x20, 0); Emit(0xfe0e, 0); Emit(0x14); Emit(0xfe0e, 2);
        Emit(0x14); Emit(0xfe0e, 4); Emit(0x20, 0); Emit(0xfe0e, 5); Emit(0x38, 1);
        Emit(-1, 2);
        Emit(0xfe09, 0); Emit(0xfe0c, 0); Emit(0x9a); Emit(0x75, klass); Emit(0xfe0e, 1);
        Emit(0xfe0c, 1); Emit(0x39, 3);
        Emit(0xfe0c, 1); Emit(0x28, layoutMethod); Emit(0xfe0e, 3); Emit(0xfe0c, 3); Emit(0x39, 3);
        Emit(0xfe0c, 2); Emit(0xfe0c, 3); Emit(0xfe01); Emit(0x3a, 4);
        Emit(0xfe0c, 4); Emit(0xfe0c, 3); Emit(0xfe01); Emit(0x3a, 4);
        Emit(0xfe0c, 5); Emit(0x20, 8); Emit(0xfe01); Emit(0x3a, 3);
        Emit(0xfe0c, 5); Emit(0x20, 1); Emit(0x58); Emit(0xfe0e, 5);
        Emit(0xfe0c, 1); Emit(0x20, lowMask); Emit(0x20, highMask); Emit(0x28, b.class_array_fields_ref); Emit(0x39, 3);
        Emit(0xfe0c, 1); Emit(0x28, ownerMethod); Emit(0x39, 3);
        Emit(0xfe0c, 1);
        // Interned source text has no trailing NUL in the emitted string.
        var text = new Vector<byte>(); for (int i = 0; i < text_size(name, c); i++) text.push(text_byte(name, i, c));
        b.plan.raw_string(method, text.view());
        Emit(0x28, b.RuntimeToken(RuntimeMember.GetClassMethodData)); Emit(0x75, functionType); Emit(0x39, 3);
        Emit(0xfe0c, 2); Emit(0xfe0e, 4); Emit(0xfe0c, 3); Emit(0xfe0e, 2);
        Emit(-1, 4); Emit(0xfe0c, 0); Emit(0x20, 1); Emit(0x58); Emit(0xfe0e, 0);
        Emit(-1, 1); Emit(0xfe0c, 0); Emit(0xfe09, 1); Emit(0xfe04); Emit(0x3a, 2);
        Emit(0x20, 1); Emit(0x2a); Emit(-1, 3); Emit(0x20, 0); Emit(0x2a);
        return method;
    }
}
