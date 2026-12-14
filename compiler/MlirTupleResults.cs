using System.Globalization;
using System.Text;
using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly Dictionary<int, Field[]> TupleLiterals = [];

    internal sealed record TupleResult(int[] Patterns, (int Expression, int[] Elements)[] Returns);

    internal static TupleResult FindTupleResult(Compiler c, MlirCapturePlan captures, RootCallSites sites,
        int[] returns, int[] incoming)
    {
        Node N(int id) => get_node(id, c);
        if (sites.Function.type == 0 || get_type(sites.Function.type, c).kind is not (TypeKind.Array or TypeKind.Any) ||
            sites.Calls.Length == 0 || returns.Length == 0) return null;
        var patterns = new List<int>(sites.Calls.Length);
        foreach (int call in sites.Calls)
        {
            int parent = captures.Parents.at(call);
            if (incoming[call] != 1 || parent == 0 ||
                !CanDestructureRecord(parent, call, N(parent), c, captures, objectPattern: false)) return null;
            patterns.Add(parent);
        }
        var literals = new List<(int Expression, int[] Elements)>(returns.Length);
        foreach (int id in returns)
        {
            if (TupleLiteralElements(id, c, incoming) is not {} elements ||
                literals.Count != 0 && literals[0].Elements.Length != elements.Length) return null;
            literals.Add((id, elements));
        }
        return new(patterns.ToArray(), literals.ToArray());
    }

    static int[] TupleLiteralElements(int id, Compiler c, int[] incoming)
    {
        if (id == 0 || incoming[id] != 1) return null;
        var node = get_node(id, c);
        // These assertions have no checked scalar conversion. The final literal still determines the layout.
        while (node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } &&
            get_type(node.type, c).kind is TypeKind.Array or TypeKind.Any or TypeKind.Unknown &&
            is_text(get_token(node.token, c).text, "as", c))
        {
            if (incoming[node.left] != 1) return null;
            node = get_node(node.left, c);
        }
        if (node is not { kind: NodeKind.Array, children: not 0, left: 0, right: 0, third: 0, fourth: 0 }) return null;
        var elements = CallbackNodes(c, node.children).ToArray();
        return elements.All(element => incoming[element] == 1 &&
            get_node(element, c).kind is not (NodeKind.Spread or NodeKind.Undefined)) ? elements : null;
    }

    void SelectTupleResults(Compiler c, MlirCapturePlan captures, RootCallSites[] sites,
        Func<Node, int[]> findReturns, ILookup<int, int> names,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming,
        Dictionary<int, Field[]> typedTupleRecords, Dictionary<int, Field[]> typedTupleProjections)
    {
        var slotNames = new List<int>();
        var storedRecords = new HashSet<int>();
        Node N(int id) => get_node(id, c);
        foreach (var site in sites)
        {
            int symbol = site.Function.symbol;
            if (RecordResults.ContainsKey(symbol) || ListResults.ContainsKey(symbol) ||
                captures.OwnedArrayReturns.ContainsKey(symbol) ||
                FindTupleResult(c, captures, site, findReturns(site.Function), incoming) is not {} tuple ||
                Select(tuple, allowNested: false) is not {} layout) continue;
            RecordResults.Add(symbol, layout);
        }
        foreach (var map in TupleMapCandidates)
        {
            var values = map.Values;
            if (captures.KnownBranches.Count != 0)
                values = values with { Returns = values.Returns.Where(tuple =>
                    !captures.InDeadBranch(tuple.Expression, c, incoming)).ToArray() };
            if (TupleMapCreations.ContainsKey(map.Creation) || map.Directories.Keys.Any(TupleMapCreations.ContainsKey) ||
                map.Bindings.Any(symbol => TupleMaps.ContainsKey(symbol) || captures.StaticBindings.ContainsKey(symbol) ||
                LocalInstances.ContainsKey(symbol)) || values.Returns.Length == 0 && !map.OnlyBareEntries ||
                map.Aliases.Any(symbol => captures.StaticBindings.ContainsKey(symbol) ||
                    LocalInstances.ContainsKey(symbol)) ||
                Select(values, allowNested: true, map) is not {} layout) continue;
            var directory = map.Directories.Count != 0 ? layout[^1] : null;
            var tag = map.HasUntupledEntries ? layout[directory == null ? ^1 : ^2] : null;
            var mapLayout = new TupleMapLayout(layout, map.Iterations.Length != 0, tag, directory);
            TupleMapCreations.Add(map.Creation, mapLayout);
            if (map.Initializers.Length != 0) TupleMapInitializers.Add(map.Creation, map.Initializers);
            foreach (var (creation, entries) in map.Directories)
            {
                TupleMapCreations.Add(creation, mapLayout);
                TupleMapInitializers.Add(creation, entries);
            }
            TupleMapDirectoryValues.UnionWith(map.DirectoryValues);
            TupleMapReads.UnionWith(map.Reads);
            TupleMapWrites.UnionWith(map.Writes);
            TupleMapIterations.UnionWith(map.Iterations);
            foreach (int symbol in map.Aliases) LocalInstances.Add(symbol, layout);
            if (tag == null) TupleMapAliases.UnionWith(map.Aliases);
            else
                foreach (int symbol in map.Aliases) TupleMapTags.Add(symbol, tag);
            foreach (int read in map.PayloadReads) TupleMapPayloadReads.Add(read, layout[0]);
            foreach (int read in map.DirectoryReads) TupleMapDirectoryReads.Add(read, directory);
            RecordAssertions.UnionWith(map.DirectoryAssertions);
            foreach (var (assignment, operand) in map.Unwraps) TupleMapUnwraps.Add(assignment, operand);
            foreach (int symbol in map.Bindings)
            {
                TupleMaps.Add(symbol, mapLayout);
                if (captures.Bindings[symbol].Scope == 0)
                {
                    ModuleTupleMaps.Add(symbol);
                    captures.Captured.Remove(symbol);
                }
            }
        }
        if (typedTupleRecords.Keys.Any(id => !storedRecords.Contains(id)) ||
            typedTupleProjections.Keys.Any(id => !Reads.ContainsKey(id)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A record stored in a tuple needs a matching typed layout.");
        if (TupleMapCandidates.Any(map => (map.ViewBranches.Length != 0 || map.Directories.Count != 0) &&
            !TupleMapCreations.ContainsKey(map.Creation)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A tuple map guard needs a proven map layout.");

        Field[] Select(TupleResult tuple, bool allowNested, TupleMap map = null)
        {
            if (tuple.Patterns.Any(RecordPatterns.ContainsKey)) return null;
            var literals = new Dictionary<int, (Field[] Fields, int Directory)>();
            string payloadStorage = map is { Directories.Count: > 0 }
                ? captures.OwnedArrayTupleElements.GetValueOrDefault(map.PayloadProducers.FirstOrDefault()) : null;
            Field[] layout = map?.OnlyBareEntries == true && payloadStorage is
                (MlirCapturePlan.Uint8ArrayStorage or MlirCapturePlan.ByteViewStorage)
                ? [new(TupleSlotName(0), 0, payloadStorage)] : null;
            foreach (var (id, elements) in tuple.Returns)
            {
                bool wrapsDirectory = map?.DirectoryValues.Contains(elements[0]) == true;
                if (wrapsDirectory && payloadStorage is not (MlirCapturePlan.Uint8ArrayStorage or MlirCapturePlan.ByteViewStorage))
                    return null;
                var fields = TupleFields(elements, allowNested, wrapsDirectory ? payloadStorage : null);
                if (fields == null || layout != null && !SameFieldLayout(fields, layout)) break;
                layout ??= fields;
                literals.Add(id, (fields, wrapsDirectory ? elements[0] : 0));
            }
            if (layout == null || literals.Count != tuple.Returns.Length) return null;
            var nestedFields = literals.Values.SelectMany(literal => literal.Fields)
                .Where(field => field.Nested != null).ToArray();
            if (nestedFields.Any(field => N(field.Initializer).kind == NodeKind.Object &&
                RecordLiterals.TryGetValue(field.Initializer, out var existing) &&
                !SameFieldLayout(existing, field.Nested))) return null;

            var bindings = new Dictionary<int, RecordPatternField[]>();
            var nestedReads = allowNested ? new Dictionary<int, Field>() : null;
            foreach (int pattern in tuple.Patterns)
            {
                var fields = MatchRecordPattern(pattern, null, c, captures, names, declarations, incoming,
                    tuple: layout, nestedReads: nestedReads);
                if (fields == null) break;
                bindings.Add(pattern, fields);
            }
            if (bindings.Count != tuple.Patterns.Length) return null;
            if (map != null)
                foreach (var (read, index) in map.Projections)
                {
                    if (index >= layout.Length || Reads.ContainsKey(read) ||
                        !nestedReads.TryAdd(read, layout[index])) return null;
                    if (layout[index].Nested is not {} nested) continue;
                    if (typedTupleProjections.TryGetValue(read, out var expected))
                    {
                        if (!SameFieldLayout(expected, nested)) return null;
                        continue;
                    }
                    int member = captures.Parents.at(read);
                    if (member == 0 || incoming[member] != 1 || N(member).left != read ||
                        Reads.ContainsKey(member) || !ReadOnlyUse(member, c, captures.Parents)) return null;
                    int name = RecordReadName(N(member), c);
                    var field = nested.FirstOrDefault(field => field.Name == name);
                    if (field == null || field.Nested != null || RecordArrayField(field) ||
                        !nestedReads.TryAdd(member, field)) return null;
                }

            Field tag = null;
            Field directory = null;
            if (map != null && (map.HasUntupledEntries || map.Unwraps.Length != 0))
            {
                if (layout[0].Storage is not (MlirCapturePlan.Uint8ArrayStorage or MlirCapturePlan.ByteViewStorage) ||
                    map.BareEntries.Any(id => captures.OwnedArrayTupleElements.GetValueOrDefault(id) != layout[0].Storage ||
                        !captures.PresentTupleMapPayloads.Contains(id)) ||
                    tuple.Returns.Any(entry => !map.DirectoryValues.Contains(entry.Elements[0]) &&
                        !captures.PresentTupleMapPayloads.Contains(entry.Elements[0])))
                    return null;
                if (map.HasUntupledEntries)
                {
                    tag = new(TupleSlotName(layout.Length), 0, "i1", Optional: true);
                    layout = [.. layout, tag];
                }
                if (map.Directories.Count != 0)
                {
                    if (map.Iterations.Length == 0 || map.Unwraps.Length == 0) return null;
                    directory = new(TupleSlotName(layout.Length), 0, SelfOrderedMapField, Optional: true);
                    layout = [.. layout, directory];
                }
            }
            foreach (var (literal, (fields, child)) in literals)
            {
                if (child != 0)
                    TupleLiterals.Add(literal, [directory with { Initializer = child }, .. fields, tag]);
                else TupleLiterals.Add(literal, directory != null ? [.. fields, tag, directory] : tag == null ? fields : [.. fields, tag]);
            }
            foreach (var field in nestedFields)
            {
                if (N(field.Initializer).kind == NodeKind.Object)
                    RecordLiterals.TryAdd(field.Initializer, field.Nested);
                if (typedTupleRecords.ContainsKey(field.Initializer)) storedRecords.Add(field.Initializer);
            }
            foreach (var (pattern, fields) in bindings) PublishRecordPattern(pattern, fields, captures);
            if (nestedReads != null)
                foreach (var (read, field) in nestedReads) Reads.Add(read, field);
            return layout;
        }

        Field[] TupleFields(int[] elements, bool allowNested, string omittedPayload)
        {
            var fields = new List<Field>();
            for (int index = 0; index < elements.Length; index++)
            {
                if (index == 0 && omittedPayload != null)
                {
                    fields.Add(new(TupleSlotName(0), 0, omittedPayload, Optional: true));
                    continue;
                }
                int id = elements[index];
                var value = N(id);
                string storage = captures.OwnedArrayTupleElements.GetValueOrDefault(id) ?? (value.type == 0 ? null : get_type(value.type, c).kind switch
                {
                    TypeKind.Number => "!tsnet.number",
                    TypeKind.Boolean => "!tsnet.optional_boolean",
                    TypeKind.String => "!tsnet.optional_string",
                    _ => null,
                });
                Field[] nested = null;
                if (storage == null && allowNested)
                {
                    if (typedTupleRecords.TryGetValue(id, out var record))
                    {
                        if (record.All(field => field.Storage is "f64" or "i1" or "!tsnet.number" or "!tsnet.optional_boolean" or
                            "!tsnet.string" or "!tsnet.optional_string" or MlirCapturePlan.PrimitiveValueStorage ||
                            field is { Nested: null, ArraySlot: 0, PayloadSlot: 0 } &&
                            (RecordArrayField(field) || field.Storage == MlirCapturePlan.ByteRecordStorage)))
                            nested = record;
                    }
                    else if (value.kind == NodeKind.Object)
                        nested = LiteralFields(id, c, leafStorage: child => OptionalStringStorage(child, c))?
                            .Select(field => field.Storage == "!tsnet.string" ?
                                field with { Storage = "!tsnet.optional_string" } : field).ToArray();
                }
                if (storage == null && nested == null) return null;
                fields.Add(new(TupleSlotName(fields.Count), id, storage, nested));
            }
            return fields.ToArray();
        }

        int TupleSlotName(int index)
        {
            if (index == slotNames.Count)
            {
                var bytes = Encoding.UTF8.GetBytes("Item" + (index + 1).ToString(CultureInfo.InvariantCulture));
                int start = c.source.length();
                c.source.append(bytes);
                slotNames.Add(source_text(start, bytes.Length, c));
            }
            return slotNames[index];
        }
    }
}

internal sealed partial class MlirCapturePlan
{
    sealed record OwnedTupleColumn(int[] Producers, (int Pattern, int Symbol)[] Bindings, bool AllowsViews, int[] Reads);

    Dictionary<int, OwnedTupleColumn> FindOwnedTupleColumns(Compiler c, ILookup<int, int> names,
        ILookup<int, int> functionValues, ILookup<int, int> returns,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming)
    {
        var columns = new Dictionary<int, OwnedTupleColumn>();
        foreach (var site in MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming))
        {
            var expressions = MlirPlainClasses.RecordReturnExpressions(site.Function, c, this, returns, incoming);
            if (MlirPlainClasses.FindTupleResult(c, this, site, expressions, incoming) is {} tuple) AddColumns(tuple);
        }
        foreach (var map in PlainClasses.TupleMapCandidates)
            AddColumns(map.Values, map);
        return columns;

        void AddColumns(MlirPlainClasses.TupleResult tuple, MlirPlainClasses.TupleMap map = null)
        {
            int count = map?.OnlyBareEntries == true ? 1 : tuple.Returns[0].Elements.Length;
            var bindings = Enumerable.Range(0, count).Select(_ => new List<(int Pattern, int Symbol)>()).ToArray();
            if (!tuple.Patterns.All(MatchPattern)) return;
            for (int index = 0; index < count; index++)
            {
                int[] producers = index == 0 && map != null ? map.PayloadProducers.ToArray() :
                    tuple.Returns.Select(result => result.Elements[index]).ToArray();
                var reads = map?.Projections.Where(projection => projection.Index == index).Select(projection => projection.Read).ToArray() ?? [];
                if (index == 0 && map != null) reads = [.. reads, .. map.PayloadReads];
                var column = new OwnedTupleColumn(producers, bindings[index].ToArray(), map != null, reads);
                foreach (int producer in producers) columns.Add(producer, column);
            }

            bool MatchPattern(int id)
            {
                int index = 0;
                for (int child = get_node(id, c).children; child != 0; child = get_node(child, c).next, index++)
                {
                    if (index >= count || incoming[child] != 1) return false;
                    var binding = get_node(child, c);
                    if (binding is { kind: NodeKind.Undefined, constant: true, left: 0 }) continue;
                    if (binding is not { kind: NodeKind.Binding, symbol: not 0, left: 0, right: 0,
                        third: 0, fourth: 0, children: 0, constant: false } ||
                        !Declarations.TryGetValue(child, out var lexical) || lexical.IsVar || lexical.IsParameter ||
                        declarations[binding.symbol].Count() != 1) return false;
                    bindings[index].Add((id, binding.symbol));
                }
                return true;
            }
        }
    }
}
