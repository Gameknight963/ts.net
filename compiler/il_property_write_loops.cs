namespace Tsnet.Compiler;

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, Action> property_loop_statements = [];
}

internal static partial class CompilerFunctions
{
    static bool il_property_write_loop(int entry, int result, int counter, int bound, Compiler c, IlBackend b)
    {
        if (counter == 0 || bound < 0 || b.property_loop_statements.Count != 0 || b.loop_update_statements.Count != 0) return false;
        Node loop = get_node(entry, c), body = get_node(loop.fourth, c);
        int first = body.kind == NodeKind.Block ? body.children : 0;
        if (first == 0) return false;
        Node write = get_node(first, c);
        int second = write.next;
        if (write.kind != NodeKind.Expression || second == 0) return false;
        Node addition = get_node(second, c);
        if (addition.kind != NodeKind.Expression || addition.next != 0) return false;
        Node assigned = get_node(write.left, c), accumulated = get_node(addition.left, c);
        if (assigned.kind != NodeKind.Assign || !is_text(get_token(assigned.token, c).text, text_assign, c) ||
            accumulated.kind != NodeKind.Assign || !is_text(get_token(accumulated.token, c).text, text_add_assign, c)) return false;
        Node property = get_node(assigned.left, c), source = get_node(assigned.right, c), total = get_node(accumulated.left, c);
        if (property.kind != NodeKind.Property || property.name == 0 || property.fourth != 0 || source.kind != NodeKind.Name || source.symbol != counter ||
            total.kind != NodeKind.Name || total.symbol == 0 || total.symbol == counter || get_type(total.type, c).kind != TypeKind.Number ||
            get_type(get_symbol(total.symbol, c).type, c).kind != TypeKind.Number ||
            b.global_fields.at(total.symbol) != 0 || b.capture_fields.at(total.symbol) != 0) return false;
        // An object already represented by locals has no heap receiver to guard.
        if (il_scalar_field(assigned.left, c, b).slot >= 0) return false;
        Node receiver = get_node(property.left, c);
        if (receiver.kind != NodeKind.Name || receiver.symbol == 0 || receiver.symbol == counter || receiver.symbol == total.symbol ||
            b.written_symbols.at(receiver.symbol) != 0) return false;
        // A later lexical declaration could throw on the first sum read, after
        // the original property assignment. Require its initialization to have
        // run already before deferring any writes.
        int parent = b.node_parents.at(entry);
        if (parent == 0 || get_node(parent, c).kind != NodeKind.Block) return false;
        bool initialized = false;
        for (int prior = get_node(parent, c).children; prior != 0 && prior != entry; prior = get_node(prior, c).next)
            if (get_node(prior, c).kind == NodeKind.Variable && get_node(prior, c).symbol == total.symbol && !get_node(prior, c).constant) initialized = true;
        if (!initialized) return false;
        int readEntry = accumulated.right;
        Node read = get_node(readEntry, c);
        bool offset = read.kind == NodeKind.Binary && is_text(get_token(read.token, c).text, text_plus, c) &&
            get_node(read.right, c).kind == NodeKind.Number;
        int offsetEntry = offset ? read.right : 0;
        if (offset) read = get_node(read.left, c);
        if (read.kind != NodeKind.Property || read.fourth != 0 || !same(read.name, property.name, c) ||
            get_node(read.left, c).kind != NodeKind.Name || get_node(read.left, c).symbol != receiver.symbol) return false;
        Node declaration = get_node(il_loop_binding(entry, c), c), initialNode = get_node(declaration.left, c);
        if (declaration.constant || initialNode.kind != NodeKind.Number) return false;
        double initial = number(get_token(initialNode.token, c).text, c);
        int fallback = b.label(), done = b.label(), token = b.local(-5), value = b.local(-3);
        // No property is read eagerly for empty or short loops. The body has
        // exactly a numeric assignment and a local sum, so writes cannot be
        // observed until this guarded path commits its final value.
        b.emit(0xfe0c, bound); b.plan.number(b.method, initial + 31); b.op(0xfe02); b.emit(0x39, fallback);
        il_boxed(property.left, c, b); il_text(property.name, c, b);
        b.call(RuntimeMember.BeginNumberPropertyWrite); b.emit(0xfe0e, token);
        b.emit(0xfe0c, token); b.emit(0x39, fallback);
        b.plan.number(b.method, 0); b.emit(0xfe0e, value);
        b.property_loop_statements[first] = () => {
            il_number(assigned.right, c, b); b.emit(0xfe0e, value);
        };
        b.property_loop_statements[second] = () => {
            b.load(total.symbol); b.call(RuntimeMember.NumberValue); b.emit(0xfe0c, value);
            if (offsetEntry != 0) { il_number(offsetEntry, c, b); b.op(0x58); }
            b.op(0x58); b.call(RuntimeMember.WrapNumber); b.store(total.symbol);
        };
        il_loop_code(entry, result, counter, bound, c, b);
        b.property_loop_statements.Clear();
        b.emit(0xfe0c, token); b.emit(0xfe0c, value); b.call(RuntimeMember.FinishNumberPropertyWrite);
        b.emit(0x38, done); b.mark(fallback); il_loop_code(entry, result, counter, bound, c, b); b.mark(done);
        return true;
    }
}
