namespace Tsnet.Compiler;

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, int> counted_arguments = [];
    internal readonly HashSet<int> counted_argument_receivers = [];
    internal Dictionary<int, List<int>> argument_receiver_names;
    internal int arguments_count_receiver, counted_arguments_length;
}

internal static partial class CompilerFunctions
{
    static int il_counted_arguments_function(int symbol, Compiler c, IlBackend b)
    {
        if (b.counted_arguments.TryGetValue(symbol, out int cached)) return cached;
        int entry = get_symbol(symbol, c).function;
        Node function = get_node(entry, c);
        if (function.fourth == 0 || function.right != 0 || function.internal_continuation ||
            b.object_home_functions.Contains(symbol)) return -1;
        Node receiver = get_node(function.fourth, c);
        if (function.children != function.fourth || receiver.name == 0 || receiver.constant || receiver.symbol == 0 ||
            get_type(receiver.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
            b.capture_fields.at(receiver.symbol) != 0) return -1;
        int count = 0;
        for (int p = receiver.next; p != 0; p = get_node(p, c).next)
        {
            Node parameter = get_node(p, c);
            if (parameter.third != 0 || get_type(parameter.type, c).kind != TypeKind.Number || ++count > 2) return -1;
        }
        if (b.argument_receiver_names == null)
        {
            b.argument_receiver_names = [];
            HashSet<int> receivers = [];
            for (int f = c.functions; f != 0; f = get_node(f, c).next)
            {
                Node candidate = get_node(f, c);
                if (candidate.fourth != 0 && get_node(candidate.fourth, c).name != 0)
                    receivers.Add(get_node(candidate.fourth, c).symbol);
            }
            for (int i = 1; i <= c.node_store.count(); i++)
            {
                Node name = get_node(i, c);
                if (name.kind != NodeKind.Name || !receivers.Contains(name.symbol)) continue;
                if (!b.argument_receiver_names.TryGetValue(name.symbol, out var uses))
                    b.argument_receiver_names[name.symbol] = uses = [];
                uses.Add(i);
            }
        }
        if (!b.argument_receiver_names.TryGetValue(receiver.symbol, out var names) || names.Count == 0) return -1;
        foreach (int name in names)
        {
            if (name >= b.node_parents.count()) return -1;
            int argumentEntry = b.node_parents.at(name);
            Node argument = get_node(argumentEntry, c);
            if (argument.kind != NodeKind.Arguments || argument.left != name) return -1;
            int propertyEntry = b.node_parents.at(argumentEntry);
            Node property = get_node(propertyEntry, c);
            if (property.kind != NodeKind.Property || property.left != argumentEntry || property.fourth != 0 ||
                !is_text(property.name, text_length, c)) return -1;
            // Reject length writes, including lengths nested in assignment patterns.
            for (int child = propertyEntry, parent = b.node_parents.at(child); parent != 0;
                child = parent, parent = b.node_parents.at(child))
            {
                Node owner = get_node(parent, c);
                if (owner.left == child && (owner.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForOf or NodeKind.ForIn ||
                    owner.kind == NodeKind.Unary && is_text(get_token(owner.token, c).text, "delete", c))) return -1;
            }
        }
        b.counted_arguments[symbol] = count;
        b.counted_argument_receivers.Add(receiver.symbol);
        return count;
    }

    static void il_arguments_count_runtime(IlBackend b)
    {
        if (b.arguments_count_receiver != 0) return;
        int js = b.RuntimeToken(RuntimeMember.JsType);
        b.arguments_count_receiver = b.plan.method1(6, js, 0, -5, -6, "ArgumentsForCount");
        b.counted_arguments_length = b.plan.method1(6, js, 0, -10, -5, "CountedArgumentsLength");
    }

    static void il_counted_arguments_methods(int symbol, int type, int context, int environment, int count, Compiler c, IlBackend b)
    {
        il_arguments_count_runtime(b);
        int resultType = get_node(get_symbol(symbol, c).function, c).type;
        TypeKind resultKind = get_type(resultType, c).kind;
        bool numericResult = resultKind == TypeKind.Number;
        if (numericResult)
        {
            b.begin(b.plan.method0(5, type, 0xc6, -2, "SupportsNumberResult"));
            b.emit(0x20, 1); b.op(0x2a);
        }
        if (numericResult)
        {
            for (int bound = 0; bound < 2; bound++)
                for (int arity = 0; arity <= 2; arity++)
                {
                    Vector<int> parameters = new();
                    if (bound != 0) parameters.push(-5);
                    for (int i = 0; i < arity; i++) parameters.push(-10);
                    string name = bound == 0 ? $"InvokeNumber{arity}" : $"InvokeMethodNumber{arity}";
                    b.begin(b.plan.method(5, type, 0xc6, -10, parameters.view(), name));
                    if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment); }
                    b.emit(0x20, arity); b.emit(0x28, b.arguments_count_receiver);
                    for (int i = 0; i < count; i++)
                    {
                        if (i < arity) b.emit(0xfe09, i + bound + 1);
                        else b.call(RuntimeMember.EmptyNumber);
                    }
                    b.emit(0x28, b.function(symbol)); b.op(0x2a);
                }
        }
        b.plan.implements(type, b.RuntimeToken(RuntimeMember.NumberArgumentFunctionType));
        b.begin(b.plan.method1(5, type, 0x1e6, -5, -10, "InvokeNumberArgument"));
        if (context != 0) { b.emit(0xfe09, 0); b.emit(0x7b, environment); }
        b.emit(0x20, 1); b.emit(0x28, b.arguments_count_receiver);
        for (int i = 0; i < count; i++)
        {
            if (i == 0) b.emit(0xfe09, 1);
            else b.call(RuntimeMember.EmptyNumber);
        }
        b.emit(0x28, b.function(symbol));
        if (resultKind == TypeKind.Void) b.call(RuntimeMember.Undefined);
        else b.box(resultType, c);
        b.op(0x2a);
    }
}
