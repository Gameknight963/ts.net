using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly Dictionary<int, Field[]> RecordListAtReads = [];

    static bool RecordListAtCall(Node call, Compiler c)
    {
        int argument;
        if (call.kind == NodeKind.OptionalChain)
        {
            if (call is not { left: not 0, children: not 0, right: 0, third: 0, fourth: 0, constant: false })
                return false;
            var member = get_node(call.children, c);
            if (member is not { kind: NodeKind.ChainProperty, constant: true, left: 0, right: 0,
                    third: 0, children: 0, next: not 0 } || !is_text(member.name, "at", c))
                return false;
            var invoke = get_node(member.next, c);
            if (invoke is not { kind: NodeKind.ChainCall, constant: false, next: 0, left: 0,
                    right: 0, third: 0, fourth: 0 }) return false;
            argument = invoke.children;
        }
        else
        {
            if (MlirCapturePlan.MethodReceiver(call, "at", c) == 0) return false;
            argument = call.children;
        }
        if (argument == 0) return true;
        var value = get_node(argument, c);
        return value.next == 0 && value.kind != NodeKind.Spread &&
            (MlirCapturePlan.IsExplicitUndefined(argument, c) ||
             value.type != 0 && get_type(value.type, c).kind == TypeKind.Number);
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value ReadRecordListAt(Node call, MlirPlainClasses.Field[] fields)
        {
            bool optional = call.kind == NodeKind.OptionalChain;
            int receiver = optional ? call.left : N(call.left).left;
            int argument = optional ? N(N(call.children).next).children : call.children;
            var list = Expression(receiver);
            string type = owner.PlainClassType(fields);
            if (!optional)
            {
                RequireRecordListReceiver(receiver, list, () => Text("at"));
                return ReadItem();
            }
            var present = Not(RecordsEqual(list, MissingRecord(list.Type)));
            return Merge(present, ReadItem, () => MissingRecord(type), call);

            Value ReadItem()
            {
                Value index;
                if (IntegerLiteralIndex(argument) is int literal)
                {
                    var offset = Integer(literal);
                    if (literal < 0)
                    {
                        var count = ClrListSize(list);
                        index = Instruction($"arith.addi {count.Name}, {offset.Name} : i32", "i32");
                    }
                    else index = offset;
                }
                else
                {
                    // Evaluate explicit arguments before taking the list length snapshot.
                    var offset = Pack(OptionalNumberOperand(argument, call));
                    index = Call("__tsnet_record_list_at_index", "i32", offset, ClrListSize(list));
                }
                return Instruction($"\"tsnet.clr_list_read\"({list.Name}, {index.Name}) {{null_on_missing = true}} : ({list.Type}, i32) -> {type}", type);
            }
        }

        int? IntegerLiteralIndex(int id)
        {
            if (id == 0) return 0;
            var node = N(id);
            bool negative = node is { kind: NodeKind.Unary, left: not 0 } && owner.Op(node) == "-";
            if (negative) node = N(node.left);
            if (node.kind != NodeKind.Number) return null;
            double value = number(get_token(node.token, C).text, C);
            if (negative) value = -value;
            return value >= int.MinValue && value <= int.MaxValue && value == Math.Truncate(value) ? (int)value : null;
        }
    }
}
