namespace Tsnet.Compiler;

internal sealed record CollectionAccumulator(int Target, List<int> Parameters, int Opcode, int Right, bool Update, bool Plain);

internal sealed partial class IlBackend
{
    internal HashSet<int> collection_accumulator_sites;
    internal readonly Dictionary<int, (int Context, int Method, int SetMethod)> collection_accumulators = [];
    internal int collection_foreach_guard, collection_is_set, collection_number_length, collection_number_view, collection_number_view_create,
        collection_number_view_length, collection_number_block, collection_number_block_create, collection_number_block_length,
        collection_number_read, collection_key_read, collection_foreach_from;
}

internal static partial class CompilerFunctions
{
    internal static bool il_collection_accumulator_site(int entry, Compiler c, out int callback)
    {
        callback = 0;
        Node call = get_node(entry, c);
        if (call.kind != NodeKind.Call || call.left == 0 || call.children == 0 ||
            call.right != 0 || call.third != 0 || call.fourth != 0) return false;
        Node target = get_node(call.left, c), value = get_node(call.children, c);
        if (target.kind != NodeKind.Property || target.fourth != 0 || target.left == 0 || target.right != 0 || target.third != 0 || target.children != 0 ||
            !is_text(target.name, "forEach", c) || value.kind != NodeKind.FunctionValue || value.symbol == 0 || value.next != 0 ||
            value.left == 0 || get_symbol(value.symbol, c).function != value.left ||
            value.right != 0 || value.third != 0 || value.fourth != 0 || value.children != 0) return false;
        if (get_type(get_node(target.left, c).type, c).kind == TypeKind.Array) return false;
        callback = call.children;
        return true;
    }

    static void il_collection_number_references(IlBackend b)
    {
        if (b.collection_foreach_guard != 0) return;
        int js = b.RuntimeToken(RuntimeMember.JsType), reference = b.plan.by_reference(-3);
        b.collection_foreach_guard = b.plan.method2(6, js, 0, -2, -5, -5, "IsCollectionForEach");
        b.collection_is_set = b.plan.method1(6, js, 0, -2, -5, "IsSetCollection");
        b.collection_number_length = b.plan.method1(6, js, 0, -6, -5, "NumberCollectionLength");
        b.collection_number_view = b.plan.reference("Tsnet.Runtime", "", "CollectionNumberView", valueType: true);
        b.collection_number_view_create = b.plan.method1(6, js, 0, b.collection_number_view, -5, "GetCollectionNumberView");
        b.collection_number_view_length = b.plan.method0(6, b.collection_number_view, 1, -6, "get_Length");
        b.collection_number_block = b.plan.reference("Tsnet.Runtime", "", "CollectionNumberBlock", valueType: true);
        b.collection_number_block_create = b.plan.method1(6, b.collection_number_view, 1, b.collection_number_block, -6, "GetBlock");
        b.collection_number_block_length = b.plan.method0(6, b.collection_number_block, 1, -6, "get_Length");
        b.collection_number_read = b.plan.method(6, b.collection_number_block, 1, -2, [-6, reference, reference], "TryRead");
        b.collection_key_read = b.plan.method(6, b.collection_number_block, 1, -2, [-6, reference], "TryReadKey");
        b.collection_foreach_from = b.plan.method(6, js, 0, -5, [-5, -5, -6], "CollectionForEachFrom");
    }

    // This independent emitter consumes the same bounded primitive-expression
    // proof as constructor arithmetic. Every named value is a raw double local.
    static void il_collection_number_expression(int entry, Dictionary<int, int> slots, int method, Compiler c, AssemblyPlan plan)
    {
        Node node = get_node(entry, c);
        if (node.kind == NodeKind.Name) {plan.instruction(method, 0xfe0c, slots[node.symbol]); return;}
        if (node.kind == NodeKind.Number) {plan.number(method, number(get_token(node.token, c).text, c)); return;}
        il_collection_number_expression(node.left, slots, method, c, plan);
        int operation = get_token(node.token, c).text;
        if (node.kind == NodeKind.Unary) {
            if (is_text(operation, text_minus, c)) plan.instruction(method, 0x65, 0);
        } else {
            il_collection_number_expression(node.right, slots, method, c, plan);
            plan.instruction(method, is_text(operation, text_plus, c) ? 0x58 : is_text(operation, text_minus, c) ? 0x59 : is_text(operation, text_star, c) ? 0x5a : 0x5b, 0);
        }
    }

    internal static CollectionAccumulator AnalyzeCollectionAccumulator(Node function, Compiler c)
    {
        if (function.left == 0 || function.right != 0 || function.fourth != 0 || function.internal_continuation) return null;
        var parameters = new List<int>();
        for (int parameter = function.children; parameter != 0; parameter = get_node(parameter, c).next) {
            Node p = get_node(parameter, c);
            if (p.kind != NodeKind.Variable || p.symbol == 0 || p.constant || p.left != 0 || p.right != 0 ||
                p.third != 0 || p.fourth != 0 || p.children != 0 || get_type(p.type, c).kind != TypeKind.Number || parameters.Count == 2) return null;
            parameters.Add(p.symbol);
        }
        Node body = get_node(function.left, c);
        int statement = body.kind == NodeKind.Block ? body.children : function.left;
        if (statement == 0) return null;
        Node expression = get_node(statement, c);
        if (expression.kind is not (NodeKind.Expression or NodeKind.Return) || expression.next != 0 || expression.left == 0) return null;
        if (expression.kind == NodeKind.Return && get_type(function.type, c).kind is not (TypeKind.Number or TypeKind.Any or TypeKind.Unknown or TypeKind.Void)) return null;
        Node assignment = get_node(expression.left, c);
        if (assignment.kind is not (NodeKind.Assign or NodeKind.Update) || assignment.left == 0 ||
            assignment.third != 0 || assignment.fourth != 0 || assignment.children != 0) return null;
        Node target = get_node(assignment.left, c);
        if (target.kind != NodeKind.Name || target.symbol == 0 || get_symbol(target.symbol, c).constant ||
            parameters.Contains(target.symbol) || get_type(target.type, c).kind != TypeKind.Number) return null;
        int operation = get_token(assignment.token, c).text;
        bool update = assignment.kind == NodeKind.Update;
        if (update && assignment.right != 0) return null;
        int opcode = is_text(operation, update ? text_increment : text_add_assign, c) ? 0x58
            : is_text(operation, update ? text_decrement : "-=", c) ? 0x59
            : !update && is_text(operation, "*=", c) ? 0x5a
            : !update && is_text(operation, "/=", c) ? 0x5b : 0;
        bool plain = !update && is_text(operation, text_assign, c);
        if (opcode == 0 && !plain) return null;
        if (!update) {
            if (assignment.right == 0) return null;
            Node rhs = get_node(assignment.right, c);
            if (plain && rhs.kind == NodeKind.Name && rhs.symbol == target.symbol) return null; // Preserve undefined in sum = sum.
            int budget = 64;
            if (!scalar_numeric_expression(assignment.right,
                value => get_node(value, c).kind == NodeKind.Name &&
                    (get_node(value, c).symbol == target.symbol || parameters.Contains(get_node(value, c).symbol)), c, ref budget)) return null;
        }
        return new(target.symbol, parameters, opcode, assignment.right, update, plain);
    }

    static void il_collection_accumulator(int symbol, Compiler c, IlBackend b)
    {
        if (b.collection_accumulator_sites == null) {
            b.collection_accumulator_sites = [];
            for (int i = 1; i <= c.node_store.count(); i++)
                if (il_collection_accumulator_site(i, c, out int value)) b.collection_accumulator_sites.Add(get_node(value, c).symbol);
        }
        if (!b.collection_accumulator_sites.Contains(symbol) || b.collection_accumulators.ContainsKey(symbol)) return;
        int context = b.function_contexts.at(symbol);
        if (context == 0 || AnalyzeCollectionAccumulator(get_node(get_symbol(symbol, c).function, c), c) is not { } proof) return;
        var (target, parameters, opcode, right, update, plain) = proof;
        if (b.capture_fields.at(target) == 0 || b.global_fields.at(target) != 0) return;
        int storage = b.capture_types.at(target), scope = b.capture_scopes.at(target);
        if (storage is not (-3 or -10) || scope == 0) return;
        for (int owner = context; owner != scope; owner = b.context_parents.at(owner))
            if (owner == 0 || b.context_parent_fields.at(owner) == 0) return;

        il_collection_number_references(b);
        int Generate(bool set)
        {
            int method = b.plan.method1(5, b.context_types.at(context), 0x86, -6, -5, "Visit_numbers_" + symbol + (set ? "_set" : ""));
            b.plan.method_implementation_attributes(method, (int)System.Reflection.MethodImplAttributes.NoInlining);
            // Independent locals/labels keep the outer method's emitter state intact.
            foreach (int type in new[] {-3, -6, -6, -3, -3, b.collection_number_view, b.collection_number_block, -6, -6}) b.plan.local(method, type);
            void Emit(int op, int operand = 0) => b.plan.instruction(method, op, operand);
            void Owner() {
                Emit(0xfe09, 0);
                for (int owner = context; owner != scope; owner = b.context_parents.at(owner)) Emit(0x7b, b.context_parent_fields.at(owner));
            }
            const int loop = 1, check = 2, commit = 3, done = 4, block = 5, outerCheck = 6, failed = 7;
            Emit(0x20, 0); Emit(0xfe0e, 1);
            Emit(0xfe09, 1); Emit(0x28, b.collection_number_view_create); Emit(0xfe0e, 5);
            Emit(0xfe0d, 5); Emit(0x28, b.collection_number_view_length); Emit(0xfe0e, 2);
            Emit(0xfe0c, 2); Emit(0x39, done);
            int flag = b.capture_flags.at(target);
            if (flag != 0) {Owner(); Emit(0x7b, flag); Emit(0x39, done);}
            Owner(); Emit(0x7b, b.capture_fields.at(target));
            if (storage == -10) Emit(0x28, b.RuntimeToken(RuntimeMember.NumberValue));
            Emit(0xfe0e, 0); Emit(0x38, outerCheck);
            Emit(-1, block);
            Emit(0xfe0d, 5); Emit(0xfe0c, 1); Emit(0x28, b.collection_number_block_create); Emit(0xfe0e, 6);
            Emit(0xfe0d, 6); Emit(0x28, b.collection_number_block_length); Emit(0xfe0e, 8);
            Emit(0x20, 0); Emit(0xfe0e, 7); Emit(0x38, check); Emit(-1, loop);
            Emit(0xfe0d, 6); Emit(0xfe0c, 7); Emit(0xfe0d, 3);
            if (!set) Emit(0xfe0d, 4);
            Emit(0x28, set ? b.collection_key_read : b.collection_number_read); Emit(0x39, failed);
            if (!plain) Emit(0xfe0c, 0);
            if (update) b.plan.number(method, 1);
            else {
                var slots = new Dictionary<int, int> {{target, 0}};
                for (int i = 0; i < parameters.Count; i++) slots.Add(parameters[i], set ? 3 : 3 + i);
                il_collection_number_expression(right, slots, method, c, b.plan);
            }
            if (!plain) Emit(opcode);
            Emit(0xfe0e, 0); Emit(0xfe0c, 7); Emit(0x20, 1); Emit(0x58); Emit(0xfe0e, 7);
            Emit(-1, check); Emit(0xfe0c, 7); Emit(0xfe0c, 8); Emit(0xfe05); Emit(0x3a, loop);
            Emit(0xfe0c, 1); Emit(0xfe0c, 8); Emit(0x58); Emit(0xfe0e, 1);
            Emit(-1, outerCheck); Emit(0xfe0c, 1); Emit(0xfe0c, 2); Emit(0xfe05); Emit(0x3a, block);
            Emit(0x38, commit);
            // The fallback cursor needs the global position, even when the
            // first entry of a later block failed its numeric check.
            Emit(-1, failed); Emit(0xfe0c, 1); Emit(0xfe0c, 7); Emit(0x58); Emit(0xfe0e, 1);
            Emit(-1, commit); Emit(0xfe0c, 1); Emit(0x39, done);
            Owner(); Emit(0xfe0c, 0);
            if (storage == -10) Emit(0x28, b.RuntimeToken(RuntimeMember.WrapNumber));
            Emit(0x7d, b.capture_fields.at(target));
            Emit(-1, done); Emit(0xfe0c, 1); Emit(0x2a);
            return method;
        }
        b.collection_accumulators.Add(symbol, (context, Generate(false), Generate(true)));
    }

    static bool il_collection_accumulator_call(int entry, Compiler c, IlBackend b)
    {
        if (!il_collection_accumulator_site(entry, c, out int callback) ||
            !b.collection_accumulators.TryGetValue(get_node(callback, c).symbol, out var plan)) return false;
        Node call = get_node(entry, c);
        int receiver = il_method_target(call.left, c, b), target = b.local(-5);
        b.emit(0xfe0e, target);
        int ordinary = b.label(), complete = b.label(), done = b.label(), next = b.local(-6);
        b.emit(0xfe0c, target); b.emit(0xfe0c, receiver); b.emit(0x28, b.collection_foreach_guard); b.emit(0x39, ordinary);
        int map = b.label(), visited = b.label();
        b.emit(0xfe0c, receiver); b.emit(0x28, b.collection_is_set); b.emit(0x39, map);
        b.load_context(plan.Context); b.emit(0xfe0c, receiver); b.emit(0x28, plan.SetMethod); b.emit(0x38, visited);
        b.mark(map); b.load_context(plan.Context); b.emit(0xfe0c, receiver); b.emit(0x28, plan.Method);
        b.mark(visited); b.emit(0xfe0e, next);
        b.emit(0xfe0c, next); b.emit(0xfe0c, receiver); b.emit(0x28, b.collection_number_length); b.op(0xfe04); b.emit(0x39, complete);
        b.emit(0xfe0c, receiver); il_boxed(callback, c, b); b.emit(0xfe0c, next); b.emit(0x28, b.collection_foreach_from);
        il_function_result(call.type, c, b); b.emit(0x38, done);
        b.mark(complete); b.call(RuntimeMember.Undefined); il_function_result(call.type, c, b); b.emit(0x38, done);
        b.mark(ordinary); b.emit(0xfe0c, target); b.emit(0xfe0c, receiver); il_boxed(callback, c, b);
        b.call(RuntimeMember.CallMethodArgument); il_function_result(call.type, c, b);
        b.mark(done);
        return true;
    }
}
