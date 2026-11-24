namespace Tsnet.Compiler;

internal sealed partial class IlBackend
{
    internal readonly Dictionary<(int Storage, bool Deferred), int> pure_callback_sums = [];
}

internal static partial class CompilerFunctions
{
    static bool il_defer_callback_total(int entry, Compiler c, IlBackend b)
    {
        if (b.exception_frames.Count != 0) return false;
        for (int parent = b.node_parents.at(entry); parent != 0; parent = b.node_parents.at(parent)) {
            Node scope = get_node(parent, c);
            if (scope.kind == NodeKind.Try) return false;
            if (scope.kind == NodeKind.Function) return true;
        }
        return false;
    }

    static bool il_initialized_callback_total(int entry, int symbol, Compiler c, IlBackend b, out int declaredType)
    {
        declaredType = 0;
        int current = entry;
        for (int parent = b.node_parents.at(current); parent != 0; current = parent, parent = b.node_parents.at(parent)) {
            Node scope = get_node(parent, c);
            if (scope.kind == NodeKind.Function) {
                for (int parameter = scope.children; parameter != 0; parameter = get_node(parameter, c).next)
                    if (get_node(parameter, c).symbol == symbol) {declaredType = get_node(parameter, c).type; return true;}
                return false;
            }
            if (scope.kind != NodeKind.Block) continue;
            int owner = b.node_parents.at(parent);
            if (owner != 0 && get_node(owner, c).kind == NodeKind.Switch) continue;
            for (int statement = scope.children; statement != 0 && statement != current; statement = get_node(statement, c).next) {
                Node declaration = get_node(statement, c);
                if (declaration.kind == NodeKind.Variable && declaration.symbol == symbol && declaration.left != 0) {declaredType = declaration.type; return true;}
            }
        }
        return false;
    }

    internal static bool il_pure_callback_loop(int entry, int result, Compiler c, IlBackend b)
    {
        if (b.loop_versions != 0) return false;
        int counter = il_counted_loop(entry, c, b, allowLength: true);
        if (counter == 0 || b.capture_fields.at(counter) != 0 || b.global_fields.at(counter) != 0) return false;
        Node loop = get_node(entry, c), condition = get_node(loop.right, c);
        if (loop.fourth == 0) return false;
        Node length = get_node(condition.right, c);
        if (length.kind != NodeKind.Property || length.left == 0 || length.fourth != 0 || !is_text(length.name, text_length, c)) return false;
        Node source = get_node(length.left, c);
        if (source.kind != NodeKind.Name || source.symbol == 0 || get_type(source.type, c).kind != TypeKind.Array) return false;
        Node body = get_node(loop.fourth, c);
        int statement = body.kind == NodeKind.Block ? body.children : loop.fourth;
        if (statement == 0) return false;
        Node expression = get_node(statement, c);
        if (expression.kind != NodeKind.Expression || expression.left == 0 || expression.next != 0) return false;
        Node assignment = get_node(expression.left, c);
        if (assignment.kind != NodeKind.Assign || assignment.left == 0 || assignment.right == 0 ||
            !is_text(get_token(assignment.token, c).text, text_add_assign, c)) return false;
        Node total = get_node(assignment.left, c);
        if (total.kind != NodeKind.Name || total.symbol == 0 || total.symbol == counter || total.symbol == source.symbol ||
            get_type(total.type, c).kind != TypeKind.Number || b.capture_fields.at(total.symbol) != 0 || b.global_fields.at(total.symbol) != 0) return false;
        int storage = b.raw_slot(total.symbol) == -3 ? -3 : -10;
        if (b.raw_slot(total.symbol) is not (0 or -3) ||
            !il_initialized_callback_total(entry, total.symbol, c, b, out int declaredType) ||
            storage == -10 && b.type(declaredType, c) != -10) return false;
        Node call = get_node(assignment.right, c);
        if (call.kind != NodeKind.Call || call.left == 0 || call.children != 0 || call.right != 0 ||
            call.third != 0 || call.fourth != 0 || get_type(call.type, c).kind != TypeKind.Number) return false;
        Node index = get_node(call.left, c);
        if (index.kind != NodeKind.Index || index.left == 0 || index.right == 0 || index.fourth != 0) return false;
        Node array = get_node(index.left, c), key = get_node(index.right, c);
        if (array.kind != NodeKind.Name || array.symbol != source.symbol || key.kind != NodeKind.Name || key.symbol != counter) return false;

        bool deferred = il_defer_callback_total(entry, c, b);
        var keyStorage = (storage, deferred);
        if (!b.pure_callback_sums.TryGetValue(keyStorage, out int helper)) {
            helper = b.plan.method(6, b.RuntimeToken(RuntimeMember.JsType), 0, -6,
                [-5, -6, b.plan.by_reference(storage)], deferred ? "SumPureNumberCallbacksDeferred" : "SumPureNumberCallbacks");
            b.pure_callback_sums.Add(keyStorage, helper);
        }
        Node initial = get_node(get_node(il_loop_binding(entry, c), c).left, c);
        b.load(source.symbol); b.emit(0x20, (int)number(get_token(initial.token, c).text, c));
        int slot = b.slots.at(total.symbol);
        b.emit(slot < 0 ? 0xfe0a : 0xfe0d, slot < 0 ? -slot - 1 : slot);
        b.emit(0x28, helper);
        int ordinaryCounter = b.local(-3);
        b.op(0x6c); b.emit(0xfe0e, ordinaryCounter);
        b.slots.at_mut(counter) = ordinaryCounter;
        // An enclosing handler must see each completed addition on exceptions.
        // Otherwise publication can wait until the helper returns. Both helpers
        // release their cache frame before ordinary callbacks or later statements.
        il_loop_code(entry, result, 0, -1, c, b, initialize: false);
        return true;
    }
}
