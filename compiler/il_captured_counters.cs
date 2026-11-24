namespace Tsnet.Compiler;

internal static partial class CompilerFunctions
{
    // A capacity hint for an already-proved captured counter. This does not
    // narrow its storage or change any iteration-frame behavior.
    static double il_captured_counter_limit(int entry, Compiler c, IlBackend b)
    {
        Node loop = get_node(entry, c);
        if (loop.kind != NodeKind.For || loop.left == 0 || loop.right == 0 || loop.third == 0) return 0;
        int declaration = il_loop_binding(entry, c);
        if (declaration == 0) return 0;
        Node binding = get_node(declaration, c), condition = get_node(loop.right, c);
        if (binding.symbol == 0 || binding.left == 0 || b.capture_scopes.at(binding.symbol) != entry ||
            b.capture_types.at(binding.symbol) != -3 || condition.right == 0) return 0;
        Node initial = get_node(binding.left, c), limit = get_node(condition.right, c);
        if (initial.kind != NodeKind.Number || number(get_token(initial.token, c).text, c) != 0 || limit.kind != NodeKind.Number) return 0;
        double end = number(get_token(limit.token, c).text, c);
        return end > 0 && end <= int.MaxValue && Math.Floor(end) == end ? end : 0;
    }

    // Literal initialization precedes every read of these bounded for-let
    // counters. Their only later write is ++, so they never hold undefined.
    static HashSet<int> il_defined_captured_counters(Compiler c, IlBackend b)
    {
        var result = new HashSet<int>();
        for (int entry = 1; entry <= c.node_store.count(); entry++) {
            Node loop = get_node(entry, c);
            if (loop.kind != NodeKind.For || loop.left == 0 || loop.right == 0 || loop.third == 0) continue;
            int declaration = il_loop_binding(entry, c);
            if (declaration == 0) continue;
            Node binding = get_node(declaration, c);
            if (binding.kind != NodeKind.Variable || binding.symbol == 0 || binding.left == 0 ||
                b.capture_scopes.at(binding.symbol) != entry || get_type(binding.type, c).kind != TypeKind.Number) continue;
            Node initial = get_node(binding.left, c), condition = get_node(loop.right, c), update = get_node(loop.third, c);
            if (initial.kind != NodeKind.Number || condition.kind != NodeKind.Binary || condition.left == 0 || condition.right == 0 ||
                !is_text(get_token(condition.token, c).text, text_less, c) ||
                get_node(condition.left, c).kind != NodeKind.Name || get_node(condition.left, c).symbol != binding.symbol ||
                update.kind != NodeKind.Update || update.left == 0 || !is_text(get_token(update.token, c).text, text_increment, c) ||
                get_node(update.left, c).kind != NodeKind.Name || get_node(update.left, c).symbol != binding.symbol) continue;
            Node limit = get_node(condition.right, c);
            if (limit.kind != NodeKind.Number) continue;
            double start = number(get_token(initial.token, c).text, c), end = number(get_token(limit.token, c).text, c);
            if (!double.IsFinite(start) || !double.IsFinite(end)) continue;
            bool valid = true;
            for (int i = 1; i <= c.node_store.count(); i++) {
                Node node = get_node(i, c);
                if (node.kind == NodeKind.Call && node.left != 0 && il_inside(i, entry, b)) {
                    Node callee = get_node(node.left, c);
                    if (callee.kind == NodeKind.Name && callee.token != 0 && is_text(get_token(callee.token, c).text, "eval", c)) {
                        valid = false; break;
                    }
                }
                if (node.symbol == binding.symbol && i != declaration &&
                    node.kind is NodeKind.Variable or NodeKind.Binding or NodeKind.AsyncBindingScope) {valid = false; break;}
                if (node.kind is NodeKind.Assign or NodeKind.Update && node.left != 0 &&
                    get_node(node.left, c).kind == NodeKind.Name && get_node(node.left, c).symbol == binding.symbol && i != loop.third) {
                    valid = false; break;
                }
                if (node.kind != NodeKind.Name || node.symbol != binding.symbol) continue;
                // Iteration bindings and destructuring can write without an
                // ordinary assignment node. Keep those cases on number storage.
                int child = i;
                for (int parent = b.node_parents.at(i); parent != 0; child = parent, parent = b.node_parents.at(parent)) {
                    Node ancestor = get_node(parent, c);
                    if ((ancestor.kind is NodeKind.ForOf or NodeKind.ForIn) && ancestor.left == child ||
                        (ancestor.kind is NodeKind.Assign or NodeKind.Update) && ancestor.left == child && parent != loop.third ||
                        ancestor.kind is NodeKind.Destructure or NodeKind.DestructuringState or NodeKind.DestructuringRead or NodeKind.DestructuringRest) {
                        valid = false; break;
                    }
                    if (ancestor.kind == NodeKind.Function || parent == entry) break;
                }
                if (!valid) break;
            }
            if (valid) result.Add(binding.symbol);
        }
        return result;
    }

    static bool il_captured_counter_update(int entry, Compiler c, IlBackend b)
    {
        Node update = get_node(entry, c);
        if (update.kind != NodeKind.Update || update.left == 0 || !is_text(get_token(update.token, c).text, text_increment, c)) return false;
        Node target = get_node(update.left, c);
        if (target.kind != NodeKind.Name || target.symbol == 0 || b.capture_types.at(target.symbol) != -3) return false;
        int scope = b.capture_scopes.at(target.symbol), frame = b.local(b.context_types.at(scope)), previous = b.local(-3);
        b.load_context(scope); b.emit(0xfe0e, frame);
        b.emit(0xfe0c, frame); b.emit(0x7b, b.capture_fields.at(target.symbol)); b.emit(0xfe0e, previous);
        b.emit(0xfe0c, frame); b.emit(0xfe0c, previous); b.plan.number(b.method, 1); b.op(0x58); b.emit(0x7d, b.capture_fields.at(target.symbol));
        b.emit(0xfe0c, previous);
        if (update.constant) { b.plan.number(b.method, 1); b.op(0x58); }
        b.call(RuntimeMember.WrapNumber);
        return true;
    }
}
