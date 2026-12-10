using System.Globalization;
using System.Text;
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
            var node = N(id);
            if (incoming[id] != 1) return null;
            if (node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                node.type != 0 && get_type(node.type, c).kind == TypeKind.Array &&
                is_text(get_token(node.token, c).text, "as", c) && incoming[node.left] == 1)
                node = N(node.left);
            if (node is not { kind: NodeKind.Array, children: not 0, left: 0, right: 0, third: 0, fourth: 0 }) return null;
            var elements = CallbackNodes(c, node.children).ToArray();
            if (literals.Count != 0 && literals[0].Elements.Length != elements.Length ||
                elements.Any(element => incoming[element] != 1 || N(element).kind is NodeKind.Spread or NodeKind.Undefined))
                return null;
            literals.Add((id, elements));
        }
        return new(patterns.ToArray(), literals.ToArray());
    }

    void SelectTupleResults(Compiler c, MlirCapturePlan captures, RootCallSites[] sites,
        Func<Node, int[]> findReturns, ILookup<int, int> names,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming)
    {
        var slotNames = new List<int>();
        Node N(int id) => get_node(id, c);
        foreach (var site in sites)
        {
            int symbol = site.Function.symbol;
            if (RecordResults.ContainsKey(symbol) || ListResults.ContainsKey(symbol) ||
                captures.OwnedArrayReturns.ContainsKey(symbol) ||
                FindTupleResult(c, captures, site, findReturns(site.Function), incoming) is not {} tuple ||
                tuple.Patterns.Any(RecordPatterns.ContainsKey)) continue;
            var literals = new Dictionary<int, Field[]>();
            Field[] layout = null;
            foreach (var (id, elements) in tuple.Returns)
            {
                var fields = TupleFields(elements);
                if (fields == null || layout != null && !SameFieldLayout(fields, layout)) break;
                layout ??= fields;
                literals.Add(id, fields);
            }
            if (literals.Count != tuple.Returns.Length) continue;

            var bindings = new Dictionary<int, RecordPatternField[]>();
            foreach (int pattern in tuple.Patterns)
            {
                var fields = MatchRecordPattern(pattern, null, c, captures, names, declarations, incoming, tuple: layout);
                if (fields == null) break;
                bindings.Add(pattern, fields);
            }
            if (bindings.Count != tuple.Patterns.Length) continue;

            RecordResults.Add(symbol, layout);
            foreach (var (literal, fields) in literals) TupleLiterals.Add(literal, fields);
            foreach (var (pattern, fields) in bindings) PublishRecordPattern(pattern, fields, captures);
        }

        Field[] TupleFields(int[] elements)
        {
            var fields = new List<Field>();
            foreach (int id in elements)
            {
                var value = N(id);
                string storage = captures.OwnedArrayTupleElements.GetValueOrDefault(id) ?? (value.type == 0 ? null : get_type(value.type, c).kind switch
                {
                    TypeKind.Number => "!tsnet.number",
                    TypeKind.Boolean => "!tsnet.optional_boolean",
                    TypeKind.String => "!tsnet.optional_string",
                    _ => null,
                });
                if (storage == null) return null;
                int index = fields.Count;
                if (index == slotNames.Count)
                {
                    var bytes = Encoding.UTF8.GetBytes("Item" + (index + 1).ToString(CultureInfo.InvariantCulture));
                    int start = c.source.length();
                    c.source.append(bytes);
                    slotNames.Add(source_text(start, bytes.Length, c));
                }
                fields.Add(new(slotNames[index], id, storage));
            }
            return fields.ToArray();
        }
    }
}

internal sealed partial class MlirCapturePlan
{
    sealed record OwnedTupleColumn(int[] Producers, (int Pattern, int Symbol)[] Bindings);

    Dictionary<int, OwnedTupleColumn> FindOwnedTupleColumns(Compiler c, ILookup<int, int> names,
        ILookup<int, int> functionValues, ILookup<int, int> returns,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming)
    {
        var columns = new Dictionary<int, OwnedTupleColumn>();
        foreach (var site in MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming))
        {
            var expressions = MlirPlainClasses.RecordReturnExpressions(site.Function, c, this, returns, incoming);
            if (MlirPlainClasses.FindTupleResult(c, this, site, expressions, incoming) is not {} tuple) continue;
            int count = tuple.Returns[0].Elements.Length;
            var bindings = Enumerable.Range(0, count).Select(_ => new List<(int Pattern, int Symbol)>()).ToArray();
            if (!tuple.Patterns.All(MatchPattern)) continue;
            for (int index = 0; index < count; index++)
            {
                var producers = new int[tuple.Returns.Length];
                for (int result = 0; result < producers.Length; result++) producers[result] = tuple.Returns[result].Elements[index];
                var column = new OwnedTupleColumn(producers, bindings[index].ToArray());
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
        return columns;
    }
}
