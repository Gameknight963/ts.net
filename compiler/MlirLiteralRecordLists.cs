using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly Dictionary<int, Field[]> RecordLiterals = [];
    internal readonly HashSet<int> NullableListReads = [];
    internal readonly HashSet<int> ModuleLists = [];

    static IEnumerable<int> RecordModuleDeclarations(int first, Compiler c)
    {
        for (int id = first; id != 0; id = get_node(id, c).next)
        {
            var node = get_node(id, c);
            if (node.kind == NodeKind.Block && node.name == 0)
            {
                foreach (int child in RecordModuleDeclarations(node.children, c)) yield return child;
            }
            else if (node.kind == NodeKind.Variable) yield return id;
        }
    }
    static int[] RecordIncomingEdges(Compiler c)
    {
        var incoming = new int[c.node_store.count() + 1];
        for (int id = 1; id < incoming.Length; id++)
        {
            var node = get_node(id, c);
            incoming[node.left]++;
            incoming[node.right]++;
            incoming[node.third]++;
            incoming[node.fourth]++;
            for (int child = node.children; child != 0; child = get_node(child, c).next)
                if (child != node.fourth) incoming[child]++;
        }
        return incoming;
    }

    static Field[] LiteralFields(int id, Compiler c)
    {
        Node N(int entry) => get_node(entry, c);
        bool StringValue(int entry, int budget = 16)
        {
            if (budget == 0 || entry == 0) return false;
            var value = N(entry);
            return value.kind == NodeKind.String || value.kind == NodeKind.Conditional &&
                StringValue(value.right, budget - 1) && StringValue(value.third, budget - 1);
        }

        var node = N(id);
        if (node.kind != NodeKind.Object || node.constant || node.left != 0 || node.right != 0 ||
            node.third != 0 || node.fourth != 0 || node.children == 0) return null;
        var fields = new List<Field>();
        var fieldNames = new HashSet<int>();
        for (int child = node.children; child != 0; child = N(child).next)
        {
            var field = N(child);
            if (field.kind != NodeKind.Property || field.name == 0 || field.left == 0 ||
                field.right != 0 || field.third != 0 || field.fourth != 0 || field.children != 0 ||
                field.constant || is_text(field.name, "__proto__", c) || !fieldNames.Add(field.name))
                return null;
            int size = text_size(field.name, c);
            if (size == 0 || Enumerable.Range(0, size).Any(offset => text_byte(field.name, offset, c) == 0))
                return null;
            var value = N(field.left);
            string storage = value.type == 0 ? null : get_type(value.type, c).kind switch
            {
                TypeKind.Number => "!tsnet.number",
                TypeKind.Boolean => "!tsnet.optional_boolean",
                TypeKind.String when StringValue(field.left) => "!tsnet.string",
                _ => null
            };
            if (storage == null) return null;
            fields.Add(new(field.name, field.left, storage));
        }
        return fields.ToArray();
    }

    internal void SelectLiteralLists(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => get_node(id, c);
        var declarations = captures.Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        bool ConstantBinding(MlirLexicalBinding binding) =>
            binding.Source.kind == NodeKind.Variable && binding.Source.constant && binding.Source.fourth == 0 &&
            !binding.IsVar && !binding.IsParameter && declarations[binding.Storage.symbol].Count() == 1;
        bool LocalConstant(MlirLexicalBinding binding) => ConstantBinding(binding) &&
            binding.Scope > 0 && !captures.Captured.Contains(binding.Storage.symbol);
        var module = RecordModuleDeclarations(c.statements, c).ToHashSet();
        var candidates = captures.Declarations.Where(entry =>
            entry.Value.Scope == 0 ? module.Contains(entry.Key) && ConstantBinding(entry.Value) : LocalConstant(entry.Value))
            .Select(entry => entry.Value).Where(binding =>
            binding.Storage.type != 0 && binding.Source.left != 0 && N(binding.Source.left).kind == NodeKind.Array &&
            get_type(binding.Storage.type, c) is { kind: TypeKind.Array, element: not 0 } type &&
            get_type(type.element, c).kind == TypeKind.Shape && !Lists.ContainsKey(binding.Storage.symbol)).ToArray();
        if (candidates.Length == 0) return;

        int Parent(int id) => captures.Parents.at(id);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = RecordIncomingEdges(c);

        bool ReadOnly(int id) => ReadOnlyUse(id, c, captures.Parents);

        foreach (var binding in candidates) SelectList(binding);

        void SelectList(MlirLexicalBinding binding)
        {
            int list = binding.Storage.symbol, literal = binding.Source.left;
            Field[] layout = null;
            var fieldsByName = new Dictionary<int, Field>();
            var records = new Dictionary<int, Field[]>();
            var lengths = new HashSet<int>();
            var pushes = new HashSet<int>();
            var indices = new List<int>();
            var reads = new Dictionary<int, Field>();
            var aliases = new HashSet<int>();

            bool IncludeItems(int first)
            {
                for (int item = first; item != 0; item = N(item).next)
                {
                    var fields = incoming[item] == 1 ? LiteralFields(item, c) : null;
                    if (fields == null) return false;
                    if (layout == null)
                    {
                        layout = fields;
                        foreach (var field in fields) fieldsByName.Add(field.Name, field);
                    }
                    else if (fields.Length != layout.Length || fields.Any(field =>
                        !fieldsByName.TryGetValue(field.Name, out var expected) || expected.Storage != field.Storage))
                        return false;
                    if (!records.TryAdd(item, fields)) return false;
                }
                return true;
            }

            if (!IncludeItems(N(literal).children)) return;
            foreach (int reference in names[list])
            {
                int id = Parent(reference);
                if (id == 0 || incoming[reference] != 1 || incoming[id] != 1) return;
                var member = N(id);
                if (member.left != reference || member.third != 0 || member.fourth != 0) return;
                if (member.kind == NodeKind.Index && member.right != 0 && N(member.right).type != 0 &&
                    get_type(N(member.right).type, c).kind == TypeKind.Number && ReadOnly(id))
                    indices.Add(id);
                else if (member.kind == NodeKind.Property && member.right == 0 &&
                    is_text(member.name, "length", c) && ReadOnly(id))
                    lengths.Add(id);
                else if (member.kind == NodeKind.Property && member.right == 0 && is_text(member.name, "push", c))
                {
                    int call = Parent(id);
                    if (call == 0 || N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } operation ||
                        operation.left != id || !IncludeItems(operation.children)) return;
                    pushes.Add(call);
                }
                else return;
            }
            if (layout == null || indices.Count == 0) return;
            // Fixed numeric records already have a lowering that can eliminate
            // list storage and checked index conversions.
            if (binding.Scope > 0 && pushes.Count == 0 && layout.All(field => field.Storage == "!tsnet.number")) return;
            if (!indices.All(UseElement)) return;

            bool UseElement(int value)
            {
                int id = Parent(value);
                if (id == 0 || incoming[value] != 1 || incoming[id] != 1) return false;
                var consumer = N(id);
                if (consumer.kind == NodeKind.Property && consumer.left == value &&
                    consumer.right == 0 && consumer.third == 0 && consumer.fourth == 0 &&
                    fieldsByName.TryGetValue(consumer.name, out var field) && ReadOnly(id))
                    return reads.TryAdd(id, field);
                if (!captures.Declarations.TryGetValue(id, out var local) ||
                    !LocalConstant(local) || local.Source.left != value ||
                    LocalInstances.ContainsKey(local.Storage.symbol) || !aliases.Add(local.Storage.symbol))
                    return false;
                return names[local.Storage.symbol].All(UseElement);
            }

            Lists.Add(list, layout);
            if (binding.Scope == 0)
            {
                ModuleLists.Add(list);
                captures.Captured.Remove(list);
            }
            ListLiterals.Add(literal, layout);
            ListLengths.UnionWith(lengths);
            ListPushes.UnionWith(pushes);
            foreach (var (id, fields) in records) RecordLiterals.Add(id, fields);
            foreach (int id in indices) ListReads.Add(id, layout);
            NullableListReads.UnionWith(indices);
            foreach (int symbol in aliases) LocalInstances.Add(symbol, layout);
            foreach (var (id, field) in reads) Reads.Add(id, field);
        }
    }
}
