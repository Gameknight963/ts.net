namespace Tsnet.Compiler;

internal static partial class CompilerFunctions
{
    // A descriptor supplies a candidate, not a promise about runtime state.
    // The guards below check the actual function, own method and argument layout.
    static bool il_custom_borrowed_loop(int entry, int result, int counter, int bound, int callEntry, int total,
        int functionSymbol, int functionType, int receiverEntry, int owner, int ignored, int ignoredType,
        int methodName, Compiler c, IlBackend b)
    {
        bool apply = is_text(methodName, "apply", c);
        var data = new List<int>();
        for (int member = get_type(owner, c).fields; member != 0; member = get_field(member, c).next) {
            Field field = get_field(member, c);
            if (!field.optional && get_type(field.type, c).kind == TypeKind.Number && b.field_token(member) != 0 &&
                !il_dynamic_index_field(member, c) && b.field_storage(member, c) == -3) data.Add(field.name);
        }
        int expression = 0, parameter = 0, handlerType = 0, argumentInterface = 0;
        for (int id = 1; id <= c.node_store.count(); id++) {
            Node site = get_node(id, c);
            if (site.kind != NodeKind.Call || get_node(site.left, c).kind != NodeKind.Property ||
                !is_text(get_node(site.left, c).name, "defineProperty", c) || site.children == 0) continue;
            Node target = get_node(site.children, c);
            if (target.kind == NodeKind.Assert && get_type(target.type, c).kind == TypeKind.Any) target = get_node(target.left, c);
            if (target.kind != NodeKind.Name || target.symbol != functionSymbol) continue;
            int keyEntry = get_node(site.children, c).next;
            if (keyEntry == 0) continue;
            Node key = get_node(keyEntry, c);
            if (key.next == 0 || key.kind != NodeKind.String || !is_text(get_token(key.token, c).text, apply ? "apply" : "call", c)) continue;
            Node descriptor = get_node(key.next, c);
            if (descriptor.kind != NodeKind.Object || descriptor.next != 0) continue;
            int value = 0;
            for (int member = descriptor.children; member != 0; member = get_node(member, c).next)
                if (is_text(get_node(member, c).name, "value", c)) value = scalar_field_function(get_node(member, c).left, c);
            if (value == 0) continue;
            Node function = get_node(value, c);
            if (function.fourth != 0 || function.right != 0 || function.internal_continuation ||
                function.left == 0 || function.children == 0 || get_type(function.type, c).kind != TypeKind.Number ||
                b.function_contexts.at(function.symbol) != 0 || b.object_home_functions.Contains(function.symbol) ||
                !b.function_class_types.TryGetValue(function.symbol, out int candidateType)) continue;
            Node first = get_node(function.children, c);
            if (first.next == 0) continue;
            Node second = get_node(first.next, c);
            bool plain(Node p) => p.kind == NodeKind.Variable && p.symbol != 0 && !p.constant &&
                p.left == 0 && p.right == 0 && p.third == 0 && p.fourth == 0 && p.children == 0;
            if (!plain(first) || !plain(second) || second.next != 0) continue;
            Type targetType = get_type(first.type, c);
            int expected = 0;
            if (targetType.kind == TypeKind.Shape && targetType.name == 0 && b.interfaces.at(first.type) != 0)
                expected = b.interfaces.at(first.type);
            else if (targetType.kind is not (TypeKind.Any or TypeKind.Unknown)) continue;
            Type argumentType = get_type(second.type, c);
            if (apply ? argumentType.kind != TypeKind.Array || get_type(argumentType.element, c).kind != TypeKind.Number
                : argumentType.kind != TypeKind.Number) continue;
            Node body = get_node(function.left, c);
            Node returned = get_node(body.kind == NodeKind.Block ? body.children : function.left, c);
            if (returned.kind != NodeKind.Return || returned.next != 0 || returned.left == 0) continue;
            int remaining = 15;
            if (!il_simple_getter_expression(returned.left, first.symbol, data, ref remaining, c, second.symbol,
                dynamicNumbers: true, arrayParameter: apply)) continue;
            expression = returned.left; parameter = second.symbol; handlerType = candidateType; argumentInterface = expected;
        }
        if (expression == 0) return false;
        var names = new List<int>();
        void collect(int id) {
            Node node = get_node(id, c);
            if (node.kind == NodeKind.Property) {if (!names.Any(name => same(name, node.name, c))) names.Add(node.name);return;}
            if (node.left != 0) collect(node.left);
            if (node.right != 0) collect(node.right);
        }
        collect(expression);
        Node receiver = get_node(receiverEntry, c);
        double initial = number(get_token(get_node(get_node(il_loop_binding(entry, c), c).left, c).token, c).text, c);
        int ordinary = b.label(), done = b.label(), functionSlot = b.local(-5), instance = b.local(b.classes.at(owner));
        b.emit(0xfe0c, bound); b.plan.number(b.method, initial + 31); b.op(0xfe02); b.emit(0x39, ordinary);
        b.load(total); b.op(0x26);
        if (ignored != 0) {
            il_boxed(ignored, c, b);
            Type shape = get_type(ignoredType, c);
            if (shape.kind == TypeKind.Shape && (shape.name != 0 || shape.fields != 0)) {
                b.emit(0x75, shape.name != 0 ? b.RuntimeToken(RuntimeMember.TsObjectType) : b.interfaces.at(ignoredType));
                b.emit(0x39, ordinary);
            } else b.op(0x26);
        }
        il_buffer_binding_guard(functionSymbol, ordinary, b);
        b.load(functionSymbol); b.emit(0xfe0e, functionSlot);
        b.emit(0xfe0c, functionSlot); b.emit(0x75, functionType); b.emit(0x39, ordinary);
        b.emit(0xfe0c, functionSlot); il_text(methodName, c, b);
        b.call(RuntimeMember.GetOwnFunctionMethod); b.emit(0x75, handlerType); b.emit(0x39, ordinary);
        il_buffer_binding_guard(receiver.symbol, ordinary, b);
        il_boxed(receiverEntry, c, b); b.emit(0x75, b.classes.at(owner)); b.emit(0xfe0e, instance);
        b.emit(0xfe0c, instance); b.emit(0x28, b.plan.specialize(b.RuntimeToken(RuntimeMember.IsPlainDataRecord), b.classes.at(owner))); b.emit(0x39, ordinary);
        if (argumentInterface != 0) { b.emit(0xfe0c, instance); b.emit(0x75, argumentInterface); b.emit(0x39, ordinary); }
        var fields = new List<(int Name, int Slot)>();
        foreach (int name in names) {
            int slot = b.local(-3); fields.Add((name, slot));
            b.emit(0xfe0c, instance); b.load_field(field(owner, name, c), c); b.call(RuntimeMember.NumberValue); b.emit(0xfe0e, slot);
        }
        b.loop_getter_bodies[callEntry] = new(expression, fields, parameter, counter, ArrayParameter: apply);
        il_loop_code(entry, result, counter, bound, c, b);
        b.loop_getter_bodies.Remove(callEntry); b.emit(0x38, done); b.mark(ordinary);
        il_loop_code(entry, result, counter, bound, c, b); b.mark(done);
        return true;
    }
}
