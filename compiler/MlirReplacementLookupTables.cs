using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    HashSet<byte> ReplacementMatchKeys(int[] uses, Compiler c,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var keys = new HashSet<byte>();
        foreach (int use in uses)
        {
            int search = N(Parents.at(use)).children;
            int regex = RegExpConstructionOrigin(search, c, declarations, PlainClasses.Reads,
                PlainClasses.RecordLiterals, PlainClasses.RecordInitializers, ImmutableField);
            if (!RegExpConstructions.Contains(regex)) return null;
            var pattern = N(N(regex).children);
            var flags = N(pattern.next);
            if (pattern.kind != NodeKind.String ||
                pattern.next != 0 && (flags.kind != NodeKind.String ||
                    !FlagTextIsSupported(get_token(flags.token, c).text, c)) ||
                !AddMatchKeys(get_token(pattern.token, c).text, c, keys))
                return null;
        }
        return keys;

        bool ImmutableField(MlirPlainClasses.Field field) => !PlainClasses.Writes.ContainsValue(field) &&
            !PlainClasses.ComputedRecordWrites.Values.Any(fields => fields.Contains(field));
    }

    static bool FlagTextIsSupported(int text, Compiler c)
    {
        // Case folding and Unicode sets can add characters to a positive class.
        for (int i = 0; i < text_size(text, c); i++)
            if (text_byte(text, i, c) is not ((byte)'d' or (byte)'g' or (byte)'m' or (byte)'s' or (byte)'y'))
                return false;
        return true;
    }

    static bool AddMatchKeys(int text, Compiler c, HashSet<byte> keys)
    {
        int position = 0;
        int length = text_size(text, c);
        byte At(int offset = 0) => position + offset < length ? text_byte(text, position + offset, c) : (byte)0;
        static bool Literal(byte ch) => ch is >= 32 and < 127 &&
            ch is not ((byte)'\\' or (byte)'.' or (byte)'^' or (byte)'$' or (byte)'*' or (byte)'+' or
                (byte)'?' or (byte)'(' or (byte)')' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'|');

        // Each alternative consumes exactly one literal or member of a positive
        // class. Trailing lookaheads can only restrict which of these keys match.
        while (position < length)
        {
            byte ch = At();
            if (ch == '[')
            {
                int first = ++position;
                while (position < length && At() != ']')
                {
                    ch = At();
                    if (!Literal(ch) || ch == '-') return false;
                    keys.Add(ch);
                    position++;
                }
                if (position == first || position == length) return false;
            }
            else
            {
                if (!Literal(ch)) return false;
                keys.Add(ch);
            }
            position++;

            while (At() == '(' && At(1) == '?' && At(2) is (byte)'=' or (byte)'!')
            {
                position += 3;
                int depth = 1;
                bool inClass = false;
                while (position < length && depth != 0)
                {
                    ch = At();
                    position++;
                    if (ch == '\\') position++;
                    else if (inClass) inClass = ch != ']';
                    else if (ch == '[') inClass = true;
                    else if (ch == '(')
                    {
                        if (At() == '?' && At(1) is not ((byte)':' or (byte)'=' or (byte)'!')) return false;
                        depth++;
                    }
                    else if (ch == ')') depth--;
                }
                if (depth != 0) return false;
            }
            if (position == length) return true;
            if (At() != '|' || ++position == length) return false;
        }
        return false;
    }

    void PlanReplacementLookupTables(HashSet<int> moduleDeclarations, Dictionary<int, HashSet<byte>> replacementKeys,
        ILookup<int, int> names, int[] incoming, Compiler c)
    {
        if (replacementKeys.Count == 0) return;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        foreach (int declaration in moduleDeclarations)
        {
            var table = N(declaration);
            if (table is not { constant: true, left: not 0, right: 0, third: 0, fourth: 0 } ||
                !Declarations.TryGetValue(declaration, out var binding) || binding.IsVar ||
                N(table.left).kind != NodeKind.Object ||
                !Captured.Contains(table.symbol) || StaticBindings.ContainsKey(table.symbol) ||
                PlainClasses.Instances.ContainsKey(table.symbol) || PlainClasses.RecordLiterals.ContainsKey(table.left))
                continue;
            var fields = MlirPlainClasses.LiteralFields(table.left, c);
            if (fields == null || fields.Any(field => field.Storage != "!tsnet.string")) continue;

            byte FieldKey(MlirPlainClasses.Field field) =>
                text_size(field.Name, c) == 1 ? text_byte(field.Name, 0, c) : (byte)0;

            var reads = new Dictionary<int, MlirPlainClasses.Field[]>();
            foreach (int receiver in names[table.symbol])
            {
                int read = Parents.at(receiver);
                var index = N(read);
                if (incoming[receiver] != 1 || incoming[read] != 1 ||
                    index is not { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } ||
                    index.left != receiver || PlainClasses.Reads.ContainsKey(read) ||
                    !MlirPlainClasses.ReadOnlyUse(read, c, Parents) ||
                    N(index.right) is not { kind: NodeKind.Name } key ||
                    !replacementKeys.TryGetValue(key.symbol, out var keys)) break;
                var selected = fields.Where(field => keys.Contains(FieldKey(field))).ToArray();
                if (selected.Length != keys.Count) break;
                reads.Add(read, selected);
            }
            if (reads.Count == 0 || reads.Count != names[table.symbol].Count()) continue;
            PlainClasses.RecordLiterals.Add(table.left, fields);
            PlainClasses.Instances.Add(table.symbol, fields);
            foreach (var (read, selection) in reads) PlainClasses.PublishSelection(read, selection);
            Captured.Remove(table.symbol);
        }
    }
}
