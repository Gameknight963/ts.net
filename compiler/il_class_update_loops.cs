namespace Tsnet.Compiler;

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, (int Slot, double Operand, bool Subtract)> loop_update_statements = [];
    internal readonly Dictionary<int, int> loop_update_counters = [];
    internal readonly Dictionary<(int Type, int Index), int> loop_update_guards = [];
}

internal static partial class CompilerFunctions
{
    static int il_class_update_guard(int type, int field, IlBackend b)
    {
        var key = (type, field);
        if (!b.loop_update_guards.TryGetValue(key, out int guard)) {
            guard = b.plan.method1(5, b.classes.at(type), 0x16, -2, b.classes.at(type), "Can_update_field_" + field);
            b.loop_update_guards.Add(key, guard);
        }
        return guard;
    }

    // No user code may run between the guards and the final field store. Keep
    // each floating-point operation, but hold the unobservable updates locally.
    static bool il_class_update_loop(int entry, int result, int counter, int bound, Compiler c, IlBackend b)
    {
        if (counter == 0 || bound < 0 || b.loop_update_statements.Count != 0) return false;
        Node loop = get_node(entry, c);
        if (loop.fourth == 0) return false;
        Node block = get_node(loop.fourth, c);
        int statement = block.kind == NodeKind.Block ? block.children : loop.fourth;
        if (statement == 0) return false;
        Node expression = get_node(statement, c);
        if (expression.kind != NodeKind.Expression || expression.next != 0 || expression.left == 0) return false;
        Node call = get_node(expression.left, c);
        if (call.kind != NodeKind.Call) return false;
        int receiverEntry = 0, name = 0, helperSymbol = 0, argumentEntry = 0;
        bool counterArgument(int id) => id != 0 && get_node(id, c).kind == NodeKind.Name &&
            get_node(id, c).symbol == counter && get_node(id, c).next == 0;
        Node member = get_node(call.left, c);
        if (member.kind == NodeKind.Property && member.fourth == 0 && (call.children == 0 || counterArgument(call.children))) {
            receiverEntry = member.left; name = member.name; argumentEntry = call.children;
        } else {
            helperSymbol = il_direct_function(call.left, c, b);
            if (helperSymbol == 0 || member.kind != NodeKind.Name || member.symbol != helperSymbol ||
                b.function_contexts.at(helperSymbol) != 0 || call.children == 0 ||
                get_node(call.children, c).next != 0 && !counterArgument(get_node(call.children, c).next)) return false;
            Node helper = get_node(get_symbol(helperSymbol, c).function, c);
            if (helper.fourth != 0 || helper.right != 0 || helper.constant || helper.children == 0 || helper.left == 0) return false;
            Node parameter = get_node(helper.children, c);
            Node helperArgument = parameter.next == 0 ? default : get_node(parameter.next, c);
            bool hasArgument = get_node(call.children, c).next != 0;
            if (!ordinary(parameter) ||
                (hasArgument ? !ordinary(helperArgument) || helperArgument.next != 0 || get_type(helperArgument.type, c).kind != TypeKind.Number : parameter.next != 0) ||
                parameter.type != get_node(call.children, c).type && get_type(parameter.type, c).kind != TypeKind.Any) return false;
            Node body = get_node(helper.left, c);
            int forwardedEntry = body.kind == NodeKind.Block ? body.children : helper.left;
            if (forwardedEntry == 0) return false;
            Node forwarded = get_node(forwardedEntry, c);
            if (forwarded.next != 0 || forwarded.left == 0 || forwarded.kind is not (NodeKind.Expression or NodeKind.Return)) return false;
            Node invocation = get_node(forwarded.left, c);
            if (invocation.kind != NodeKind.Call) return false;
            Node forwardedArgument = invocation.children == 0 ? default : get_node(invocation.children, c);
            if (hasArgument ? forwardedArgument.kind != NodeKind.Name || forwardedArgument.symbol != helperArgument.symbol || forwardedArgument.next != 0 : invocation.children != 0) return false;
            member = get_node(invocation.left, c);
            if (member.kind != NodeKind.Property || member.fourth != 0) return false;
            Node target = get_node(member.left, c);
            if (target.kind != NodeKind.Name || target.symbol != parameter.symbol) return false;
            receiverEntry = call.children; name = member.name; argumentEntry = get_node(call.children, c).next;
        }
        Node receiver = get_node(receiverEntry, c);
        if (name == 0 || receiver.kind != NodeKind.Name || receiver.symbol == 0 || receiver.symbol == counter ||
            b.global_fields.at(receiver.symbol) != 0 || b.capture_fields.at(receiver.symbol) != 0 ||
            get_type(receiver.type, c).kind != TypeKind.Shape) return false;
        bool literal = get_type(receiver.type, c).name == 0;
        if (literal ? b.scalar_roots.at(receiver.symbol) != 0 : !il_numeric_class_eligible(receiver.type, c, b)) return false;

        int source = 0;
        for (int i = 1; i <= c.node_store.count(); i++) {
            Node candidate = get_node(i, c);
            // An explicitly installed accessor cannot use the field guard.
            // Avoid growing the fallback loop for this known dynamic case.
            if (candidate.kind == NodeKind.Call && candidate.children != 0 &&
                get_node(candidate.left, c).kind == NodeKind.Property && is_text(get_node(candidate.left, c).name, "defineProperty", c)) {
                Node target = get_node(candidate.children, c);
                if (target.kind == NodeKind.Name && target.symbol == receiver.symbol && target.next != 0) {
                    Node key = get_node(target.next, c);
                    if (key.next != 0 && get_node(key.next, c).kind == NodeKind.Object)
                        for (int descriptor = get_node(key.next, c).children; descriptor != 0; descriptor = get_node(descriptor, c).next)
                            if (is_text(get_node(descriptor, c).name, "get", c) || is_text(get_node(descriptor, c).name, "set", c)) return false;
                }
            }
            if (literal) {
                if (candidate.kind != NodeKind.Object || b.classes.at(candidate.type) == 0 || b.spread_types.at(candidate.type) != 0 ||
                    !fits(candidate.type, receiver.type, c)) continue;
            } else if (candidate.kind != NodeKind.ClassValue || candidate.fourth == 0 || get_node(candidate.fourth, c).type != receiver.type) continue;
            if (source != 0 || candidate.third != 0) return false;
            source = i;
        }
        if (source == 0) return false;
        int owner = literal ? get_node(source, c).type : receiver.type;
        int functionSymbol = 0, fieldName = 0, operandCounter = 0;
        double operand = 0; bool subtract = false;
        for (int item = get_node(source, c).children; item != 0; item = get_node(item, c).next) {
            Node method = get_node(item, c);
            if (!same(method.name, name, c)) continue;
            if (functionSymbol != 0 || method.constant || method.right != 0 || method.third != 0 || method.fourth != 0 && (!literal || get_node(method.fourth, c).kind != NodeKind.Undefined)) return false;
            int functionEntry = scalar_field_function(method.left, c);
            if (functionEntry == 0) return false;
            Node function = get_node(functionEntry, c);
            if (function.fourth == 0 || function.left == 0 || function.right != 0 || function.constant || function.children != function.fourth ||
                b.function_contexts.at(function.symbol) != 0 || b.object_home_functions.Contains(function.symbol) ||
                !b.function_class_types.ContainsKey(function.symbol)) return false;
            Node self = get_node(function.fourth, c);
            Node numericArgument = self.next == 0 ? default : get_node(self.next, c);
            if (!ordinary(self) || self.name != 0 ||
                (argumentEntry != 0 ? !ordinary(numericArgument) || numericArgument.next != 0 || get_type(numericArgument.type, c).kind != TypeKind.Number : self.next != 0)) return false;
            Node body = get_node(function.left, c);
            int actionEntry = body.kind == NodeKind.Block ? body.children : function.left;
            if (actionEntry == 0) return false;
            Node action = get_node(actionEntry, c);
            if (action.kind != NodeKind.Expression || action.next != 0) return false;
            Node update = get_node(action.left, c);
            if (update.kind is not (NodeKind.Assign or NodeKind.Update)) return false;
            Node property = get_node(update.left, c);
            if (property.kind != NodeKind.Property || property.fourth != 0 || get_type(property.type, c).kind != TypeKind.Number) return false;
            Node target = get_node(property.left, c);
            if (target.kind == NodeKind.ResolveThis) target = get_node(target.left, c);
            if (target.kind != NodeKind.Name || target.symbol != self.symbol) return false;
            int operation = get_token(update.token, c).text;
            if (update.kind == NodeKind.Update) {
                if (!is_text(operation, text_increment, c) && !is_text(operation, text_decrement, c)) return false;
                operand = 1; subtract = is_text(operation, text_decrement, c);
            } else if (update.kind != NodeKind.Assign ||
                (get_node(update.right, c).kind != NodeKind.Number && !(argumentEntry != 0 &&
                    get_node(update.right, c).kind == NodeKind.Name && get_node(update.right, c).symbol == numericArgument.symbol)) ||
                !is_text(operation, text_add_assign, c) && !is_text(operation, text_subtract_assign, c)) return false;
            else {
                if (get_node(update.right, c).kind == NodeKind.Name) operandCounter = counter;
                else operand = number(get_token(get_node(update.right, c).token, c).text, c);
                subtract = is_text(operation, text_subtract_assign, c);
            }
            functionSymbol = function.symbol; fieldName = property.name;
        }
        if (functionSymbol == 0) return false;
        int fieldIndex = -1, literalField = 0, literalMethod = 0;
        if (literal) {
            literalField = field(owner, fieldName, c); literalMethod = field(owner, name, c);
            if (literalField == 0 || literalMethod == 0 || get_field(literalField, c).optional || get_field(literalMethod, c).optional ||
                get_type(get_field(literalField, c).type, c).kind != TypeKind.Number || b.field_token(literalField) == 0 || b.field_token(literalMethod) == 0 ||
                il_dynamic_index_field(literalField, c) || il_dynamic_index_field(literalMethod, c) || b.field_storage(literalField, c) != -3) return false;
        } else {
            var fields = b.numeric_class_members[owner];
            fieldIndex = fields.FindIndex(field => same(get_field(field, c).name, fieldName, c) && get_type(get_field(field, c).type, c).kind == TypeKind.Number);
            if (fieldIndex < 0) return false;
        }
        double initial = number(get_token(get_node(get_node(il_loop_binding(entry, c), c).left, c).token, c).text, c);
        Node limit = get_node(get_node(loop.right, c).right, c);
        if (limit.kind == NodeKind.Number && number(get_token(limit.token, c).text, c) <= initial + 31) return false;
        int guard = literal ? 0 : il_class_update_guard(owner, fieldIndex, b);

        int fallback = b.label(), done = b.label(), instance = b.local(b.classes.at(owner));
        b.emit(0xfe0c, bound); b.plan.number(b.method, initial + 31); b.op(0xfe02); b.emit(0x39, fallback);
        if (helperSymbol != 0 && b.global_flags.at(helperSymbol) != 0) b.check_global(helperSymbol);
        il_boxed(receiverEntry, c, b); b.emit(0x75, b.classes.at(owner)); b.emit(0xfe0e, instance);
        b.emit(0xfe0c, instance); b.emit(0x39, fallback);
        if (literal) {
            b.emit(0xfe0c, instance); b.emit(0x28, b.plan.specialize(b.RuntimeToken(RuntimeMember.IsPlainDataRecord), b.classes.at(owner))); b.emit(0x39, fallback);
            // Reading a lazy method value would allocate its function object.
            // The private marker already proves which implementation it uses.
            int selected = b.local(-5), accepted = b.label();
            b.emit(0xfe0c, instance); b.emit(0x7b, b.field_token(literalMethod)); b.emit(0xfe0e, selected);
            if (b.lazy_object_methods.TryGetValue(literalMethod, out var lazy) && lazy.Symbol == functionSymbol && lazy.Marker != 0) {
                b.emit(0xfe0c, selected); b.emit(0x7e, lazy.Marker); b.op(0xfe01); b.emit(0x3a, accepted);
            }
            b.emit(0xfe0c, selected); b.emit(0x75, b.function_class_types[functionSymbol]); b.emit(0x39, fallback);
            b.mark(accepted);
        } else {
            b.emit(0xfe0c, instance); il_text(name, c, b); b.call(RuntimeMember.GetClassMethodData);
            b.emit(0x75, b.function_class_types[functionSymbol]); b.emit(0x39, fallback);
        }
        if (!literal) { b.emit(0xfe0c, instance); b.emit(0x28, guard); b.emit(0x39, fallback); }
        int value = b.local(-3), fieldToken = literal ? 0 : b.class_field_tokens[owner][fieldIndex];
        b.emit(0xfe0c, instance);
        if (literal) { b.load_field(literalField, c); b.call(RuntimeMember.NumberValue); } else b.emit(0x7b, fieldToken);
        b.emit(0xfe0e, value);
        b.loop_update_statements[statement] = (value, operand, subtract);
        if (operandCounter != 0) b.loop_update_counters[statement] = operandCounter;
        il_loop_code(entry, result, counter, bound, c, b);
        b.loop_update_statements.Remove(statement);
        b.loop_update_counters.Remove(statement);
        b.emit(0xfe0c, instance); b.emit(0xfe0c, value);
        if (literal) { b.call(RuntimeMember.WrapNumber); b.store_field(literalField, c); } else b.emit(0x7d, fieldToken);
        b.emit(0x38, done); b.mark(fallback);
        il_loop_code(entry, result, counter, bound, c, b); b.mark(done);
        return true;

        static bool ordinary(Node value) => value.symbol != 0 && !value.constant && value.left == 0 && value.right == 0 &&
            value.third == 0 && value.fourth == 0 && value.children == 0;
    }

    static void il_class_update_loop_guards(Compiler c, IlBackend b)
    {
        foreach (var (key, method) in b.loop_update_guards) {
            b.begin(method);
            b.emit(0xfe09, 0); b.emit(0x20, key.Index); b.call(RuntimeMember.NumericClassState);
            b.emit(0x20, 3); b.op(0xfe01); b.op(0x2a);
        }
    }
}
