using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly Dictionary<int, Field[]> StringArrayRecordSelections = [];

    void SelectStringArrayRecord(MlirLexicalBinding binding, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming)
    {
        int symbol = binding.Storage.symbol;
        int literal = binding.Source.left;
        if (Instances.ContainsKey(symbol) || captures.StaticBindings.ContainsKey(symbol)) return;

        Node N(int id) => get_node(id, c);
        var arrays = new HashSet<int>();
        var records = new Dictionary<int, Field[]>();
        var reads = new Dictionary<int, Field>();
        var selections = new Dictionary<int, Field[]>();
        var layout = LiteralFields(literal, c, allowNested: true, leafStorage: ArrayStorage);
        if (layout == null || arrays.Count == 0 || !CollectLiterals(literal, layout) ||
            !names[symbol].All(read => FollowRead(read, layout, 16)) || reads.Count == 0) return;

        foreach (var (id, fields) in records) RecordLiterals.Add(id, fields);
        foreach (var (id, field) in reads) Reads.Add(id, field);
        foreach (var (id, fields) in selections) StringArrayRecordSelections.Add(id, fields);
        captures.StringArrayLiterals.UnionWith(arrays.Where(id => N(id).kind == NodeKind.Array));
        Instances.Add(symbol, layout);
        captures.Captured.Remove(symbol);

        string ArrayStorage(int id)
        {
            if (incoming[id] != 1) return null;
            var value = N(id);
            if (value.kind == NodeKind.Array)
            {
                for (int item = value.children; item != 0; item = N(item).next)
                    if (incoming[item] != 1 || N(item).kind != NodeKind.String) return null;
            }
            else if (value.kind != NodeKind.Call || !captures.FilledStringMaps.ContainsKey(value.children))
                return null;
            arrays.Add(id);
            return MlirCapturePlan.StringArrayStorage;
        }

        bool CollectLiterals(int id, Field[] fields)
        {
            if (incoming[id] != 1 || RecordLiterals.ContainsKey(id) || !records.TryAdd(id, fields)) return false;
            return fields.All(field => field.Nested == null
                ? field.Storage == MlirCapturePlan.StringArrayStorage
                : CollectLiterals(field.Initializer, field.Nested));
        }

        bool FollowRead(int receiver, Field[] fields, int budget)
        {
            if (budget == 0 || !Member(receiver, out int id, out var member)) return false;
            int name = RecordReadName(member, c);
            var field = fields.FirstOrDefault(field => field.Name == name);
            if (name == 0 && member.kind == NodeKind.Index)
            {
                var keys = new HashSet<int>();
                int keyBudget = 32;
                if (!CollectKeys(member.right, keys, ref keyBudget))
                {
                    keys.Clear();
                    if (!GuardedStringKeys(member.right, fields, keys, c, captures, names, declarations, incoming))
                        return false;
                }
                var selected = fields.Where(candidate => keys.Contains(candidate.Name)).ToArray();
                if (selected.Length == 0 || selected.Length != keys.Count) return false;
                field = selected[0];
                if (selected.Any(candidate => candidate.Storage != field.Storage ||
                    (field.Nested == null ? candidate.Nested != null :
                        candidate.Nested == null || !SameFieldLayout(field.Nested, candidate.Nested))) ||
                    !selections.TryAdd(id, selected)) return false;
            }
            return field != null && !Reads.ContainsKey(id) && reads.TryAdd(id, field) &&
                (field.Nested == null ? ArrayRead(id) : FollowRead(id, field.Nested, budget - 1));
        }

        bool CollectKeys(int id, HashSet<int> keys, ref int budget)
        {
            if (budget-- == 0 || incoming[id] != 1) return false;
            var key = N(id);
            if (key is { kind: NodeKind.String, left: 0, right: 0, third: 0, fourth: 0, children: 0 })
            {
                keys.Add(get_token(key.token, c).text);
                return true;
            }
            if (key is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 })
                return CollectKeys(key.right, keys, ref budget) && CollectKeys(key.third, keys, ref budget);
            if (key is not { kind: NodeKind.Name, type: not 0 } ||
                get_type(key.type, c).kind != TypeKind.String) return false;
            int initializer = LocalConstInitializer(id, c, captures, declarations, incoming);
            return initializer != 0 && CollectKeys(initializer, keys, ref budget);
        }

        bool ArrayRead(int receiver)
        {
            if (!Member(receiver, out int id, out var member) || !ReadOnlyUse(id, c, captures.Parents)) return false;
            int use = captures.Parents.at(id);
            if (use != 0 && N(use) is { kind: NodeKind.OptionalChain } chain && chain.left == id)
                return false;
            if (member.kind == NodeKind.Property) return is_text(member.name, "length", c);
            return N(member.right).type != 0 && get_type(N(member.right).type, c).kind == TypeKind.Number;
        }

        bool Member(int receiver, out int id, out Node member)
        {
            id = captures.Parents.at(receiver);
            member = id == 0 ? default : N(id);
            return id != 0 && incoming[id] == 1 && incoming[receiver] == 1 &&
                member is { third: 0, fourth: 0, children: 0 } && member.left == receiver &&
                (member.kind == NodeKind.Property && member.right == 0 ||
                 member.kind == NodeKind.Index && member.right != 0 && incoming[member.right] == 1);
        }
    }

    static int LocalConstInitializer(int reference, Compiler c, MlirCapturePlan captures,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming)
    {
        var name = get_node(reference, c);
        if (name.kind != NodeKind.Name || incoming[reference] != 1 || declarations[name.symbol].Count() != 1) return 0;
        var (declaration, local) = declarations[name.symbol].Single();
        if (local is not { Scope: > 0, IsVar: false, IsParameter: false,
            Source: { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } source })
            return 0;
        // The local helper planner proves each reader's calls follow the captured declaration.
        bool ready = RecordLookupOwner(reference, c, captures) == RecordLookupOwner(declaration, c, captures)
            ? captures.BindingPrecedes(declaration, reference, incoming, c)
            : captures.CapturedOnlyByLocalArrows(name.symbol);
        return ready ? source.left : 0;
    }

    static int RecordLookupOwner(int id, Compiler c, MlirCapturePlan captures)
    {
        while (id != 0 && get_node(id, c).kind != NodeKind.Function) id = captures.Parents.at(id);
        return id;
    }
}
