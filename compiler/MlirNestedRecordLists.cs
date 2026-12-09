using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    sealed record NestedRowOwner(int Literal, Field[] Fields, Dictionary<int, int> Reads, NestedRowReturn Result);
    sealed record NestedRows(List<int> Reads, Dictionary<int, RecordMap> Maps, NestedRowOwner Owner);
    internal readonly Dictionary<int, Field[]> NestedRowBindings = [];
    internal readonly Dictionary<int, Field[]> NestedRowLiterals = [];
    internal readonly Dictionary<int, Field[]> NestedRowReads = [];

    static bool IsNestedRecordList(int element, Compiler c) =>
        element != 0 && get_type(element, c) is { kind: TypeKind.Array, element: not 0 } row &&
        get_type(row.element, c).kind == TypeKind.Shape;

    static int NestedFieldLiteral(MlirLexicalBinding binding, Compiler c)
    {
        var literal = get_node(binding.Source.left, c);
        for (int entry = literal.children; entry != 0; entry = get_node(entry, c).next)
        {
            var member = get_node(entry, c);
            if (member is not { kind: NodeKind.Property, name: not 0, left: not 0 } ||
                get_node(member.left, c) is not { kind: NodeKind.Array, children: 0 }) continue;
            int declared = field(binding.Storage.type, member.name, c);
            if (declared != 0 && get_type(get_field(declared, c).type, c) is
                { kind: TypeKind.Array, element: not 0 } array && IsNestedRecordList(array.element, c))
                return member.left;
        }
        return 0;
    }

    RecordList PlanNestedRowField(MlirLexicalBinding binding, int literal, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        int[] incoming, DenseStringArrayProof density)
    {
        int record = binding.Source.left;
        if (incoming[record] != 1 || incoming[literal] != 1) return null;
        var fields = LiteralFields(record, c, leafStorage: id =>
        {
            if (id == literal) return "!tsnet.clr_list";
            var value = get_node(id, c);
            return value.type != 0 && get_type(value.type, c).kind == TypeKind.String
                ? "!tsnet.optional_string" : null;
        });
        if (fields == null || fields.Any(field => incoming[field.Initializer] != 1)) return null;
        var planned = fields.ToDictionary(field => field.Name);
        var reads = new Dictionary<int, int>();
        var receivers = new List<int>();
        var exits = new List<int>();
        int declaration = declarations[binding.Storage.symbol].Single().Key;
        foreach (int reference in names[binding.Storage.symbol])
        {
            int read = captures.Parents.at(reference);
            if (!captures.BindingPrecedes(declaration, reference, incoming, c)) return null;
            if (read != 0 && incoming[read] == 1 && get_node(read, c) is { kind: NodeKind.Return } returned &&
                returned.left == reference) exits.Add(read);
            else if (!AddProjection(reference)) return null;
        }
        var result = exits.Count == 0 ? null : PlanNestedRowReturn(declaration, exits, c, captures,
            names, declarations, incoming, AddProjection);
        if (exits.Count != 0 && result == null) return null;
        return PlanNestedRows(binding, literal, receivers, c, captures, names, declarations, incoming, density,
            new(record, fields, reads, result));

        bool AddProjection(int reference)
        {
            int read = captures.Parents.at(reference);
            if (read == 0 || incoming[reference] != 1 || incoming[read] != 1 || Reads.ContainsKey(read))
                return false;
            var member = get_node(read, c);
            int name = RecordReadName(member, c);
            if (member.left != reference || !planned.TryGetValue(name, out var field) ||
                !ReadOnlyUse(read, c, captures.Parents, stopAtOuterProperty: true) || !reads.TryAdd(read, name))
                return false;
            if (field.Initializer == literal) receivers.Add(read);
            return true;
        }
    }

    static RecordList PlanNestedRows(MlirLexicalBinding binding, int literal, IEnumerable<int> receivers,
        Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        int[] incoming, DenseStringArrayProof density, NestedRowOwner holder = null)
    {
        int symbol = binding.Storage.symbol;
        int declaration = declarations[symbol].Single().Key;
        var maps = new Dictionary<int, RecordMap>();
        var records = new Dictionary<int, Field[]>();
        var lengths = new HashSet<int>();
        var pushes = new HashSet<int>();
        var rows = new List<int>();
        var elements = new List<int>();
        Field[] layout = null;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        bool ReadOnly(int id) => ReadOnlyUse(id, c, captures.Parents, stopAtOuterProperty: true);

        foreach (int reference in receivers)
        {
            if (holder == null && !captures.BindingPrecedes(declaration, reference, incoming, c)) return null;
            int member = Parent(reference);
            if (!Member(member, reference)) return null;
            if (Property(member, "length") && ReadOnly(member))
            {
                lengths.Add(member);
                continue;
            }
            if (Index(member) && ReadOnly(member))
            {
                int inner = Parent(member);
                if (!Member(inner, member) || !ReadOnly(inner)) return null;
                if (Property(inner, "length")) lengths.Add(inner);
                else if (Index(inner)) elements.Add(inner);
                else return null;
                rows.Add(member);
                continue;
            }
            int invocation = Parent(member);
            if (!Property(member, "push") || incoming[invocation] != 1 || N(invocation) is not
                { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } push || push.left != member) return null;
            for (int value = push.children; value != 0; value = N(value).next)
            {
                var map = PlanRecordMap(value, c, captures, names, declarations, incoming, density);
                if (map == null || layout != null && !SameFieldLayout(layout, map.Fields) ||
                    !maps.TryAdd(value, map) || !records.TryAdd(map.Element, map.Fields)) return null;
                layout ??= map.Fields;
            }
            pushes.Add(invocation);
        }
        return layout == null ? null : new(symbol, literal, false, records, lengths, pushes, elements,
            [], [], [], [], null, new(rows, maps, holder));

        bool Member(int id, int receiver) => id != 0 && incoming[id] == 1 &&
            N(id) is { third: 0, fourth: 0, children: 0 } member && member.left == receiver;
        bool Property(int id, string name) =>
            N(id) is { kind: NodeKind.Property, right: 0 } member && is_text(member.name, name, c);
        bool Index(int id) => N(id) is { kind: NodeKind.Index, right: not 0 } member &&
            N(member.right) is { type: not 0 } key && get_type(key.type, c).kind == TypeKind.Number;
    }
}

internal sealed partial class MlirFrontend
{
    string NestedRowType(MlirPlainClasses.Field[] fields) => $"!tsnet.clr_list<{PlainClassType(fields, list: true)}>";

    sealed partial class Body
    {
        void RequireNestedRow(int source, Value row, Func<Value> property)
        {
            if (!owner.captures.PlainClasses.NestedRowReads.ContainsKey(source)) return;
            var missing = RecordsEqual(row, MissingRecord(row.Type));
            string fail = Label(), ready = Label();
            Line($"cf.cond_br {missing.Name}, ^{fail}, ^{ready}");
            Mark(fail);
            Effect("__tsnet_require_property_receiver", Boolean(false), property());
            Jump(ready);
            Mark(ready);
        }
    }
}
