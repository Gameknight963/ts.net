namespace Tsnet.Compiler;

internal sealed partial class IlBackend
{
    internal Dictionary<int, (int Type, List<int> Values)> fresh_class_fields;
}

internal static partial class CompilerFunctions
{
    static void il_fresh_class_factory(int symbol, int functionType, int context, int environment,
        Compiler c, IlBackend b)
    {
        if (b.fresh_class_fields == null) {
            b.fresh_class_fields = [];
            for (int i = 1; i <= c.node_store.count(); i++) {
                Node klass = get_node(i, c);
                if (klass.kind != NodeKind.ClassValue || klass.fourth == 0 || klass.third != 0 || klass.right != 0) continue;
                int type = get_node(klass.fourth, c).type;
                if (!il_numeric_class_eligible(type, c, b)) continue;
                int fields = scalar_field_function(klass.left, c);
                if (fields == 0) continue;
                Node function = get_node(fields, c);
                if (function.fourth == 0 || function.children != function.fourth || function.left == 0 ||
                    get_node(function.fourth, c).next != 0) continue;
                Node body = get_node(function.left, c);
                if (body.kind != NodeKind.Block) continue;
                var members = b.numeric_class_members[type];
                var values = new List<int>();
                bool supported = true;
                for (int statement = body.children; statement != 0; statement = get_node(statement, c).next) {
                    Node field = get_node(statement, c);
                    if (values.Count >= members.Count || field.kind != NodeKind.ClassField || field.left == 0 || field.right == 0 ||
                        field.name == 0 || field.third != 0 || field.fourth != 0 ||
                        get_node(field.left, c).kind != NodeKind.Name ||
                        get_node(field.left, c).symbol != get_node(function.fourth, c).symbol) { supported = false; break; }
                    Field member = get_field(members[values.Count], c);
                    TypeKind kind = get_type(member.type, c).kind;
                    if (!same(member.name, field.name, c) || kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean)) {
                        supported = false; break;
                    }
                    Node value = get_node(field.right, c);
                    bool empty = value.kind == NodeKind.Undefined && !value.constant && value.left == 0 &&
                        value.right == 0 && value.third == 0 && value.fourth == 0 && value.children == 0;
                    bool captured = value.kind == NodeKind.Name && value.symbol != 0 &&
                        get_symbol(value.symbol, c).function == 0 && get_type(value.type, c).kind == kind &&
                        (b.capture_fields.at(value.symbol) != 0 || b.global_fields.at(value.symbol) != 0);
                    if (!empty && !captured && !scalar_class_literal(field.right, kind, c)) { supported = false; break; }
                    values.Add(field.right);
                }
                if (supported && values.Count == members.Count)
                    b.fresh_class_fields[function.symbol] = (type, values);
            }
        }
        if (!b.fresh_class_fields.TryGetValue(symbol, out var plan)) return;
        int klassType = b.classes.at(plan.Type);
        var fieldsList = b.numeric_class_members[plan.Type];
        int[] signature = new[] {-5}.Concat(fieldsList.Select(member => b.type(get_field(member, c).type, c))).ToArray();
        int factory = b.plan.method(5, klassType, 0x16, b.RuntimeToken(RuntimeMember.ClassInstanceType), signature, "CreateInitialized");
        b.begin(factory);
        int instance = b.local(klassType), lowStates = b.local(-6), highStates = fieldsList.Count > 16 ? b.local(-6) : -1;
        b.emit(0x73, b.constructors.at(plan.Type)); b.emit(0xfe0e, instance);
        b.emit(0x20, 0); b.emit(0xfe0e, lowStates);
        if (highStates >= 0) { b.emit(0x20, 0); b.emit(0xfe0e, highStates); }
        for (int i = 0; i < fieldsList.Count; i++) {
            int fieldType = get_field(fieldsList[i], c).type, states = i < 16 ? lowStates : highStates;
            b.emit(0xfe0c, instance); b.emit(0xfe09, i + 1);
            if (get_type(fieldType, c).kind == TypeKind.Number) b.call(RuntimeMember.NumberValue);
            else if (get_type(fieldType, c).kind == TypeKind.Boolean) b.call(RuntimeMember.BooleanValue);
            else b.box(fieldType, c);
            il_store_class_field(plan.Type, i, plan.Values[i], c, b);
            int missing = b.label(), ready = b.label();
            b.emit(0xfe0c, states); b.emit(0xfe09, i + 1); b.missing(fieldType, c); b.emit(0x3a, missing);
            b.emit(0x20, 3 << ((i % 16) * 2)); b.emit(0x38, ready);
            b.mark(missing); b.emit(0x20, 1 << ((i % 16) * 2)); b.mark(ready); b.op(0x60); b.emit(0xfe0e, states);
        }
        b.emit(0xfe0c, instance); b.emit(0xfe09, 0); b.emit(0xfe0c, lowStates);
        if (highStates >= 0) { b.emit(0xfe0c, highStates); b.call(RuntimeMember.InitializeDirectClassWide); }
        else b.call(RuntimeMember.InitializeDirectClass);
        for (int i = 0; i < fieldsList.Count; i++)
            il_restore_class_string(plan.Type, i, instance, i + 1, true, c, b);
        b.emit(0xfe0c, instance); b.op(0x2a);

        b.plan.implements(functionType, b.RuntimeToken(RuntimeMember.PureClassInitializerType));
        b.begin(b.plan.method1(5, functionType, 0x1e6, b.RuntimeToken(RuntimeMember.ClassInstanceType), -5, "CreateClassInstance"));
        if (context != 0) {
            int scope = b.local(b.context_types.at(context));
            b.emit(0xfe09, 0); b.emit(0x7b, environment); b.emit(0xfe0e, scope);
            b.context_scope = context; b.context_slot = scope;
        }
        b.emit(0xfe09, 1);
        for (int i = 0; i < plan.Values.Count; i++) il_as(plan.Values[i], get_field(fieldsList[i], c).type, c, b);
        b.emit(0x28, factory); b.op(0x2a);
    }
}
