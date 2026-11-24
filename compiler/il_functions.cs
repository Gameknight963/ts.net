namespace Tsnet.Compiler;

using static Tsnet.Compiler.CompilerFunctions;



internal sealed partial class IlBackend
{
    internal readonly HashSet<int> array_value_callbacks = [];
    internal readonly HashSet<int> array_reduce_value_callbacks = [];
    internal readonly HashSet<int> functions_without_body_delegates = [];
}

internal static partial class CompilerFunctions
{
    internal static bool il_uses_arguments(int symbol, Compiler c)
    {
        int function = get_symbol(symbol, c).function;
        int receiver = function == 0 ? 0 : get_node(function, c).fourth;
        return receiver != 0 && get_node(receiver, c).name != 0;
    }
    internal static bool il_suspending_function(int symbol, Compiler c)
    {
        int function = get_symbol(symbol, c).function;
        return function != 0 && get_node(function, c).right != 0;
    }
    internal static int il_direct_function(int entry, Compiler c, IlBackend b)
    {
        Node n = get_node(entry, c);
        if (n.symbol != 0 && il_suspending_function(n.symbol, c)) return 0;
        if (n.kind == NodeKind.FunctionValue) { return il_uses_arguments(n.symbol, c) ? 0 : n.symbol; }
        if (n.kind != NodeKind.Name || n.symbol == 0) { return 0; }
        if (get_symbol(n.symbol, c).function != 0)
        {
            if (il_uses_arguments(n.symbol, c)) return 0;
            Node function = get_node(get_symbol(n.symbol, c).function, c);
            return b.function_contexts.at(n.symbol) == 0 || function.constant ? n.symbol : 0;
        }
        int target = (int)b.function_targets.at(n.symbol);
        return target != 0 && (b.function_contexts.at(target) != 0 || il_uses_arguments(target, c) || il_suspending_function(target, c)) ? 0 : target;
    }
    internal static int il_predicate_reference(int entry, Compiler c, IlBackend b)
    {
        Node n = get_node(entry, c);
        while (n.kind == NodeKind.Assert) { n = get_node(n.left, c); }
        if (n.kind >= NodeKind.NumberIsNaNFunction && n.kind <= NodeKind.NumberIsSafeIntegerFunction)
        {
            return (int)n.kind - (int)NodeKind.NumberIsNaNFunction + 1;
        }
        return n.kind == NodeKind.Name ? b.predicate_targets.at(n.symbol) : 0;
    }
    internal static void il_prepare_function_values(int program, Compiler c, IlBackend b)
    {
        for (int i = 1; i <= c.node_store.count(); i++)
        {
            Node n = get_node(i, c);
            if (n.kind == NodeKind.FunctionValue && n.symbol != 0) b.function_values_needed.at_mut(n.symbol) = 1;
            if (n.kind == NodeKind.Variable && n.left != 0 && n.fourth == 0 && b.written_symbols.at(n.symbol) == 0 && get_node((int)b.node_parents.at(i), c).kind != NodeKind.Function)
            {
                Node value = get_node(n.left, c); int target = 0;
                if (value.kind == NodeKind.FunctionValue && b.function_contexts.at(value.symbol) == 0) { target = value.symbol; }
                if (value.kind == NodeKind.Name && get_symbol(value.symbol, c).function != 0 && b.function_contexts.at(value.symbol) == 0) { target = value.symbol; }
                b.function_targets.at_mut(n.symbol) = (int)target;
            }
        }
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int i = 1; i <= c.node_store.count(); i++)
            {
                Node n = get_node(i, c);
                // Defaults can be replaced by callers; var bindings are hoisted.
                if (n.kind != NodeKind.Variable || n.left == 0 || n.fourth != 0 || b.written_symbols.at(n.symbol) != 0 ||
                    get_node((int)b.node_parents.at(i), c).kind == NodeKind.Function) { continue; }
                if (b.predicate_targets.at(n.symbol) == 0)
                {
                    int target = il_predicate_reference(n.left, c, b);
                    if (target != 0) { b.predicate_targets.at_mut(n.symbol) = target; changed = true; }
                }
                Node value = get_node(n.left, c);
                if (b.function_targets.at(n.symbol) == 0 && value.kind == NodeKind.Name)
                {
                    int target = il_direct_function(n.left, c, b);
                    if (target != 0) { b.function_targets.at_mut(n.symbol) = (int)target; changed = true; }
                }
            }
        }
        for (int i = 1; i <= c.node_store.count(); i++)
        {
            Node n = get_node(i, c);
            if (n.kind != NodeKind.Name || n.symbol == 0) { continue; }
            Node parent = get_node((int)b.node_parents.at(i), c);
            bool direct = parent.kind == NodeKind.Call && parent.left == i && il_direct_function(i, c, b) != 0;
            if (!direct) { b.function_values_needed.at_mut(n.symbol) = 1; }
            if (get_symbol(n.symbol, c).function != 0)
            {
                if (b.written_symbols.at(n.symbol) != 0) { fail(n.token, "reassigning function declarations needs lowering", c); }
                if (!direct && get_node(get_symbol(n.symbol, c).function, c).constant) { fail(n.token, "named function expression self values need lowering", c); }
                if (!direct && b.function_caches.at(n.symbol) == 0)
                {
                    Vector<byte> name = numbered_name('c', get_symbol(n.symbol, c).id);
                    b.function_caches.at_mut(n.symbol) = b.plan.field(program, 0x13, -5, name.view());
                }
            }
        }
        for (int i = 1; i <= c.node_store.count(); i++)
        {
            Node n = get_node(i, c);
            if (n.symbol == 0 || (n.kind != NodeKind.FunctionValue &&
                (n.kind != NodeKind.Name || b.function_caches.at(n.symbol) == 0))) continue;
            if (get_symbol(n.symbol, c).function == 0 || b.function_contexts.at(n.symbol) != 0 ||
                b.function_body_caches.at(n.symbol) != 0) continue;
            if (get_node(get_symbol(n.symbol, c).function, c).internal_continuation) continue;
            Vector<byte> name = numbered_name('d', get_symbol(n.symbol, c).id);
            b.function_body_caches.at_mut(n.symbol) = b.plan.field(program, 0x13, b.RuntimeToken(RuntimeMember.FunctionBodyType), name.view());
        }
        il_prepare_promise_handlers(program, c, b);
    }
    internal static int il_numeric_function(int symbol, Compiler c)
    {
        Node f = get_node(get_symbol(symbol, c).function, c);
        if (get_type(f.type, c).kind != TypeKind.Number) { return -1; }
        int count = 0; int parameter = f.children;
        while (parameter != 0)
        {
            Node p = get_node(parameter, c);
            if (p.third != 0 || get_type(p.type, c).kind != TypeKind.Number || ++count > 2) { return -1; }
            parameter = p.next;
        }
        return count;
    }
    // The frontend has checked these types. A receiver slot also carries
    // arguments/new.target bookkeeping, so those functions retain generic calls.
    internal static int il_numeric_array_callback(int symbol, Compiler c)
        => il_numeric_parameters(symbol, false, c);
    internal static int il_numeric_parameters(int symbol, bool allowAsync, Compiler c)
    {
        Node f = get_node(get_symbol(symbol, c).function, c);
        if (f.fourth != 0) return -1;
        if (f.right != 0 && (!allowAsync || is_text(get_node(f.right, c).name, "generator", c) ||
            is_text(get_node(f.right, c).name, "async generator", c))) return -1;
        int count = 0;
        for (int parameter = f.children; parameter != 0; parameter = get_node(parameter, c).next)
        {
            Node p = get_node(parameter, c);
            if (p.third != 0 || get_type(p.type, c).kind != TypeKind.Number || ++count > 2) return -1;
        }
        return count;
    }
    internal static bool il_source_array_callback(int symbol, Compiler c)
    {
        Node f = get_node(get_symbol(symbol, c).function, c);
        if (f.fourth != 0 || f.right != 0) return false;
        int parameter = f.children;
        for (int i = 0; i < 3; i++)
        {
            if (parameter == 0) return false;
            Node p = get_node(parameter, c); TypeKind kind = get_type(p.type, c).kind;
            if (p.third != 0 || (i < 2 ? kind != TypeKind.Number : kind is not (TypeKind.Array or TypeKind.Shape or TypeKind.Any or TypeKind.Unknown))) return false;
            parameter = p.next;
        }
        return parameter == 0;
    }
    internal static void il_prepare_array_value_callbacks(Compiler c, IlBackend b)
    {
        var initializers = new Dictionary<int, int>();
        int function(int entry)
        {
            Node value = get_node(entry, c);
            while (value.kind == NodeKind.Assert) value = get_node(value.left, c);
            if (value.kind == NodeKind.FunctionValue) return value.symbol;
            if (value.kind != NodeKind.Name || value.symbol == 0) return 0;
            if (get_symbol(value.symbol, c).function != 0) return value.symbol;
            return initializers.TryGetValue(value.symbol, out int target) ? target : b.function_targets.at(value.symbol);
        }
        // This only chooses which function classes expose an optional entry;
        // it never assumes an alias still holds its initializer at runtime.
        for (int i = 1; i <= c.node_store.count(); i++)
        {
            Node binding = get_node(i, c);
            if (binding.kind != NodeKind.Variable || binding.symbol == 0 || binding.left == 0) continue;
            Node value = get_node(binding.left, c);
            while (value.kind == NodeKind.Assert) value = get_node(value.left, c);
            if (value.kind == NodeKind.FunctionValue) initializers[binding.symbol] = value.symbol;
        }
        for (int i = 1; i <= c.node_store.count(); i++)
        {
            Node call = get_node(i, c);
            if (call.kind != NodeKind.Call || call.children == 0) continue;
            Node target = get_node(call.left, c);
            while (target.kind == NodeKind.Assert) target = get_node(target.left, c);
            int name = target.kind == NodeKind.Property && target.fourth == 0 ? target.name
                : target.kind == NodeKind.Index && get_node(target.right, c).kind == NodeKind.String ? get_token(get_node(target.right, c).token, c).text : 0;
            if (name != 0 && (is_text(name, "reduce", c) || is_text(name, "reduceRight", c))) {
                int reducer = function(call.children);
                if (reducer != 0) b.array_reduce_value_callbacks.Add(reducer);
                continue;
            }
            if (name != 0 && (is_text(name, "then", c) || is_text(name, "catch", c))) {
                int fulfilled = function(call.children);
                if (fulfilled != 0) b.array_value_callbacks.Add(fulfilled);
                int second = get_node(call.children, c).next;
                if (second != 0 && is_text(name, "then", c)) {
                    int rejected = function(second);
                    if (rejected != 0) b.array_value_callbacks.Add(rejected);
                }
                continue;
            }
            if (name == 0 || !(is_text(name, "map", c) || is_text(name, "filter", c) || is_text(name, "forEach", c) ||
                is_text(name, "every", c) || is_text(name, "some", c) || is_text(name, "find", c) ||
                is_text(name, "findIndex", c) || is_text(name, "findLast", c) || is_text(name, "findLastIndex", c))) continue;
            int symbol = function(call.children);
            if (symbol != 0) b.array_value_callbacks.Add(symbol);
        }
    }
    internal static bool il_value_callback(int symbol, Compiler c, IlBackend b)
    {
        return b.array_value_callbacks.Contains(symbol) && il_single_value_function(symbol, c);
    }
    internal static bool il_single_value_function(int symbol, Compiler c)
    {
        Node function = get_node(get_symbol(symbol, c).function, c);
        if (function.fourth != 0 || function.right != 0) return false;
        if (function.children == 0) return true;
        Node parameter = get_node(function.children, c);
        return parameter.symbol != 0 && parameter.next == 0 && parameter.right == 0 &&
            parameter.third == 0 && parameter.fourth == 0 && parameter.children == 0;
    }
    internal static bool il_reduce_value_callback(int symbol, Compiler c, IlBackend b)
    {
        if (!b.array_reduce_value_callbacks.Contains(symbol)) return false;
        Node function = get_node(get_symbol(symbol, c).function, c);
        if (function.fourth != 0 || function.right != 0 || get_type(function.type, c).kind != TypeKind.Number || function.children == 0) return false;
        Node first = get_node(function.children, c);
        if (first.next == 0 || get_type(first.type, c).kind != TypeKind.Number) return false;
        Node second = get_node(first.next, c);
        if (second.next != 0 || get_type(second.type, c).kind is TypeKind.Number or TypeKind.Void) return false;
        return ordinary(first) && ordinary(second);
        static bool ordinary(Node parameter) => parameter.symbol != 0 && parameter.right == 0 && parameter.third == 0 && parameter.fourth == 0 && parameter.children == 0;
    }
    internal static int il_numeric_value_function(int symbol, Compiler c)
    {
        Node function = get_node(get_symbol(symbol, c).function, c);
        if (function.fourth != 0 || function.right != 0 || get_type(function.type, c).kind != TypeKind.Number) return -1;
        int count = 0;
        for (int parameter = function.children; parameter != 0; parameter = get_node(parameter, c).next)
        {
            Node p = get_node(parameter, c);
            if (++count > 2 || get_type(p.type, c).kind == TypeKind.Void || p.symbol == 0 ||
                p.right != 0 || p.third != 0 || p.fourth != 0 || p.children != 0) return -1;
        }
        // Initializers run in the shared body, after the same argument conversions.
        return count;
    }
    internal static bool il_function_returns(int entry, Compiler c)
    {
        Node n = get_node(entry, c);
        if (n.kind == NodeKind.Return) { return true; }
        if (n.kind == NodeKind.Block)
        {
            int child = n.children; if (child == 0) { return false; }
            while (get_node(child, c).next != 0) { child = get_node(child, c).next; }
            return il_function_returns(child, c);
        }
        if (n.kind == NodeKind.If && n.third != 0) { return il_function_returns(n.right, c) && il_function_returns(n.third, c); }
        return false;
    }
    internal static bool il_raw_numeric_function(int entry, Compiler c, IlBackend b)
    {
        Node f = get_node(entry, c);
        if (b.function_contexts.at(f.symbol) != 0 || il_owns_context(entry, c, b) || il_numeric_function(f.symbol, c) < 0 || !il_function_returns(f.left, c)) { return false; }
        int parameter = f.children;
        while (parameter != 0) { Node p = get_node(parameter, c); if (p.left != 0 || b.written_symbols.at(p.symbol) != 0) { return false; } parameter = p.next; }
        foreach (int i in b.FunctionNodes(entry, c))
        {
            Node n = get_node(i, c);
            if (n.kind == NodeKind.Return && (n.left == 0 || !il_defined(n.left, c) || get_type(get_node(n.left, c).type, c).kind != TypeKind.Number)) { return false; }
            if (n.kind != NodeKind.Name) { continue; }
            parameter = f.children; bool argument = false;
            while (parameter != 0) { Node p = get_node(parameter, c); if (p.symbol == n.symbol) { argument = true; break; } parameter = p.next; }
            if (!argument) { continue; }
            Node parent = get_node((int)b.node_parents.at(i), c);
            // Arithmetic converts undefined to NaN. Returning, testing, storing,
            // or forwarding the original parameter would distinguish the two.
            if (parent.type == 0 || get_type(parent.type, c).kind != TypeKind.Number) { return false; }
            if (parent.kind == NodeKind.Binary || parent.kind == NodeKind.Unary) { continue; }
            if (parent.kind == NodeKind.Assign && !is_text(get_token(parent.token, c).text, text_assign, c) && !il_logical_assignment(get_token(parent.token, c).text, c)) { continue; }
            return false;
        }
        return true;
    }
    internal static void il_raw_function_body(int entry, Compiler c, IlBackend b)
    {
        Node f = get_node(entry, c); int method = b.raw_functions.at(f.symbol); if (method == 0) { return; }
        b.begin(method); b.raw_function_return = true; int parameter = f.children; int index = 0;
        while (parameter != 0) { Node p = get_node(parameter, c); b.slots.at_mut(p.symbol) = -(++index); b.raw_slots.at_mut(p.symbol) = -3; parameter = p.next; }
        il_prepare_iteration_vars(entry, c, b); il_statement(f.left, f.type, c, b);
        b.plan.number(b.method, 0); b.op(0x2a); b.raw_function_return = false;
        parameter = f.children; while (parameter != 0) { Node p = get_node(parameter, c); b.raw_slots.at_mut(p.symbol) = 0; parameter = p.next; }
    }
    internal static void il_function_class(int symbol, Compiler c, IlBackend b)
    {
        int count = il_numeric_function(symbol, c);
        int callback = il_numeric_array_callback(symbol, c);
        int numeric_arguments = il_numeric_parameters(symbol, true, c);
        bool source_callback = il_source_array_callback(symbol, c);
        bool continuation = get_node(get_symbol(symbol, c).function, c).internal_continuation;
        bool value_callback = il_value_callback(symbol, c, b);
        bool single_argument = b.function_values_needed.at(symbol) != 0 && il_single_value_function(symbol, c);
        bool reduce_callback = il_reduce_value_callback(symbol, c, b);
        int value_count = b.function_values_needed.at(symbol) != 0 ? il_numeric_value_function(symbol, c) : -1;
        bool value_pair = value_count == 2;
        int receiver_count = il_numeric_receiver_function(symbol, c);
        if (receiver_count < 0) receiver_count = il_counted_arguments_function(symbol, c, b);
        int receiver_arguments = il_class_receiver_arguments(symbol, c, b);
        int constructor_parameter = il_constructor_parameter(symbol, c);
        bool zero_constructor = b.function_values_needed.at(symbol) != 0 && il_zero_constructor(symbol, c);
        bool constructor_entry = constructor_parameter != 0 || zero_constructor;
        bool generic_function = b.function_values_needed.at(symbol) != 0 && get_node(get_symbol(symbol, c).function, c).fourth == 0;
        bool receiver_class = receiver_count >= 0 || receiver_arguments >= 0 || constructor_entry && get_node(get_symbol(symbol,c).function,c).fourth != 0;
        if (receiver_arguments < 0 && !constructor_entry && !generic_function && count < 0 && numeric_arguments < 0 && !source_callback && !continuation && !value_callback && !single_argument && !reduce_callback && value_count < 0 && receiver_count < 0) return;
        Vector<byte> name = numbered_name('F', get_symbol(symbol, c).id);
        bool direct_method = receiver_arguments >= 0 &&
            !b.object_home_functions.Contains(symbol) && !b.function_class_types.ContainsKey(symbol);
        int parent = b.RuntimeToken(direct_method ? RuntimeMember.MethodFunctionType :
            receiver_class ? RuntimeMember.ReceiverFunctionType : RuntimeMember.FunctionType);
        if (!b.function_class_types.TryGetValue(symbol, out int type)) {
            type = b.plan.type(name.view(), parent, 0x101); b.function_class_types[symbol] = type;
        }
        Vector<int> parameters = new Vector<int>(); parameters.push(-5); parameters.push(-5); parameters.push(-4); parameters.push(-6);
        int context = b.function_contexts.at(symbol); int environment_field = 0;
        if (context != 0) { int environment_type = b.context_types.at((int)context); parameters.push(environment_type); environment_field = b.plan.field(type, 0x26, environment_type, "environment"); }
        int constructor = b.plan.method(5, type, 0x1886, -1, parameters.view(), ".ctor");
        b.function_constructors.at_mut(symbol) = constructor; b.begin(constructor);
        for (int i = 0; i < 5; i++) { b.emit(0xfe09, i); }
        b.call(direct_method ? RuntimeMember.MethodFunctionConstructor :
            receiver_class ? RuntimeMember.ReceiverFunctionConstructor : RuntimeMember.FunctionConstructor);
        if (context != 0) { b.emit(0xfe09, 0); b.emit(0xfe09, 5); b.emit(0x7d, environment_field); }
        b.op(0x2a);
        if ((!receiver_class || direct_method) && c.function_sources.TryGetValue(get_symbol(symbol, c).function, out int sourceText)) {
            b.functions_without_body_delegates.Add(symbol);
            b.begin(b.plan.method0(5, type, 0xc6, -4, "GetSourceText"));
            il_text(sourceText, c, b); b.op(0x2a);
        }
        if (b.function_values_needed.at(symbol) != 0)
        {
            b.begin(b.plan.method0(5, type, 0xc6, -5, "GetCallProperty"));
            b.emit(0xfe09, 0); b.call(RuntimeMember.ReadFunctionCallProperty); b.op(0x2a);
            b.begin(b.plan.method0(5, type, 0xc6, -5, "GetApplyProperty"));
            b.emit(0xfe09, 0); b.call(RuntimeMember.ReadFunctionApplyProperty); b.op(0x2a);
        }
        il_apply_array_override(symbol, type, c, b);
        il_fresh_class_factory(symbol, type, context, environment_field, c, b);
        if (direct_method) il_method_array_arguments(symbol, type, context, environment_field, c, b);
        if (receiver_arguments >= 0) il_class_receiver_argument_methods(symbol, receiver_arguments, type, context, environment_field, c, b);
        if (constructor_parameter != 0) il_constructor_methods(symbol, constructor_parameter, type, context, environment_field, c, b);
        if (zero_constructor) il_zero_constructor_method(symbol, type, context, environment_field, c, b);
        if (receiver_class && receiver_count < 0) return;
        if (receiver_count >= 0)
        {
            il_numeric_receiver_methods(symbol, type, context, environment_field, receiver_count, c, b);
            return;
        }
        // Call the same adapter as the stored delegate. Compiler-only
        // continuations can omit that delegate entirely.
        for (int receiver = 0; receiver < 2; receiver++)
        {
            int method = receiver == 0 ? b.plan.method1(5, type, 0xc6, -5, -7, "Invoke")
                : b.plan.method2(5, type, 0xc6, -5, -5, -7, "InvokeWithReceiver");
            b.begin(method);
            if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
            b.emit(0xfe09, receiver + 1);
            b.emit(0x28, b.function_adapters.at(symbol)); b.op(0x2a);
        }
        Node definition = get_node(get_symbol(symbol, c).function, c);
        for (int bound = 0; single_argument && bound <= 1; bound++)
        {
            b.begin(bound == 0 ? b.plan.method1(5, type, 0xc6, -5, -5, "InvokeArgument1")
                : b.plan.method2(5, type, 0xc6, -5, -5, -5, "InvokeReceiverArgument1"));
            if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
            if (definition.children != 0)
            {
                b.emit(0xfe09, bound + 1); b.from_object(get_node(definition.children, c).type, c);
            }
            b.emit(0x28, b.function(symbol));
            if (get_type(definition.type, c).kind == TypeKind.Void) b.call(RuntimeMember.Undefined);
            else b.box(definition.type, c);
            b.op(0x2a);
        }
        if (value_pair)
        {
            Vector<int> pair = new Vector<int>(); pair.push(-5); pair.push(-5); pair.push(-5);
            int pair_method = b.plan.method(5, type, 0xc6, -10, pair.view(), "InvokeValuePairNumber");
            b.begin(pair_method);
            if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
            Node first = get_node(definition.children, c), second = get_node(first.next, c);
            b.emit(0xfe09, 2); b.from_object(first.type, c);
            b.emit(0xfe09, 3); b.from_object(second.type, c);
            b.emit(0x28, b.function(symbol)); b.op(0x2a);
            pair.push(-2);
            b.begin(b.plan.method(5, type, 0xc6, -10, pair.view(), "InvokeValuePairNumber"));
            for (int argument = 0; argument < 4; argument++) b.emit(0xfe09, argument);
            b.emit(0x28, pair_method); b.op(0x2a);
            TypeKind second_kind = get_type(second.type, c).kind;
            if (second_kind is TypeKind.Number or TypeKind.Any or TypeKind.Unknown)
            {
                Vector<int> mixed = new Vector<int>(); mixed.push(-5); mixed.push(-5); mixed.push(-10);
                int mixed_method = b.plan.method(5, type, 0xc6, -10, mixed.view(), "InvokeValueNumber");
                b.begin(mixed_method);
                if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
                b.emit(0xfe09, 2); b.from_object(first.type, c);
                b.emit(0xfe09, 3);
                if (second_kind != TypeKind.Number) b.call(RuntimeMember.BoxNumber);
                b.emit(0x28, b.function(symbol)); b.op(0x2a);
                mixed.push(-2);
                b.begin(b.plan.method(5, type, 0xc6, -10, mixed.view(), "InvokeValueNumber"));
                for (int argument = 0; argument < 4; argument++) b.emit(0xfe09, argument);
                b.emit(0x28, mixed_method); b.op(0x2a);
            }
        }
        if (value_callback || continuation && definition.fourth == 0 && definition.children != 0 &&
            get_node(definition.children, c).next == 0 && get_node(definition.children, c).left == 0 && get_node(definition.children, c).third == 0)
        {
            int method = b.plan.method1(5, type, 0xc6, -5, -5, "InvokeContinuation");
            b.begin(method);
            if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
            if (definition.children != 0)
            {
                b.emit(0xfe09, 1); b.from_object(get_node(definition.children, c).type, c);
            }
            b.emit(0x28, b.function(symbol));
            if (get_type(definition.type, c).kind == TypeKind.Void) b.call(RuntimeMember.Undefined);
            else b.box(definition.type, c);
            b.op(0x2a);
        }
        if (reduce_callback)
        {
            b.begin(b.plan.method0(5, type, 0xc6, -2, "SupportsArrayReduceValueNumber"));
            b.emit(0x20, 1); b.op(0x2a);
            b.begin(b.plan.method2(5, type, 0xc6, -10, -10, -5, "InvokeArrayReduceValueNumber"));
            if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
            b.emit(0xfe09, 1); b.emit(0xfe09, 2);
            Node second = get_node(get_node(definition.children, c).next, c);
            b.from_object(second.type, c);
            b.emit(0x28, b.function(symbol)); b.op(0x2a);
        }
        if (value_callback)
        {
            b.begin(b.plan.method0(5, type, 0xc6, -2, "SupportsArrayValue"));
            b.emit(0x20, 1); b.op(0x2a);
            if (get_type(definition.type, c).kind == TypeKind.Number)
            {
                b.begin(b.plan.method0(5, type, 0xc6, -2, "SupportsArrayValueNumber"));
                b.emit(0x20, 1); b.op(0x2a);
                b.begin(b.plan.method1(5, type, 0xc6, -10, -5, "InvokeArrayValueNumber"));
                if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
                if (definition.children != 0) { b.emit(0xfe09, 1); b.from_object(get_node(definition.children, c).type, c); }
                b.emit(0x28, b.function(symbol)); b.op(0x2a);
            }
        }
        if (count >= 0 || value_count >= 0)
        {
            int numeric_count = count >= 0 ? count : value_count;
            for (int arity = 0; arity <= 2; arity++)
            {
                int method = arity == 0 ? b.plan.method0(5, type, 0xc6, -10, "InvokeNumber0")
                    : arity == 1 ? b.plan.method1(5, type, 0xc6, -10, -10, "InvokeNumber1")
                    : b.plan.method2(5, type, 0xc6, -10, -10, -10, "InvokeNumber2");
                b.begin(method);
                int raw = b.raw_functions.at(symbol);
                if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
                int parameter = definition.children;
                for (int i = 0; i < numeric_count; i++)
                {
                    Node p = get_node(parameter, c);
                    if (i < arity) b.emit(0xfe09, i + 1);
                    else b.call(RuntimeMember.EmptyNumber);
                    if (raw != 0) b.call(RuntimeMember.NumberValue);
                    else if (get_type(p.type, c).kind != TypeKind.Number) { b.call(RuntimeMember.BoxNumber); b.from_object(p.type, c); }
                    parameter = p.next;
                }
                b.emit(0x28, raw != 0 ? raw : b.function(symbol));
                if (raw != 0) b.call(RuntimeMember.WrapNumber);
                b.op(0x2a);
            }
        }
        if (callback >= 0 || source_callback)
        {
            il_packed_source_callback(symbol, type, c, b);
            if (callback >= 0 && il_pure_numeric_callback(symbol, c, b)) {
                b.begin(b.plan.method0(5, type, 0xc6, -2, "HasPureNumericBody"));
                b.emit(0x20, 1); b.op(0x2a);
                if (count >= 0) {
                    int invoke = b.plan.method0(6, type, 1, -10, "InvokeNumber0");
                    int read = b.plan.method1(5, type, 0xc6, -2, b.plan.by_reference(-3), "TryReadPureNumber0");
                    b.plan.parameter_attributes(read, 1, (int)System.Reflection.ParameterAttributes.Out);
                    b.begin(read);
                    b.emit(0xfe09, 1); b.emit(0xfe09, 0); b.emit(0x28, invoke);
                    b.call(RuntimeMember.NumberValue); b.op(0x57);
                    b.emit(0x20, 1); b.op(0x2a);
                    b.begin(b.plan.method0(5, type, 0xc6, -2, "SupportsPureNumber0"));
                    b.emit(0x20, 1); b.op(0x2a);
                    b.begin(b.plan.method0(5, type, 0xc6, -3, "ReadPureNumber0"));
                    b.emit(0xfe09, 0); b.emit(0x28, invoke); b.call(RuntimeMember.NumberValue); b.op(0x2a);
                }
            }
            int supported = b.plan.method0(5, type, 0xc6, -2, source_callback ? "SupportsArrayNumberSource" : "SupportsArrayNumber");
            b.begin(supported); b.emit(0x20, 1); b.op(0x2a);
            Vector<int> args = new Vector<int>(); args.push(-5); args.push(-3); args.push(-3); args.push(-5);
            int method = b.plan.method(5, type, 0xc6, -5, args.view(), "InvokeArrayNumber");
            b.begin(method);
            int raw = b.raw_functions.at(symbol);
            if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
            int parameter = get_node(get_symbol(symbol, c).function, c).children;
            for (int i = 0; i < (source_callback ? 3 : callback); i++)
            {
                b.emit(0xfe09, i + 2);
                if (i < 2) { if (raw == 0) b.call(RuntimeMember.WrapNumber); }
                else b.from_object(get_node(parameter, c).type, c);
                parameter = get_node(parameter, c).next;
            }
            b.emit(0x28, raw != 0 ? raw : b.function(symbol));
            if (raw != 0) b.call(RuntimeMember.WrapNumber);
            int result = get_node(get_symbol(symbol, c).function, c).type;
            if (get_type(result, c).kind == TypeKind.Void) b.call(RuntimeMember.Undefined);
            else b.box(result, c);
            b.op(0x2a);
            if (get_type(result, c).kind == TypeKind.Boolean)
            {
                b.begin(b.plan.method(5, type, 0xc6, -2, args.view(), "InvokeArrayNumberTruth"));
                if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
                parameter = definition.children;
                for (int i = 0; i < (source_callback ? 3 : callback); i++)
                {
                    b.emit(0xfe09, i + 2);
                    if (i < 2) b.call(RuntimeMember.WrapNumber);
                    else b.from_object(get_node(parameter, c).type, c);
                    parameter = get_node(parameter, c).next;
                }
                b.emit(0x28, b.function(symbol)); b.call(RuntimeMember.BooleanValue); b.op(0x2a);
            }
            if (source_callback && get_type(result, c).kind == TypeKind.Number)
            {
                int numberSupported = b.plan.method0(5, type, 0xc6, -2, "SupportsArrayNumberResult");
                b.begin(numberSupported); b.emit(0x20, 1); b.op(0x2a);
                int numberMethod = b.plan.method(5, type, 0xc6, -10, args.view(), "InvokeArrayNumberResult");
                b.begin(numberMethod);
                if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
                parameter = get_node(get_symbol(symbol, c).function, c).children;
                for (int i = 0; i < 3; i++)
                {
                    b.emit(0xfe09, i + 2);
                    if (i < 2) { if (raw == 0) b.call(RuntimeMember.WrapNumber); }
                    else b.from_object(get_node(parameter, c).type, c);
                    parameter = get_node(parameter, c).next;
                }
                b.emit(0x28, raw != 0 ? raw : b.function(symbol));
                if (raw != 0) b.call(RuntimeMember.WrapNumber);
                b.op(0x2a);
            }
        }
        if (numeric_arguments >= 0)
        {
            // The same proof as array callbacks excludes observable this/arguments.
            b.plan.implements(type, b.RuntimeToken(RuntimeMember.NumberArgumentFunctionType));
            int method = b.plan.method1(5, type, 0x1e6, -5, -10, "InvokeNumberArgument");
            b.begin(method);
            int raw = b.raw_functions.at(symbol);
            if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment_field); }
            for (int i = 0; i < numeric_arguments; i++)
            {
                if (i == 0) b.emit(0xfe09, 1);
                else b.call(RuntimeMember.EmptyNumber);
                if (raw != 0) b.call(RuntimeMember.NumberValue);
            }
            b.emit(0x28, raw != 0 ? raw : b.function(symbol));
            if (raw != 0) b.call(RuntimeMember.WrapNumber);
            int result = get_node(get_symbol(symbol, c).function, c).type;
            if (get_type(result, c).kind == TypeKind.Void) b.call(RuntimeMember.Undefined);
            else b.box(result, c);
            b.op(0x2a);
        }
        if (count >= 0)
        {
            int supported = b.plan.method0(5, type, 0xc6, -2, "SupportsNumberResult");
            b.begin(supported); b.emit(0x20, 1); b.op(0x2a);
        }
        il_collection_accumulator(symbol, c, b);
    }
    internal static void il_function_object(int symbol, Compiler c, IlBackend b)
    {
        int field = b.yield_continuation_caches.at(symbol);
        if (field == 0) { il_create_function_object(symbol, c, b); return; }
        int context = b.function_contexts.at(symbol), ready = b.label();
        if (context != 0) b.load_context(context);
        b.emit(context == 0 ? 0x7e : 0x7b, field);
        b.op(0x25); b.emit(0x3a, ready); b.op(0x26);
        if (context != 0) b.load_context(context);
        il_create_function_object(symbol, c, b);
        if (context == 0) { b.op(0x25); b.emit(0x80, field); }
        else
        {
            int value = b.local(b.RuntimeToken(RuntimeMember.FunctionType));
            b.op(0x25); b.emit(0xfe0e, value); b.emit(0x7d, field); b.emit(0xfe0c, value);
        }
        b.mark(ready);
    }
    internal static void il_create_function_object(int symbol, Compiler c, IlBackend b)
    {
        int context = b.function_contexts.at(symbol); int adapter = b.function_adapters.at(symbol);
        int bodyCache = b.function_body_caches.at(symbol);
        if (get_node(get_symbol(symbol, c).function, c).internal_continuation || b.functions_without_body_delegates.Contains(symbol)) b.op(0x14);
        else if (bodyCache != 0)
        {
            // Share only the hidden static delegate, never the JavaScript function.
            int ready = b.label();
            b.emit(0x7e, bodyCache); b.op(0x25); b.emit(0x3a, ready); b.op(0x26);
            b.op(0x14); b.emit(0xfe06, adapter); b.emit(0x73, b.RuntimeToken(RuntimeMember.FunctionBodyConstructor));
            b.op(0x25); b.emit(0x80, bodyCache); b.mark(ready);
        }
        else
        {
            if (context != 0) { b.load_context(context); } else { b.op(0x14); }
            b.emit(0xfe06, adapter); b.emit(0x73, b.RuntimeToken(RuntimeMember.FunctionBodyConstructor));
        }
        int numeric = il_numeric_function(symbol, c);
        // Generated numeric classes handle all supported argument counts directly.
        if (numeric < 0 || b.function_constructors.at(symbol) != 0) { b.op(0x14); }
        else
        {
            int raw = b.raw_functions.at(symbol); if (context != 0) { b.load_context(context); } else { b.op(0x14); }
            b.emit(0xfe06, raw != 0 ? raw : b.function(symbol));
            RuntimeMember constructorLocal = numeric == 0 ? RuntimeMember.NumberFunction0Constructor : numeric == 1 ? RuntimeMember.NumberFunction1Constructor : RuntimeMember.NumberFunction2Constructor;
            if (raw != 0) { constructorLocal = numeric == 0 ? RuntimeMember.RawNumberFunction0Constructor : numeric == 1 ? RuntimeMember.RawNumberFunction1Constructor : RuntimeMember.RawNumberFunction2Constructor; }
            b.emit(0x73, b.RuntimeToken(constructorLocal));
        }
        il_text(get_symbol(symbol, c).name, c, b);
        int length = 0; int parameter = get_node(get_symbol(symbol, c).function, c).children;
        if (get_node(get_symbol(symbol,c).function,c).fourth != 0) { parameter = get_node(parameter,c).next; }
        while (parameter != 0) { Node p = get_node(parameter, c); if (p.left != 0 || p.third != 0) { break; } length++; parameter = p.next; }
        b.emit(0x20, length); int constructor = b.function_constructors.at(symbol);
        if (context != 0 && constructor != 0) { b.load_context(context); }
        b.emit(0x73, constructor != 0 ? constructor : b.RuntimeToken(get_node(get_symbol(symbol,c).function,c).fourth != 0 ? RuntimeMember.ReceiverFunctionConstructor : RuntimeMember.FunctionConstructor));
        int receiver = get_node(get_symbol(symbol, c).function, c).fourth;
        if (receiver != 0 && get_node(receiver, c).constant) b.call(RuntimeMember.EnableNewTarget);
        if (receiver != 0 && get_node(receiver, c).name != 0) b.call(RuntimeMember.EnableArguments);
        if (il_suspending_function(symbol, c))
        {
            int marker = get_node(get_symbol(symbol, c).function, c).right;
            b.call(is_text(get_node(marker, c).name, "async generator", c) ? RuntimeMember.AsyncGeneratorFunction : is_text(get_node(marker, c).name, "generator", c) ? RuntimeMember.GeneratorFunction : RuntimeMember.AsyncFunction);
        }
        if (get_node(get_symbol(symbol,c).function,c).third != 0)
        {
            if(b.function_allocator==0)b.op(0x14);
            else {
                int ready=b.label();b.emit(0x7e,b.function_allocator_cache);b.op(0x25);b.emit(0x3a,ready);b.op(0x26);
                b.op(0x14);b.emit(0xfe06,b.function_allocator);b.emit(0x73,b.RuntimeToken(RuntimeMember.FunctionBodyConstructor));
                b.op(0x25);b.emit(0x80,b.function_allocator_cache);b.mark(ready);
            }
            b.call(RuntimeMember.MarkFunctionPrototype);
        }
    }
    internal static void il_function_reference(int symbol, Compiler c, IlBackend b)
    {
        int field = b.function_caches.at(symbol); int done = b.label();
        if (field == 0) { fail(get_node(get_symbol(symbol, c).function, c).token, "function value cache missing", c); }
        b.emit(0x7e, field); b.op(0x25); b.emit(0x3a, done); b.op(0x26);
        il_function_object(symbol, c, b); b.op(0x25); b.emit(0x80, field); b.mark(done);
    }
    internal static void il_function_adapter(int entry, Compiler c, IlBackend b)
    {
        Node f = get_node(entry, c); int adapter = b.function_adapters.at(f.symbol); b.begin(adapter);
        int context = b.function_contexts.at(f.symbol);
        if (context != 0) { b.emit(0xfe09, 0); }
        int parameter = f.children; int index = 0;
        while (parameter != 0)
        {
            Node p = get_node(parameter, c); b.emit(0xfe09, context == 0 ? 0 : 1); b.emit(0x20, index++);
            if (p.third != 0) { b.emit(0x20, il_number_array(p.type, c) ? 1 : 0); b.call(RuntimeMember.FunctionRest); }
            else { b.call(RuntimeMember.FunctionArgument); }
            b.from_object(p.type, c); parameter = p.next;
        }
        b.emit(0x28, b.function(f.symbol));
        if (get_type(f.type, c).kind == TypeKind.Void) { b.call(RuntimeMember.Undefined); }
        else { b.box(f.type, c); }
        b.op(0x2a);
    }
    internal static void il_function_result(int type, Compiler c, IlBackend b)
    {
        if (get_type(type, c).kind == TypeKind.Void) { b.op(0x26); }
        else { b.from_object(type, c); }
    }
    internal static void il_value_call(int entry, Compiler c, IlBackend b)
    {
        if (il_collection_accumulator_call(entry, c, b)) return;
        if (il_bigint_literal(entry, c, b)) return;
        if (il_lazy_object_method_call(entry, c, b)) return;
        Node n = get_node(entry, c); int count = 0; bool numeric = get_type(n.type, c).kind == TypeKind.Number; int argument = n.children;
        while (argument != 0) { Node value = get_node(argument, c); count++; if (get_type(value.type, c).kind != TypeKind.Number && value.kind != NodeKind.Undefined) { numeric = false; } argument = value.next; }
        // The frontend inserts this intrinsic for yield; it is not a user
        // function lookup. Call it directly without constructing an argument array.
        Node target = get_node(n.left, c);
        if (count == 2 && target.kind == NodeKind.BuiltinNamespace && is_text(get_token(target.token, c).text, "__generatorYield", c))
        {
            il_boxed(n.children, c, b);
            il_boxed(get_node(n.children, c).next, c, b);
            b.call(RuntimeMember.YieldGenerator);
            il_function_result(n.type, c, b);
            return;
        }
        int receiver=il_method_target(n.left,c,b);
        if (receiver>=0) {b.emit(0xfe0c,receiver);}
        if (receiver >= 0 && count == 2 && get_type(n.type, c).kind == TypeKind.Number &&
            target.kind == NodeKind.Property && target.fourth == 0 && is_text(target.name, "apply", c))
        {
            Node first = get_node(n.children, c), array = get_node(first.next, c);
            if (first.kind != NodeKind.Spread && array.kind == NodeKind.Array && array.children != 0) {
                Node value = get_node(array.children, c);
                if (value.kind != NodeKind.Spread && value.next == 0 && get_type(value.type, c).kind == TypeKind.Number) {
                    il_boxed(n.children, c, b); il_as(array.children, n.type, c, b);
                    b.call(RuntimeMember.CallFunctionApplyNumber1); return;
                }
            }
        }
        if (receiver >= 0 && count == 2 && get_type(n.type, c).kind == TypeKind.Number &&
            target.kind == NodeKind.Property && target.fourth == 0 && is_text(target.name, "call", c))
        {
            Node first = get_node(n.children, c), second = get_node(first.next, c);
            if (first.kind != NodeKind.Spread && second.kind != NodeKind.Spread && get_type(second.type, c).kind == TypeKind.Number) {
                il_boxed(n.children, c, b); il_as(first.next, n.type, c, b);
                b.call(RuntimeMember.CallFunctionCallNumber1); return;
            }
        }
        if (numeric && count <= 2)
        {
            int number = n.type;
            argument = n.children;
            while (argument != 0) { il_as(argument, number, c, b); argument = get_node(argument, c).next; }
            // il_method_target captured the function before argument evaluation.
            // Arguments may replace the property; dispatch uses that saved function.
            int directMethod = receiver >= 0 && count == 1 ? il_simple_class_method_call(n.left, c, b) : 0;
            if (directMethod != 0) { b.emit(0x28, directMethod); return; }
            b.call(receiver>=0 ? (count==0 ? RuntimeMember.CallMethodNumber0 : count==1 ? RuntimeMember.CallMethodNumber1 : RuntimeMember.CallMethodNumber2) :
                (count == 0 ? RuntimeMember.CallFunctionNumber0 : count == 1 ? RuntimeMember.CallFunctionNumber1 : RuntimeMember.CallFunctionNumber2)); return;
        }
        if (count == 2 && get_type(n.type, c).kind == TypeKind.Number)
        {
            Node first = get_node(n.children, c), second = get_node(first.next, c);
            if (first.kind != NodeKind.Spread && second.kind != NodeKind.Spread) {
                if (receiver < 0) b.call(RuntimeMember.Undefined);
                il_boxed(n.children, c, b);
                bool number = get_type(second.type, c).kind == TypeKind.Number;
                if (number) il_expression(first.next, c, b); else il_boxed(first.next, c, b);
                b.emit(0x20, receiver >= 0 ? 1 : 0);
                b.call(number ? RuntimeMember.CallValueNumber : RuntimeMember.CallValuePairNumber); return;
            }
        }
        if (count == 1 && get_type(get_node(n.children, c).type, c).kind == TypeKind.Number)
        {
            il_expression(n.children, c, b);
            b.call(receiver >= 0 ? RuntimeMember.CallMethodNumberArgument : RuntimeMember.CallFunctionNumberArgument);
            il_function_result(n.type, c, b); return;
        }
        if (count == 1)
        {
            il_boxed(n.children, c, b);
            b.call(receiver >= 0 ? RuntimeMember.CallMethodArgument : RuntimeMember.CallFunctionArgument);
            il_function_result(n.type, c, b); return;
        }
        if (count == 0) { b.call(receiver>=0 ? RuntimeMember.CallMethod0 : RuntimeMember.CallFunction0); il_function_result(n.type, c, b); return; }
        b.emit(0x20, count); b.emit(0x8d, b.RuntimeToken(RuntimeMember.ObjectType)); argument = n.children; int index = 0;
        while (argument != 0) { b.op(0x25); b.emit(0x20, index++); il_boxed(argument, c, b); b.op(0xa2); argument = get_node(argument, c).next; }
        b.call(receiver>=0 ? RuntimeMember.CallMethod : RuntimeMember.CallFunction); il_function_result(n.type, c, b);
    }
}
