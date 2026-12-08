using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly record struct ByteWindow(int Source, int Start, int End);
    internal readonly Dictionary<int, ByteWindow> OwnedByteCopies = [];

    static ByteWindow? ByteWindowArgument(Node construct, Compiler c)
    {
        if (construct.children == 0 || get_node(construct.children, c) is not
            { kind: NodeKind.Call, left: not 0, next: 0, right: 0, third: 0, fourth: 0 } call ||
            get_node(call.left, c) is not
            { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } member ||
            !is_text(member.name, "subarray", c)) return null;
        int start = call.children;
        int end = start == 0 ? 0 : get_node(start, c).next;
        if (!NumericBound(start) || !NumericBound(end) || end != 0 && get_node(end, c).next != 0)
            return null;
        return new(member.left, start, end);

        bool NumericBound(int id)
        {
            if (id == 0) return true;
            var bound = get_node(id, c);
            return bound.kind == NodeKind.Undefined ||
                bound.kind != NodeKind.Spread && bound.type != 0 && get_type(bound.type, c).kind == TypeKind.Number;
        }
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
    }
}
