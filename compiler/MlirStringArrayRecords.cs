using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    void SelectStringArrayRecord(MlirLexicalBinding binding, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, int[] incoming)
    {
        int symbol = binding.Storage.symbol;
        int literal = binding.Source.left;
        if (Instances.ContainsKey(symbol) || captures.StaticBindings.ContainsKey(symbol)) return;

        Node N(int id) => get_node(id, c);
        var arrays = new HashSet<int>();
        var records = new Dictionary<int, Field[]>();
        var reads = new Dictionary<int, Field>();
        var layout = LiteralFields(literal, c, allowNested: true, leafStorage: ArrayStorage);
        if (layout == null || arrays.Count == 0 || !CollectLiterals(literal, layout) ||
            !names[symbol].All(read => FollowRead(read, layout, 16)) || reads.Count == 0) return;

        foreach (var (id, fields) in records) RecordLiterals.Add(id, fields);
        foreach (var (id, field) in reads) Reads.Add(id, field);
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
            return field != null && !Reads.ContainsKey(id) && reads.TryAdd(id, field) &&
                (field.Nested == null ? ArrayRead(id) : FollowRead(id, field.Nested, budget - 1));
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
}
