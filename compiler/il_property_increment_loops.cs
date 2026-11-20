namespace Tsnet.Compiler;

internal static partial class CompilerFunctions
{
    static bool il_property_increment_loop(int entry, int result, int counter, int bound, Compiler c, IlBackend b)
    {
        if (counter == 0 || bound < 0 || b.loop_update_statements.Count != 0 || b.property_loop_statements.Count != 0) return false;
        Node loop = get_node(entry, c), body = get_node(loop.fourth, c);
        int statement = body.kind == NodeKind.Block ? body.children : loop.fourth;
        if (statement == 0) return false;
        Node expression = get_node(statement, c);
        if (expression.kind != NodeKind.Expression || expression.next != 0) return false;
        Node update = get_node(expression.left, c), property = get_node(update.left, c);
        if (update.kind is not (NodeKind.Update or NodeKind.Assign) || property.kind != NodeKind.Property ||
            property.name == 0 || property.fourth != 0 || il_scalar_field(update.left, c, b).slot >= 0 ||
            il_class_field_owner(property.left, c, b) != 0) return false;
        Node receiver = get_node(property.left, c);
        if (receiver.kind != NodeKind.Name || receiver.symbol == 0 || receiver.symbol == counter || b.written_symbols.at(receiver.symbol) != 0) return false;
        int operation = get_token(update.token, c).text;
        double operand; bool subtract;
        if (update.kind == NodeKind.Update) {
            if (!is_text(operation, text_increment, c) && !is_text(operation, text_decrement, c)) return false;
            operand = 1; subtract = is_text(operation, text_decrement, c);
        } else {
            if (get_node(update.right, c).kind != NodeKind.Number ||
                !is_text(operation, text_add_assign, c) && !is_text(operation, text_subtract_assign, c)) return false;
            operand = number(get_token(get_node(update.right, c).token, c).text, c);
            subtract = is_text(operation, text_subtract_assign, c);
        }
        Node declaration = get_node(il_loop_binding(entry, c), c), initial = get_node(declaration.left, c);
        if (declaration.constant || initial.kind != NodeKind.Number) return false;
        double start = number(get_token(initial.token, c).text, c);
        int fallback = b.label(), done = b.label(), token = b.local(-5), value = b.local(-3);
        b.emit(0xfe0c, bound); b.plan.number(b.method, start + 31); b.op(0xfe02); b.emit(0x39, fallback);
        il_boxed(property.left, c, b); il_text(property.name, c, b);
        b.call(RuntimeMember.BeginNumberPropertyWrite); b.emit(0xfe0e, token);
        b.emit(0xfe0c, token); b.emit(0x39, fallback);
        b.emit(0xfe0c, token); b.call(RuntimeMember.ReadNumberPropertyWrite); b.emit(0xfe0e, value);
        b.loop_update_statements[statement] = (value, operand, subtract);
        il_loop_code(entry, result, counter, bound, c, b);
        b.loop_update_statements.Remove(statement);
        b.emit(0xfe0c, token); b.emit(0xfe0c, value); b.call(RuntimeMember.FinishNumberPropertyWrite);
        b.emit(0x38, done); b.mark(fallback); il_loop_code(entry, result, counter, bound, c, b); b.mark(done);
        return true;
    }
}
