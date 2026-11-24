namespace Tsnet.Compiler;

internal readonly record struct ClassFieldStorage(int Token, int DefaultValue = 0);

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, List<ClassFieldStorage>> class_field_storage = [];
    internal List<int> written_class_field_names;
    internal bool unknown_class_field_write;

    internal int class_field_token(int owner, int index)
    {
        int token = class_field_storage[owner][index].Token;
        return token != 0 ? token : throw new InvalidOperationException("Deferred field requires logical storage access");
    }
}

internal static partial class CompilerFunctions
{
    static int il_class_field_default(int type, int index, Compiler c, IlBackend b)
    {
        if (b.written_class_field_names == null) {
            b.written_class_field_names = [];
            var initializers = new HashSet<int>();
            for (int i = 1; i <= c.node_store.count(); i++) {
                Node n = get_node(i, c);
                if (n.kind == NodeKind.ClassValue && n.left != 0) {
                    int function = scalar_field_function(n.left, c);
                    if (function != 0) initializers.Add(function);
                }
            }
            void Target(int entry) {
                if (entry == 0) return;
                Node n = get_node(entry, c);
                if (n.kind is NodeKind.Name or NodeKind.Variable) return;
                if (n.kind == NodeKind.Block && n.children != 0 && get_node(n.children, c).kind == NodeKind.Variable &&
                    get_node(n.children, c).next == 0) return;
                if (n.kind == NodeKind.Assert) {Target(n.left); return;}
                if (n.kind == NodeKind.Property && n.name != 0) {b.written_class_field_names.Add(n.name); return;}
                if (n.kind == NodeKind.Index && n.right != 0 && get_node(n.right, c).kind == NodeKind.String) {
                    b.written_class_field_names.Add(get_token(get_node(n.right, c).token, c).text); return;
                }
                // Unknown computed and destructuring targets retain physical slots.
                b.unknown_class_field_write = true;
            }
            for (int i = 1; i <= c.node_store.count(); i++) {
                Node n = get_node(i, c);
                if (n.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForIn or NodeKind.ForOf) Target(n.left);
                else if (n.kind == NodeKind.ClassField && !initializers.Contains(scalar_owner(i, b.node_parents, c))) {
                    if (n.name != 0) b.written_class_field_names.Add(n.name);
                    else b.unknown_class_field_write = true;
                }
            }
        }
        int member = b.numeric_class_members[type][index];
        TypeKind kind = get_type(get_field(member, c).type, c).kind;
        if (b.unknown_class_field_write || kind is not (TypeKind.String or TypeKind.Boolean) ||
            b.written_class_field_names.Any(name => same(name, get_field(member, c).name, c))) return 0;
        for (int i = 1; i <= c.node_store.count(); i++) {
            Node n = get_node(i, c);
            if (n.kind != NodeKind.ClassValue || n.fourth == 0 || get_node(n.fourth, c).type != type) continue;
            int function = scalar_field_function(n.left, c);
            if (function == 0) return 0;
            var values = il_class_literal_fields(get_node(function, c).symbol, type, c, b);
            return values != null && (kind == TypeKind.String && get_node(values[index], c).kind == NodeKind.String ||
                kind == TypeKind.Boolean && get_node(values[index], c).kind == NodeKind.Boolean) ? values[index] : 0;
        }
        return 0;
    }

    // The receiver is already on the evaluation stack, just as for ldfld.
    static void il_load_class_field(int type, int index, Compiler c, IlBackend b)
    {
        var storage = b.class_field_storage[type][index];
        if (storage.DefaultValue == 0) {b.emit(0x7b, storage.Token); return;}
        // Preserve ldfld's null failure even when the value needs no CLR slot.
        int present = b.label();
        b.op(0x25); b.emit(0x3a, present); b.op(0x26); b.op(0x14); b.op(0x7a);
        b.mark(present); b.op(0x26);
        il_class_default_literal(storage.DefaultValue, c, b);
    }

    static void il_class_default_literal(int entry, Compiler c, IlBackend b)
    {
        Node n = get_node(entry, c);
        if (n.kind == NodeKind.Boolean) b.emit(0x20, is_text(get_token(n.token, c).text, text_true, c) ? 1 : 0);
        else il_text(get_token(n.token, c).text, c, b);
    }

    // Raw construction only stores the established, effect-free initializer.
    // Later writes to deferred defaults retain the runtime property-state path.
    static void il_store_class_field(int type, int index, int value, Compiler c, IlBackend b)
    {
        var storage = b.class_field_storage[type][index];
        if (storage.DefaultValue == 0) {
            // Original values remain in the construction locals/arguments.
            // Undefined uses null storage; incompatible strings are replayed
            // after the fresh instance's complete header is installed.
            if (get_type(get_field(b.numeric_class_members[type][index], c).type, c).kind == TypeKind.String)
                b.emit(0x75, b.RuntimeToken(RuntimeMember.StringType));
            b.emit(0x7d, storage.Token); return;
        }
        Node actual = get_node(value, c), expected = get_node(storage.DefaultValue, c);
        bool matches = actual.kind == expected.kind && (expected.kind == NodeKind.String
            ? same(get_token(actual.token, c).text, get_token(expected.token, c).text, c)
            : expected.kind == NodeKind.Boolean && is_text(get_token(actual.token, c).text, text_true, c) ==
                is_text(get_token(expected.token, c).text, text_true, c));
        if (!matches)
            throw new InvalidOperationException("Unproved store to a deferred class default");
        b.op(0x26); b.op(0x26);
    }

    static void il_restore_class_string(int type, int index, int instance, int value, bool argument,
        Compiler c, IlBackend b)
    {
        int member = b.numeric_class_members[type][index];
        if (get_type(get_field(member, c).type, c).kind != TypeKind.String ||
            b.class_field_storage[type][index].Token == 0) return;
        void Load() => b.emit(argument ? 0xfe09 : 0xfe0c, value);
        int done = b.label();
        Load(); b.emit(0x75, b.RuntimeToken(RuntimeMember.StringType)); b.emit(0x3a, done);
        Load(); b.emit(0x39, done);
        Load(); b.call(RuntimeMember.IsUndefined); b.emit(0x3a, done);
        // Every field already exists as writable own data. This cannot run an
        // inherited setter or expose the temporary raw slots to source code.
        b.emit(0xfe0c, instance); il_text(get_field(member, c).name, c, b); Load();
        b.call(RuntimeMember.DynamicSet); b.op(0x26);
        b.mark(done);
    }
}
