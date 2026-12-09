using System.Globalization;
using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly Dictionary<int, Field[]> TupleLiterals = [];

    void SelectTupleResults(Compiler c, MlirCapturePlan captures, RootCallSites[] sites,
        Func<Node, int[]> findReturns, ILookup<int, int> names,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming)
    {
        var slotNames = new List<int>();
        Node N(int id) => get_node(id, c);
        bool ArrayType(Node node) => node.type != 0 && get_type(node.type, c).kind == TypeKind.Array;

        foreach (var (function, calls, _) in sites)
        {
            int symbol = function.symbol;
            // Inferred unions of tuples can arrive as Any. The literals and
            // their consumers establish the physical layout in either case.
            if (function.type == 0 || get_type(function.type, c).kind is not (TypeKind.Array or TypeKind.Any) ||
                RecordResults.ContainsKey(symbol) || ListResults.ContainsKey(symbol) ||
                captures.OwnedArrayReturns.ContainsKey(symbol) || calls.Length == 0) continue;
            // No call may observe the result as a JavaScript array. An array
            // iterator override also prevents the typed module from being emitted.
            var patterns = new List<int>(calls.Length);
            foreach (int call in calls)
            {
                int parent = captures.Parents.at(call);
                if (incoming[call] != 1 || parent == 0 || RecordPatterns.ContainsKey(parent) ||
                    !CanDestructureRecord(parent, call, N(parent), c, captures, objectPattern: false)) break;
                patterns.Add(parent);
            }
            if (patterns.Count != calls.Length) continue;

            var returns = findReturns(function);
            if (returns.Length == 0) continue;
            var literals = new Dictionary<int, Field[]>();
            Field[] layout = null;
            foreach (int id in returns)
            {
                var node = N(id);
                if (incoming[id] != 1) break;
                if (node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    ArrayType(node) && is_text(get_token(node.token, c).text, "as", c) && incoming[node.left] == 1)
                    node = N(node.left);
                if (node is not { kind: NodeKind.Array, children: not 0, left: 0, right: 0, third: 0, fourth: 0 }) break;
                var fields = TupleFields(node.children);
                if (fields == null || layout != null && !SameFieldLayout(fields, layout)) break;
                layout ??= fields;
                literals.Add(id, fields);
            }
            if (literals.Count != returns.Length) continue;

            var bindings = new Dictionary<int, RecordPatternField[]>();
            foreach (int pattern in patterns)
            {
                var fields = MatchRecordPattern(pattern, null, c, captures, names, declarations, incoming, tuple: layout);
                if (fields == null) break;
                bindings.Add(pattern, fields);
            }
            if (bindings.Count != patterns.Count) continue;

            RecordResults.Add(symbol, layout);
            foreach (var (literal, fields) in literals) TupleLiterals.Add(literal, fields);
            foreach (var (pattern, fields) in bindings) PublishRecordPattern(pattern, fields, captures);
        }

        Field[] TupleFields(int first)
        {
            var fields = new List<Field>();
            foreach (int id in CallbackNodes(c, first))
            {
                var value = N(id);
                if (incoming[id] != 1 || value.type == 0 || value.kind is NodeKind.Spread or NodeKind.Undefined)
                    return null;
                string storage = get_type(value.type, c).kind switch
                {
                    TypeKind.Number => "!tsnet.number",
                    TypeKind.Boolean => "!tsnet.optional_boolean",
                    TypeKind.String => "!tsnet.optional_string",
                    _ => null,
                };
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
