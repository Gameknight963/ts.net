using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    sealed record RecordListOwner(int Literal, Field[] Fields, Dictionary<int, int> Reads, NestedRowReturn Result);
    sealed record NestedRows(List<int> Reads, Dictionary<int, RecordMap> Maps);
    sealed record ClassRecordListLayout(Field[] Fields, int[] FreshLists, int[] Methods);
    readonly Dictionary<int, ClassRecordListLayout> classRecordListLayouts = [];
    readonly HashSet<int> provedClassListRowStores = [];
    readonly List<(RecordList List, int[] ReturningMethods, int[] ForwardedReads)> classRecordListFlows = [];
    readonly List<int[]> classChildListArguments = [];
    internal readonly Dictionary<int, Field[]> NestedRowBindings = [];
    internal readonly Dictionary<int, Field[]> NestedRowLiterals = [];
    internal readonly Dictionary<int, Field[]> NestedRowReads = [];

    internal void ValidateClassRecordLists()
    {
        foreach (var (literal, list) in classRecordListLayouts)
        {
            if (!ListLiterals.TryGetValue(literal, out var layout) || !SameFieldLayout(list.Fields, layout))
                throw new Tsnet.Mlir.MlirTypedRejectionException("Dynamic code is disabled. A class list needs a matching record layout at every use.");
            if (list.Methods.Any(method => !ListResults.TryGetValue(method, out var result) || !SameFieldLayout(layout, result)))
                throw new Tsnet.Mlir.MlirTypedRejectionException("Dynamic code is disabled. A returned class list needs a typed layout at every call.");
            foreach (int initializer in list.FreshLists) ListLiterals.Add(initializer, layout);
        }
        foreach (var (input, literal) in ClassListRowStores)
        {
            var row = RecordListAtReads.GetValueOrDefault(input) ?? ListReads.GetValueOrDefault(input);
            if (!provedClassListRowStores.Contains(input) || row == null ||
                !CompatiblePayloadCopy(row, classRecordListLayouts[literal].Fields))
                throw new Tsnet.Mlir.MlirTypedRejectionException("Dynamic code is disabled. A saved list item needs a matching record layout.");
        }
    }

    static bool IsNestedRecordList(int element, Compiler c) =>
        element != 0 && get_type(element, c) is { kind: TypeKind.Array, element: not 0 } row &&
        get_type(row.element, c).kind is TypeKind.Shape or TypeKind.RecordUnion;

    static IEnumerable<(int Literal, bool Nested)> RecordListFieldLiterals(MlirLexicalBinding binding, Compiler c)
    {
        var literal = get_node(binding.Source.left, c);
        for (int entry = literal.children; entry != 0; entry = get_node(entry, c).next)
        {
            var member = get_node(entry, c);
            if (member is not { kind: NodeKind.Property, name: not 0, left: not 0 } ||
                get_node(member.left, c) is not { kind: NodeKind.Array, children: 0 }) continue;
            int declared = field(binding.Storage.type, member.name, c);
            if (declared == 0 || get_type(get_field(declared, c).type, c) is not
                { kind: TypeKind.Array, element: not 0 } array) continue;
            if (get_type(array.element, c).kind is TypeKind.Shape or TypeKind.RecordUnion) yield return (member.left, false);
            else if (IsNestedRecordList(array.element, c)) yield return (member.left, true);
        }
    }

    static string OptionalStringStorage(int id, Compiler c) =>
        get_node(id, c) is { type: not 0 } value && get_type(value.type, c).kind == TypeKind.String
            ? "!tsnet.optional_string" : null;

    RecordList[] PlanRecordListFields(MlirLexicalBinding binding, (int Literal, bool Nested)[] literals,
        Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        int[] incoming, DenseStringArrayProof density)
    {
        int record = binding.Source.left;
        if (incoming[record] != 1 || literals.Any(field => incoming[field.Literal] != 1)) return null;
        var lists = literals.ToDictionary(field => field.Literal, field => (field.Nested, Receivers: new List<int>()));
        var fields = LiteralFields(record, c, leafStorage: id => lists.TryGetValue(id, out var list)
            ? list.Nested ? "!tsnet.clr_list" : "!tsnet.clr_record_list"
            : OptionalStringStorage(id, c));
        if (fields == null || fields.Any(field => incoming[field.Initializer] != 1)) return null;
        var planned = fields.ToDictionary(field => field.Name);
        var reads = new Dictionary<int, int>();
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
        var owner = new RecordListOwner(record, fields, reads, result);
        var plans = new List<RecordList>(literals.Length);
        foreach (var (literal, list) in lists)
        {
            var plan = PlanClosedRecordList(binding, literal, list.Nested, list.Receivers,
                c, captures, names, declarations, incoming, density, owner);
            if (plan == null) return null;
            plans.Add(plan);
        }
        return plans.ToArray();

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
            if (lists.TryGetValue(field.Initializer, out var list)) list.Receivers.Add(read);
            return true;
        }
    }

    static RecordList PlanClosedRecordList(MlirLexicalBinding binding, int literal, bool nested, IEnumerable<int> receivers,
        Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        int[] incoming, DenseStringArrayProof density, RecordListOwner holder = null) =>
        PlanClosedRecordList(binding.Storage.symbol, holder == null ? declarations[binding.Storage.symbol].Single().Key : 0,
            literal, nested, receivers, c, captures, names, declarations, incoming, density, holder);

    static RecordList PlanClosedRecordList(int symbol, int declaration, int literal, bool nested, IEnumerable<int> receivers,
        Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        int[] incoming, DenseStringArrayProof density, RecordListOwner holder = null, bool allowDifferentRows = false,
        Func<int, (int Literal, Field[] Fields)[]> describeProducer = null, Func<IEnumerable<int>> forwardedPushes = null)
    {
        var maps = new Dictionary<int, RecordMap>();
        var records = new Dictionary<int, Field[]>();
        var lengths = new HashSet<int>();
        var pushes = new HashSet<int>();
        var rows = new List<int>();
        var elements = new List<int>();
        var atReads = new HashSet<int>();
        var pops = new HashSet<int>();
        var deferred = new List<int>();
        var producerRows = new Dictionary<int, Field[]>();
        var predicates = new Dictionary<int, RecordPredicate>();
        Field[] layout = null;
        bool differentLiteralRows = false;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        bool ReadOnly(int id) => ReadOnlyUse(id, c, captures.Parents, stopAtOuterProperty: true);

        foreach (int reference in receivers)
        {
            if (declaration != 0 && !captures.BindingPrecedes(declaration, reference, incoming, c)) return null;
            int member = Parent(reference);
            if (!Member(member, reference)) return null;
            if (Property(member, "length") && ReadOnly(member))
            {
                lengths.Add(member);
                continue;
            }
            if (Index(member) && ReadOnly(member))
            {
                if (!nested)
                {
                    elements.Add(member);
                    continue;
                }
                int inner = Parent(member);
                if (!Member(inner, member) || !ReadOnly(inner)) return null;
                if (Property(inner, "length")) lengths.Add(inner);
                else if (Index(inner)) elements.Add(inner);
                else return null;
                rows.Add(member);
                continue;
            }
            int invocation = Parent(member);
            if (!nested && Property(member, "at") && incoming[invocation] == 1 &&
                N(invocation) is { kind: NodeKind.Call } at && at.left == member && RecordListAtCall(at, c))
            {
                atReads.Add(invocation);
                continue;
            }
            if (!nested && (Property(member, "some") || Property(member, "every")) &&
                incoming[invocation] == 1 && N(invocation) is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } predicateCall &&
                predicateCall.left == member &&
                PlanRecordPredicate(invocation, reference, Property(member, "some"), c, captures, incoming) is {} predicate)
            {
                if (!predicates.TryAdd(invocation, predicate)) return null;
                continue;
            }
            if (!nested && Property(member, "pop") && incoming[invocation] == 1 &&
                N(invocation) is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: 0 } pop &&
                pop.left == member && N(Parent(invocation)) is { kind: NodeKind.Expression } statement &&
                statement.left == invocation)
            {
                pops.Add(invocation);
                continue;
            }
            if (!Property(member, "push") || incoming[invocation] != 1 || N(invocation) is not
                { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } push || push.left != member) return null;
            if (!IncludePush(push)) return null;
            pushes.Add(invocation);
        }
        HashSet<int> plannedForwardedPushes = null;
        if (layout == null && forwardedPushes != null)
        {
            foreach (int push in forwardedPushes())
            {
                if (!IncludePush(N(push))) return null;
                (plannedForwardedPushes ??= []).Add(push);
            }
        }
        return layout == null ? null : new(symbol, literal, false, records, lengths, pushes, elements,
            [], [], deferred, [], null, nested ? new(rows, maps) : null, holder, Pops: pops, AtReads: atReads,
            DifferentLiteralRows: differentLiteralRows, ProducerRows: producerRows.Values.ToArray(),
            Predicates: predicates.Count == 0 ? null : predicates,
            ForwardedPushes: plannedForwardedPushes);

        bool IncludePush(Node push)
        {
            for (int value = push.children; value != 0; value = N(value).next)
            {
                int element = value;
                Field[] fields;
                if (nested)
                {
                    var map = PlanRecordMap(value, c, captures, names, declarations, incoming, density);
                    if (map == null || !maps.TryAdd(value, map)) return false;
                    element = map.Element;
                    fields = map.Fields;
                }
                else
                {
                    if (incoming[value] != 1) return false;
                    fields = LiteralFields(value, c, leafStorage: id => OptionalStringStorage(id, c));
                }
                if (fields == null && describeProducer?.Invoke(value) is { Length: > 0 } witnesses)
                {
                    // These literals describe storage. The later record proof still checks the original pushed value.
                    foreach (var (exit, row) in witnesses)
                    {
                        if (!IncludeLayout(row)) return false;
                        producerRows.TryAdd(exit, row);
                    }
                    deferred.Add(value);
                }
                else if (fields == null || !IncludeLayout(fields) || !records.TryAdd(element, fields)) return false;
            }
            return true;
        }

        bool IncludeLayout(Field[] fields)
        {
            if (layout != null && !SameFieldLayout(layout, fields))
            {
                if (!allowDifferentRows) return false;
                differentLiteralRows = true;
            }
            layout ??= fields;
            return true;
        }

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
        void RequireRecordListReceiver(int source, Value row, Func<Value> property)
        {
            if (!owner.captures.PlainClasses.NestedRowReads.ContainsKey(source) &&
                !owner.captures.PlainClasses.RecursiveListFields.Contains(source) &&
                !owner.captures.PlainClasses.NullableRecordListValues.Contains(source)) return;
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
