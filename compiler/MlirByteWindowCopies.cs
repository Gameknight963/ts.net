using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly record struct ByteWindow(int Source, int Start, int End, int Subarray = 0);
    internal readonly record struct ByteSet(int Target, ByteWindow Window, int Offset);
    internal readonly Dictionary<int, ByteWindow> OwnedByteCopies = [];
    internal readonly Dictionary<int, ByteSet> OwnedByteSets = [];

    static ByteWindow? ByteWindowArgument(int id, Compiler c)
    {
        if (get_node(id, c) is not
            { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0 } call ||
            get_node(call.left, c) is not
            { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } member ||
            !is_text(member.name, "subarray", c)) return null;
        int start = call.children;
        int end = start == 0 ? 0 : get_node(start, c).next;
        if (!NumericByteBound(start, c) || !NumericByteBound(end, c) || end != 0 && get_node(end, c).next != 0)
            return null;
        return new(member.left, start, end, id);
    }

    static bool NumericByteBound(int id, Compiler c)
    {
        if (id == 0) return true;
        var bound = get_node(id, c);
        return bound.kind == NodeKind.Undefined ||
            bound.kind != NodeKind.Spread && bound.type != 0 && get_type(bound.type, c).kind == TypeKind.Number;
    }

    static bool ExactByteWindow(ByteWindow window, int[] incoming, Compiler c) =>
        window.Subarray == 0 || incoming[window.Subarray] == 1 && incoming[get_node(window.Subarray, c).left] == 1;

    bool TryFindByteSetUse(int value, int[] incoming, Compiler c, out int invocation, out ByteSet transfer)
    {
        // A source can be an argument itself, or the receiver of a subarray
        // call that is the argument. Activate this only for proven byte values.
        for (int id = Parents.at(value), depth = 0; id != 0 && depth < 3; id = Parents.at(id), depth++)
        {
            if (get_node(id, c) is not { kind: NodeKind.Call, left: not 0, children: not 0, right: 0, third: 0, fourth: 0 } call ||
                get_node(call.left, c) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } member ||
                !is_text(member.name, "set", c) || incoming[id] != 1 || incoming[call.left] != 1 ||
                Parents.at(id) == 0 || get_node(Parents.at(id), c) is not { kind: NodeKind.Expression } statement ||
                statement.left != id) continue;
            int offset = get_node(call.children, c).next;
            if (!NumericByteBound(offset, c) || offset != 0 && get_node(offset, c).next != 0) continue;
            var window = ByteWindowArgument(call.children, c) ?? new ByteWindow(call.children, 0, 0);
            if (member.left != value && window.Source != value || !ExactByteWindow(window, incoming, c)) continue;
            invocation = id;
            transfer = new(member.left, window, offset);
            return true;
        }
        invocation = 0;
        transfer = default;
        return false;
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value CopyByteWindow(MlirCapturePlan.ByteWindow copy, Node node)
        {
            var source = Expect(Expression(copy.Source), MlirCapturePlan.Uint8ArrayStorage, node);
            var start = Pack(OptionalNumberOperand(copy.Start, node));
            var end = Pack(OptionalNumberOperand(copy.End, node));
            return Call("__tsnet_copy_byte_window", MlirCapturePlan.Uint8ArrayStorage, source, start, end);
        }

        Value SetByteWindow(MlirCapturePlan.ByteSet transfer, Node node)
        {
            var target = Expect(Expression(transfer.Target), MlirCapturePlan.Uint8ArrayStorage, node);
            var window = transfer.Window;
            var source = Expect(Expression(window.Source), MlirCapturePlan.Uint8ArrayStorage, node);
            var start = Pack(OptionalNumberOperand(window.Start, node));
            var end = Pack(OptionalNumberOperand(window.End, node));
            var offset = Pack(OptionalNumberOperand(transfer.Offset, node));
            Effect("__tsnet_set_byte_window", target, source, start, end, offset);
            return new("", "void");
        }
    }
}
