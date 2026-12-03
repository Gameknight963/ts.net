namespace Tsnet.Compiler;

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, (int Kind, int Receiver)> guarded_collection_calls = [];
    internal int collection_method_guard;
    internal int collection_number_reserve;
    internal readonly int[] collection_direct_methods = new int[4];
    internal readonly int[] collection_raw_methods = new int[4];
}

internal static partial class CompilerFunctions
{
    static void il_collection_loop_references(IlBackend b)
    {
        if (b.collection_method_guard != 0) return;
        int js = b.RuntimeToken(RuntimeMember.JsType);
        b.collection_method_guard = b.plan.method2(6, js, 0, -2, -5, -6, "GuardCollectionNumberMethod");
        b.collection_direct_methods[0] = b.plan.method(6, js, 0, -5, [-5, -10, -10], "CollectionSetNumbers");
        b.collection_direct_methods[1] = b.plan.method2(6, js, 0, -10, -5, -10, "CollectionGetNumber");
        b.collection_direct_methods[2] = b.plan.method2(6, js, 0, -2, -5, -10, "CollectionHasNumber");
        b.collection_direct_methods[3] = b.plan.method2(6, js, 0, -2, -5, -10, "CollectionDeleteNumber");
        b.collection_number_reserve = b.plan.method(6, js, 0, -1, [-5, -3, -3], "ReserveEmptyMapNumbers");
        b.collection_raw_methods[0] = b.plan.method(6, js, 0, -5, [-5, -3, -3], "CollectionSetRawNumbers");
        b.collection_raw_methods[1] = b.plan.method2(6, js, 0, -10, -5, -3, "CollectionGetNumberKey");
        b.collection_raw_methods[2] = b.plan.method2(6, js, 0, -2, -5, -3, "CollectionHasNumberKey");
        b.collection_raw_methods[3] = b.plan.method2(6, js, 0, -2, -5, -3, "CollectionDeleteNumberKey");
    }

    static bool il_guarded_collection_call(int entry, Compiler c, IlBackend b)
    {
        if (!b.guarded_collection_calls.TryGetValue(entry, out var call)) return false;
        bool raw = true;
        for (int argument = get_node(entry, c).children; argument != 0; argument = get_node(argument, c).next) {
            Node n = get_node(argument, c);
            if (!il_defined(argument, c) && !(n.kind == NodeKind.Name && b.raw_slot(n.symbol) is -3 or -6)) raw = false;
        }
        b.emit(0xfe0c, call.Receiver);
        for (int argument = get_node(entry, c).children; argument != 0; argument = get_node(argument, c).next) {
            if (raw) il_number(argument, c, b);
            else il_expression(argument, c, b);
        }
        b.emit(0x28, raw ? b.collection_raw_methods[call.Kind] : b.collection_direct_methods[call.Kind]);
        if (call.Kind == 0) il_function_result(get_node(entry, c).type, c, b);
        else if (call.Kind >= 2) b.call(RuntimeMember.WrapBoolean);
        return true;
    }

    internal static Dictionary<int, (int Kind, int Symbol, int Node)> AnalyzeCollectionMethodLoop(int entry,
        Compiler c, Vector<int> parents, Func<int, bool> local, Func<int, bool> primitiveName,
        Func<int, bool> written)
    {
        Node loop = get_node(entry, c);
        if (loop.kind != NodeKind.For || loop.left == 0 || loop.right == 0 || loop.third == 0 || loop.fourth == 0) return null;
        int bindingEntry = il_loop_binding(entry, c), parent = parents.at(entry);
        if (bindingEntry == 0) return null;
        Node binding = get_node(bindingEntry, c);
        if (binding.kind != NodeKind.Variable || !local(binding.symbol) || binding.left == 0 || get_node(binding.left, c).kind != NodeKind.Number ||
            parent == 0 || get_node(parent, c).kind != NodeKind.Block) return null;
        var initialized = new HashSet<int>();
        bool reached = false;
        for (int statement = get_node(parent, c).children; statement != 0; statement = get_node(statement, c).next) {
            if (statement == entry) {reached = true; break;}
            Node n = get_node(statement, c);
            if (n.kind == NodeKind.Variable && n.symbol != 0 && n.left != 0) initialized.Add(n.symbol);
        }
        if (!reached) return null;
        bool PrimitiveName(int value)
        {
            Node n = get_node(value, c);
            return n.kind == NodeKind.Name && local(n.symbol) && primitiveName(n.symbol);
        }
        var calls = new Dictionary<int, (int Kind, int Symbol, int Node)>();
        int budget = 512;
        bool Operator(Node n, params string[] allowed)
        {
            foreach (string operation in allowed) if (is_text(get_token(n.token, c).text, operation, c)) return true;
            return false;
        }
        bool Primitive(int value, bool discarded = false)
        {
            if (value == 0 || --budget < 0) return false;
            Node n = get_node(value, c);
            if (n.kind is NodeKind.Number or NodeKind.Boolean) return true;
            if (n.kind == NodeKind.Name) return PrimitiveName(value);
            if (n.kind is NodeKind.Assert or NodeKind.Unary or NodeKind.Binary or NodeKind.Update or NodeKind.Assign &&
                (n.left == 0 || n.third != 0 || n.fourth != 0 || n.children != 0)) return false;
            if (n.kind == NodeKind.Assert) return n.right == 0 && get_type(n.type, c).kind is TypeKind.Number or TypeKind.Boolean &&
                get_type(get_node(n.left, c).type, c).kind == get_type(n.type, c).kind && Primitive(n.left);
            if (n.kind == NodeKind.Unary) return n.right == 0 && Operator(n, "+", "-", "!", "~") &&
                get_type(n.type, c).kind is TypeKind.Number or TypeKind.Boolean && Primitive(n.left);
            if (n.kind == NodeKind.Binary) return Operator(n, "+", "-", "*", "/", "%", "**", "<", "<=", ">", ">=",
                "==", "===", "!=", "!==", "&&", "||", "&", "|", "^", "<<", ">>", ">>>") &&
                get_type(n.type, c).kind is TypeKind.Number or TypeKind.Boolean && Primitive(n.left) && Primitive(n.right);
            if (n.kind == NodeKind.Update) return n.right == 0 && PrimitiveName(n.left) && Operator(n, "++", "--");
            if (n.kind == NodeKind.Assign) return Operator(n, "=", "+=", "-=", "*=", "/=", "%=", "**=", "&=", "|=", "^=",
                "<<=", ">>=", ">>>=", "&&=", "||=", "??=") && PrimitiveName(n.left) && Primitive(n.right);
            if (n.kind != NodeKind.Call || n.left == 0 || n.children == 0 || n.right != 0 || n.third != 0 || n.fourth != 0) return false;
            Node target = get_node(n.left, c);
            if (target.kind != NodeKind.Property || target.left == 0 || target.right != 0 || target.third != 0 || target.fourth != 0 || target.children != 0) return false;
            Node receiver = get_node(target.left, c);
            if (receiver.kind != NodeKind.Name || !local(receiver.symbol) || !initialized.Contains(receiver.symbol) || written(receiver.symbol)) return false;
            int kind = is_text(target.name, "set", c) ? 0 : is_text(target.name, "get", c) ? 1
                : is_text(target.name, "has", c) ? 2 : is_text(target.name, "delete", c) ? 3 : -1;
            if (kind < 0 || kind == 0 && !discarded || kind == 1 && get_type(n.type, c).kind != TypeKind.Number ||
                kind >= 2 && get_type(n.type, c).kind != TypeKind.Boolean ||
                kind == 0 && get_type(n.type, c).kind is not (TypeKind.Any or TypeKind.Unknown or TypeKind.Void)) return false;
            int count = 0;
            for (int argument = n.children; argument != 0; argument = get_node(argument, c).next)
                if (++count > 2 || get_type(get_node(argument, c).type, c).kind != TypeKind.Number || !Primitive(argument)) return false;
            if (count != (kind == 0 ? 2 : 1)) return false;
            calls[value] = (kind, receiver.symbol, target.left);
            return true;
        }
        bool Body(int value)
        {
            Node n = get_node(value, c);
            if (n.kind == NodeKind.Expression) return Primitive(n.left, discarded: true);
            if (n.kind != NodeKind.Block) return false;
            int count = 0;
            for (int statement = n.children; statement != 0; statement = get_node(statement, c).next)
                if (++count > 32 || !Body(statement)) return false;
            return true;
        }
        return Primitive(loop.right) && Primitive(loop.third) && Body(loop.fourth) && calls.Count != 0 ? calls : null;
    }

    static bool il_collection_method_loop(int entry, int result, int counter, int bound, Compiler c, IlBackend b)
    {
        bool Local(int symbol) => symbol != 0 && b.capture_fields.at(symbol) == 0 && b.global_fields.at(symbol) == 0;
        bool PrimitiveStorage(int symbol)
        {
            int storage = b.raw_slot(symbol);
            if (storage == 0) storage = b.type(get_symbol(symbol, c).type, c);
            return storage is -3 or -10 or -6 or -2 or -11;
        }
        var calls = AnalyzeCollectionMethodLoop(entry, c, b.node_parents, Local, PrimitiveStorage,
            symbol => b.written_symbols.at(symbol) != 0);
        if (calls == null) return false;
        Node binding = get_node(il_loop_binding(entry, c), c);

        // Both versions must initialize the same binding. In particular, a var
        // counter can be read after the loop, whichever branch ran.
        int reused = b.iteration_vars.at(binding.symbol);
        if (reused == 0) {
            int storage = b.raw_slot(binding.symbol);
            b.slots.at_mut(binding.symbol) = b.local(storage != 0 ? storage : b.type(binding.type, c));
            b.iteration_vars.at_mut(binding.symbol) = 1;
        }
        il_collection_loop_references(b);
        var receivers = new Dictionary<int, int>();
        var guards = new HashSet<(int Symbol, int Kind)>();
        int fallback = b.label(), done = b.label();
        foreach (var call in calls.Values) {
            if (!receivers.TryGetValue(call.Symbol, out int receiver)) {
                receiver = b.local(-5); receivers.Add(call.Symbol, receiver);
                il_boxed(call.Node, c, b); b.emit(0xfe0e, receiver);
            }
            if (guards.Add((call.Symbol, call.Kind))) {
                b.emit(0xfe0c, receiver); b.emit(0x20, call.Kind); b.emit(0x28, b.collection_method_guard); b.emit(0x39, fallback);
            }
        }
        // The counted-loop proof gives a stable bound and distinct integer
        // keys when the key is the counter itself. Reserve only after guards.
        if (counter != 0 && calls.Count == 1) {
            var call = calls.Values.First();
            Node key = get_node(get_node(calls.Keys.First(), c).children, c);
            if (call.Kind == 0 && key.kind == NodeKind.Name && key.symbol == counter) {
                b.emit(0xfe0c, receivers[call.Symbol]);
                il_number(binding.left, c, b); b.emit(0xfe0c, bound);
                b.emit(0x28, b.collection_number_reserve);
            }
        }
        foreach (var call in calls) b.guarded_collection_calls.Add(call.Key, (call.Value.Kind, receivers[call.Value.Symbol]));
        il_loop_code(entry, result, counter, bound, c, b);
        foreach (int call in calls.Keys) b.guarded_collection_calls.Remove(call);
        b.emit(0x38, done); b.mark(fallback);
        il_loop_code(entry, result, counter, bound, c, b); b.mark(done);
        b.iteration_vars.at_mut(binding.symbol) = reused;
        return true;
    }
}
