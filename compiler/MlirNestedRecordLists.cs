using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    sealed record NestedRows(List<int> Reads, Dictionary<int, RecordMap> Maps);
    internal readonly Dictionary<int, Field[]> NestedRowBindings = [];
    internal readonly Dictionary<int, Field[]> NestedRowLiterals = [];
    internal readonly Dictionary<int, Field[]> NestedRowReads = [];

    static bool IsNestedRecordList(int element, Compiler c) =>
        element != 0 && get_type(element, c) is { kind: TypeKind.Array, element: not 0 } row &&
        get_type(row.element, c).kind == TypeKind.Shape;

    static RecordList PlanNestedRows(MlirLexicalBinding binding, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        int[] incoming, DenseStringArrayProof density)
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

        foreach (int reference in names[symbol])
        {
            if (!captures.BindingPrecedes(declaration, reference, incoming, c)) return null;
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
        return layout == null ? null : new(symbol, binding.Source.left, false, records, lengths, pushes, elements,
            [], [], [], [], null, new(rows, maps));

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
