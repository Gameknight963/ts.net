using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    static bool GuardedStringKeys(int lookupKey, Field[] fields, HashSet<int> keys, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int reference = StringName(lookupKey);
        int owner = RecordLookupOwner(lookupKey, c, captures);
        if (reference == 0 || owner == 0 || LocalConstInitializer(reference, c, captures, declarations, incoming) == 0)
            return false;
        var ownKeys = fields.Select(field => field.Name).ToHashSet();
        var tests = new Dictionary<int, int[]>();
        return captures.ReadsHaveValue(0, false, [lookupKey], [], c, incoming, parameterBody: N(owner).left,
            presenceOnTrue: id => ImpliesMembership(id, true, 24) ? true :
                ImpliesMembership(id, false, 24) ? false : null) && keys.Count != 0;

        bool ImpliesMembership(int id, bool whenTrue, int budget)
        {
            if (id == 0 || budget == 0 || incoming[id] != 1) return false;
            var node = N(id);
            if (node is { kind: NodeKind.Unary, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(node.token, c).text, "!", c))
                return ImpliesMembership(node.left, !whenTrue, budget - 1);
            if (node is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 })
            {
                int op = get_token(node.token, c).text;
                bool and = is_text(op, "&&", c);
                if (and || is_text(op, "||", c))
                    return and == whenTrue
                        ? ImpliesMembership(node.left, whenTrue, budget - 1) || ImpliesMembership(node.right, whenTrue, budget - 1)
                        : ImpliesMembership(node.left, whenTrue, budget - 1) && ImpliesMembership(node.right, whenTrue, budget - 1);
            }
            if (!whenTrue) return false;
            int call = node.kind == NodeKind.Name
                ? LocalConstInitializer(id, c, captures, declarations, incoming) : id;
            if (call == 0) return false;
            if (!tests.TryGetValue(call, out var members))
                tests.Add(call, members = MembershipKeys(call));
            if (members == null) return false;
            keys.UnionWith(members);
            return true;
        }

        int[] MembershipKeys(int id)
        {
            if (IncludesReceiver(id, out int argument) is not int receiver || N(argument).next != 0)
                return null;
            int key = StringName(argument);
            if (key == 0 || N(key).symbol != N(reference).symbol ||
                LocalConstInitializer(key, c, captures, declarations, incoming) == 0 ||
                N(receiver) is not { kind: NodeKind.Name } array || declarations[array.symbol].Count() != 1 ||
                captures.TypedArrayBindings.GetValueOrDefault(array.symbol) != MlirCapturePlan.StringArrayStorage)
                return null;
            var (_, binding) = declarations[array.symbol].Single();
            if (binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0 }
                || binding.IsParameter || binding.IsVar) return null;
            int literal = binding.Source.left;
            if (captures.OwnedArrayAssertions.Contains(literal)) literal = N(literal).left;
            if (!captures.StringArrayLiterals.Contains(literal) ||
                N(literal) is not { kind: NodeKind.Array, children: not 0 } value) return null;
            var members = new HashSet<int>();
            for (int element = value.children; element != 0; element = N(element).next)
            {
                var item = N(element);
                if (item.kind != NodeKind.String || !ownKeys.Contains(get_token(item.token, c).text)) return null;
                members.Add(get_token(item.token, c).text);
            }

            // The same array must keep the original keys. Even a const array can be mutated.
            foreach (int read in names[array.symbol])
            {
                int property = captures.Parents.at(read);
                int operation = property == 0 ? 0 : captures.Parents.at(property);
                if (IncludesReceiver(operation, out _) != read) return null;
            }
            return members.ToArray();
        }

        int? IncludesReceiver(int id, out int argument)
        {
            argument = 0;
            if (id == 0 || incoming[id] != 1 || N(id) is not
                { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0, children: not 0 } call ||
                incoming[call.left] != 1 || N(call.left) is not
                { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } property ||
                incoming[property.left] != 1 || !is_text(property.name, "includes", c)) return null;
            argument = call.children;
            return property.left;
        }

        int StringName(int id)
        {
            if (incoming[id] != 1) return 0;
            var node = N(id);
            if (node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } &&
                is_text(get_token(node.token, c).text, "as", c) &&
                get_type(node.type, c).kind is TypeKind.Any or TypeKind.String)
            {
                id = node.left;
                node = N(id);
            }
            return incoming[id] == 1 && node is { kind: NodeKind.Name, type: not 0 } &&
                get_type(node.type, c).kind == TypeKind.String ? id : 0;
        }
    }
}
