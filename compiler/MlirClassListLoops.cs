using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        (int Symbol, int Counter, Value Array, Value Count)? classListLoop;

        bool IsBoundedClassIndex(int id)
        {
            if (classListLoop is not { } loop) return false;
            while (owner.captures.PlainClasses.RecordAssertions.Contains(id)) id = N(id).left;
            var index = N(id);
            return index.kind == NodeKind.Index && index.left != 0 && index.right != 0 &&
                N(index.left) is { kind: NodeKind.Name } receiver && receiver.symbol == loop.Symbol &&
                N(index.right) is { kind: NodeKind.Name } key && key.symbol == loop.Counter;
        }

        bool TryTypedClassListLoop(int id, Node loop)
        {
            var classes = owner.captures.PlainClasses;
            if (classListLoop != null || protectedScope != null || loop.kind != NodeKind.For ||
                loop.right == 0 || loop.fourth == 0 || owner.captures.Scopes.ContainsKey(id) ||
                owner.captures.Scopes.ContainsKey(loop.fourth) ||
                function is { right: not 0 } or { internal_continuation: true }) return false;
            var condition = N(loop.right);
            if (condition.kind != NodeKind.Binary || condition.right == 0 ||
                !classes.ListLengths.Contains(condition.right)) return false;
            var length = N(condition.right);
            var source = N(length.left);
            if (source.kind != NodeKind.Name || !classes.Lists.ContainsKey(source.symbol) ||
                owner.FixedRecordLength(source.symbol) != 0) return false;

            bool LocalNumber(int symbol) => slots.TryGetValue(symbol, out var slot) &&
                !Captured(symbol) && owner.StorageType(slot) == "f64";
            int counter = CountedLoopCounter(id, C, owner.captures.Parents, LocalNumber, _ => false, allowLength: true);
            if (counter == 0) return false;
            var binding = N(il_loop_binding(id, C));
            if (binding.constant || IsVar(binding) ||
                BitConverter.DoubleToInt64Bits(number(get_token(N(binding.left).token, C).text, C)) != 0)
                return false;

            // A bound read can be moved to loop entry only when all of the
            // body's effects are known and none can change the collection.
            var pending = new Stack<int>();
            var visited = new HashSet<int>();
            pending.Push(loop.fourth);
            bool indexed = false;
            while (pending.TryPop(out int child))
            {
                if (child == 0 || !visited.Add(child)) continue;
                var node = N(child);
                if (node.kind is not (NodeKind.Block or NodeKind.Expression or NodeKind.Assign or
                    NodeKind.Binary or NodeKind.Unary or NodeKind.Conditional or NodeKind.Property or
                    NodeKind.Index or NodeKind.Name or NodeKind.Number or NodeKind.String or NodeKind.Boolean) &&
                    !(node.kind == NodeKind.Assert && (classes.RecordAssertions.Contains(child) || IsScalarFieldAssertion(node))) &&
                    !(node.kind == NodeKind.Call && classes.FieldGetters.Contains(classes.Calls.GetValueOrDefault(child))))
                    return false;
                if (node.kind == NodeKind.Assign && !classes.Writes.ContainsKey(child) &&
                    (node.left == 0 || N(node.left).kind != NodeKind.Name || !LocalNumber(N(node.left).symbol)))
                    return false;
                if (node.kind == NodeKind.Property && !classes.Reads.ContainsKey(child) &&
                    !classes.Writes.ContainsKey(owner.captures.Parents.at(child)) && !classes.ListLengths.Contains(child) &&
                    !classes.FieldGetters.Contains(classes.Calls.GetValueOrDefault(owner.captures.Parents.at(child))) &&
                    !(node.left != 0 && N(node.left).type != 0 && is_text(node.name, text_length, C) &&
                      get_type(N(node.left).type, C).kind == TypeKind.String && node.fourth == 0))
                    return false;
                if (node.kind == NodeKind.Index && !(classes.Reads.ContainsKey(child) && MlirPlainClasses.RecordReadName(node, C) != 0))
                {
                    if (!classes.ListReads.ContainsKey(child)) return false;
                    indexed |= N(node.left) is { kind: NodeKind.Name } receiver && receiver.symbol == source.symbol &&
                        N(node.right) is { kind: NodeKind.Name } key && key.symbol == counter;
                }
                pending.Push(node.left);
                pending.Push(node.right);
                pending.Push(node.third);
                pending.Push(node.fourth);
                for (int item = node.children; item != 0; item = N(item).next) pending.Push(item);
            }
            if (!indexed) return false;

            var array = Expression(length.left);
            RequireRecordListReceiver(length.left, array, () => Literal(length.name));
            var count = ClrListSize(array);
            var before = new HashSet<int>(initialized);
            classListLoop = (source.symbol, counter, array, count);
            string done = Label();
            try { EmitIntegerLoop(loop, counter, count, Label(), Label(), Label(), done, before); }
            finally { classListLoop = null; }
            Mark(done);
            initialized = before;
            return true;

            bool IsScalarFieldAssertion(Node assertion) =>
                assertion is { type: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                owner.Op(assertion) == "as" &&
                classes.Reads.TryGetValue(assertion.left, out var field) &&
                field.Storage is "f64" or "i1" or "!tsnet.string" or "!tsnet.number" or "!tsnet.optional_boolean" or "!tsnet.optional_string" &&
                Abi(field.Storage) == owner.AbiType(assertion);
        }
    }
}
