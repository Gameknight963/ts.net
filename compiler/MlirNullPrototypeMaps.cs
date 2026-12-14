using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly HashSet<int> RecordMapReads = [];
    internal readonly HashSet<int> RecordMapMembershipTests = [];

    internal void SelectNullPrototypeRecordMaps(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        int[] incoming = null;
        var candidates = captures.Declarations.Select(pair =>
            (Declaration: pair.Key, Binding: pair.Value,
                Creation: NullPrototypeRecordMapCall(pair.Value.Source.left, c, ref incoming)))
            .Where(candidate => candidate.Creation != 0).ToArray();
        if (candidates.Length == 0) return;

        var creations = candidates.Select(candidate => candidate.Creation).ToHashSet();
        var ids = Enumerable.Range(1, c.node_store.count());
        if (ids.Any(ExposesObject)) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var declarationCounts = captures.Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var moduleDeclarations = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();

        foreach (var (declaration, binding, _) in candidates)
        {
            int symbol = binding.Storage.symbol;
            bool module = binding.Scope == 0;
            if (binding is not { IsVar: false, IsParameter: false, Source: { kind: NodeKind.Variable, constant: true } } ||
                declarationCounts[symbol].Count() != 1 || TupleMaps.ContainsKey(symbol) ||
                (module ? !moduleDeclarations.Contains(declaration) : captures.Captured.Contains(symbol))) continue;

            var entries = new Dictionary<int, Field[]>();
            var writes = new List<int>();
            var reads = new List<int>();
            var membership = new List<int>();
            if (!names[symbol].All(MapUse) || entries.Count == 0) continue;
            var layout = entries.Values.First();
            if (!entries.Values.All(fields => SameFieldLayout(layout, fields))) continue;

            var fieldsByName = layout.ToDictionary(field => field.Name);
            var fieldReads = new Dictionary<int, Field>();
            var lookupBindings = new HashSet<int>();
            if (!reads.All(UseLookup)) continue;

            var mapLayout = new TupleMapLayout(layout, Ordered: false);
            TupleMaps.Add(symbol, mapLayout);
            TupleMapCreations.Add(binding.Source.left, mapLayout);
            if (module)
            {
                ModuleTupleMaps.Add(symbol);
                captures.Captured.Remove(symbol);
            }
            foreach (var (id, fields) in entries) RecordLiterals.Add(id, fields);
            foreach (int local in lookupBindings) LocalInstances.Add(local, layout);
            foreach (var (id, field) in fieldReads) Reads.Add(id, field);
            NullableRecordBindings.UnionWith(lookupBindings);
            RecursiveRecordReads.UnionWith(reads);
            RecordMapReads.UnionWith(reads);
            RecordMapMembershipTests.UnionWith(membership);
            TupleMapWrites.UnionWith(writes);

            bool MapUse(int reference)
            {
                if (incoming[reference] != 1 || !Precedes(declaration, reference, module)) return false;
                int accessId = Parent(reference);
                var access = N(accessId);
                if (HasOwnCall(accessId) && access.children == reference && StringKey(N(reference).next))
                {
                    membership.Add(accessId);
                    return true;
                }
                if (incoming[accessId] != 1 || access.left != reference ||
                    RecordReadName(access, c) == 0 &&
                    !(access is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
                        StringKey(access.right))) return false;
                int parent = Parent(accessId);
                var use = N(parent);
                if (use.kind != NodeKind.Assign || use.left != accessId)
                {
                    reads.Add(accessId);
                    return true;
                }
                if (incoming[parent] != 1 || N(Parent(parent)) is not { kind: NodeKind.Expression } statement ||
                    statement.left != parent || !MlirCapturePlan.PlainAssignment(use, c) ||
                    incoming[use.right] != 1 || RecordLiterals.ContainsKey(use.right) ||
                    LiteralFields(use.right, c, leafStorage: StringFieldStorage) is not {} fields) return false;
                entries.Add(use.right, fields.Select(field => field.Storage == "!tsnet.string"
                    ? field with { Storage = "!tsnet.optional_string" } : field).ToArray());
                writes.Add(parent);
                return true;
            }

            bool UseLookup(int id)
            {
                if (UseEntry(id)) return true;
                int variable = Parent(id);
                if (N(variable) is not { kind: NodeKind.Variable, constant: true, symbol: not 0 } local ||
                    local.left != id || !captures.Declarations.TryGetValue(variable, out var declared) ||
                    declared.IsVar || declared.IsParameter || captures.Captured.Contains(local.symbol) ||
                    declarationCounts[local.symbol].Count() != 1 || LocalInstances.ContainsKey(local.symbol) ||
                    Instances.ContainsKey(local.symbol)) return false;
                if (!names[local.symbol].All(read => Precedes(variable, read, declared.Scope == 0) && UseEntry(read)))
                    return false;
                return lookupBindings.Add(local.symbol);
            }

            bool UseEntry(int id)
            {
                if (incoming[id] != 1) return false;
                if (RecordPresenceTest(id, c, captures.Parents).Condition != 0) return true;
                int member = Parent(id);
                var read = N(member);
                if (read.left != id || incoming[member] != 1 || Reads.ContainsKey(member) ||
                    !fieldsByName.TryGetValue(RecordReadName(read, c), out var field) ||
                    !ReadOnlyUse(member, c, captures.Parents, stopAtOuterProperty: true)) return false;
                return fieldReads.TryAdd(member, field);
            }
        }

        bool Precedes(int declaration, int use, bool module) => module
            ? captures.ModuleBindingPrecedes(declaration, use, incoming, c)
            : captures.BindingPrecedes(declaration, use, incoming, c);

        bool StringKey(int id) => incoming[id] == 1 &&
            (LiteralKey(N(id), c) != 0 || N(id).type != 0 && get_type(N(id).type, c).kind == TypeKind.String);

        string StringFieldStorage(int id) => N(id).type != 0 && get_type(N(id).type, c).kind == TypeKind.String
            ? "!tsnet.optional_string" : null;

        bool HasOwnCall(int id)
        {
            var call = N(id);
            if (call is not { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0, children: not 0 } ||
                N(call.left) is not { kind: NodeKind.Property, constant: true, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } property ||
                !is_text(property.name, "hasOwn", c) || !IsObjectNamespace(N(property.left))) return false;
            int key = N(call.children).next;
            return key != 0 && N(key).next == 0 &&
                incoming[id] == 1 && incoming[call.left] == 1 && incoming[property.left] == 1;
        }

        bool ExposesObject(int id)
        {
            var node = N(id);
            if (node.kind is not (NodeKind.Name or NodeKind.BuiltinNamespace)) return false;
            int text = node.kind == NodeKind.Name ? node.name : get_token(node.token, c).text;
            if (is_text(text, "eval", c) || is_text(text, "globalThis", c) || is_text(text, "global", c) ||
                is_text(text, "window", c) || is_text(text, "self", c) || is_text(text, "Function", c)) return true;
            if (!IsObjectNamespace(node)) return false;
            int member = Parent(id);
            int call = Parent(member);
            return N(member).left != id || N(call).left != member ||
                !creations.Contains(call) && !HasOwnCall(call);
        }

        bool IsObjectNamespace(Node node) =>
            node.kind == NodeKind.BuiltinNamespace && is_text(get_token(node.token, c).text, "Object", c) ||
            node is { kind: NodeKind.Name, symbol: 0 } && is_text(node.name, "Object", c);
    }
}
