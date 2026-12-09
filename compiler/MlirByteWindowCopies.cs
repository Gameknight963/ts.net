using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly record struct ByteWindow(int Source, int Start, int End, int Subarray = 0);
    internal readonly record struct ByteSet(int Target, ByteWindow Window, int Offset);
    internal readonly Dictionary<int, ByteWindow> OwnedByteCopies = [];
    internal readonly Dictionary<int, ByteWindow> OwnedByteViews = [];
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
    const string ByteViewStorage = MlirCapturePlan.ByteViewStorage;
    const string RawByteArray = MlirCapturePlan.Uint8ArrayStorage;

    void DeclareByteViewHelpers()
    {
        if (captures.OwnedByteViews.Count == 0) return;
        module.AppendLine($"  func.func private @__tsnet_whole_byte_view({RawByteArray}) -> {ByteViewStorage}");
        module.AppendLine($"  func.func private @__tsnet_subarray_byte_view({ByteViewStorage}, !tsnet.number, !tsnet.number) -> {ByteViewStorage}");
        module.AppendLine($"  func.func private @__tsnet_byte_view_length({ByteViewStorage}) -> f64");
        module.AppendLine($"  func.func private @__tsnet_read_byte_view({ByteViewStorage}, f64) -> !tsnet.number");
        module.AppendLine($"  func.func private @__tsnet_write_byte_view({ByteViewStorage}, f64, f64)");
        module.AppendLine($"  func.func private @__tsnet_copy_byte_view({ByteViewStorage}, !tsnet.number, !tsnet.number) -> {RawByteArray}");
        module.AppendLine($"  func.func private @__tsnet_set_byte_view({ByteViewStorage}, {ByteViewStorage}, !tsnet.number, !tsnet.number, !tsnet.number)");
    }

    static void BindByteViewHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_whole_byte_view", new("Tsnet.Runtime", "", "Js", "MlirWholeByteView"));
        bindings.Add("__tsnet_subarray_byte_view", new("Tsnet.Runtime", "", "Js", "MlirSubarrayByteView"));
        bindings.Add("__tsnet_byte_view_length", new("Tsnet.Runtime", "", "Js", "MlirByteViewLength"));
        bindings.Add("__tsnet_read_byte_view", new("Tsnet.Runtime", "", "Js", "MlirReadByteView"));
        bindings.Add("__tsnet_write_byte_view", new("Tsnet.Runtime", "", "Js", "MlirWriteByteView"));
        bindings.Add("__tsnet_copy_byte_view", new("Tsnet.Runtime", "", "Js", "MlirCopyByteView"));
        bindings.Add("__tsnet_set_byte_view", new("Tsnet.Runtime", "", "Js", "MlirSetByteView"));
    }

    sealed partial class Body
    {
        Value ByteView(Value array, Node node) => array.Type == ByteViewStorage ? array :
            Call("__tsnet_whole_byte_view", ByteViewStorage, Expect(array, RawByteArray, node));

        Value CreateByteView(MlirCapturePlan.ByteWindow window, Node node)
        {
            var source = ByteView(Expression(window.Source), node);
            var start = Pack(OptionalNumberOperand(window.Start, node));
            var end = Pack(OptionalNumberOperand(window.End, node));
            return Call("__tsnet_subarray_byte_view", ByteViewStorage, source, start, end);
        }

        Value CopyByteWindow(MlirCapturePlan.ByteWindow copy, Node node)
        {
            var source = Expression(copy.Source);
            var start = Pack(OptionalNumberOperand(copy.Start, node));
            var end = Pack(OptionalNumberOperand(copy.End, node));
            return source.Type == ByteViewStorage ? Call("__tsnet_copy_byte_view", RawByteArray, source, start, end) :
                Call("__tsnet_copy_byte_window", RawByteArray, Expect(source, RawByteArray, node), start, end);
        }

        Value SetByteWindow(MlirCapturePlan.ByteSet transfer, Node node)
        {
            var target = Expression(transfer.Target);
            var window = transfer.Window;
            var source = Expression(window.Source);
            var start = Pack(OptionalNumberOperand(window.Start, node));
            var end = Pack(OptionalNumberOperand(window.End, node));
            var offset = Pack(OptionalNumberOperand(transfer.Offset, node));
            if (target.Type == ByteViewStorage || source.Type == ByteViewStorage)
                Effect("__tsnet_set_byte_view", ByteView(target, node), ByteView(source, node), start, end, offset);
            else Effect("__tsnet_set_byte_window", Expect(target, RawByteArray, node), Expect(source, RawByteArray, node), start, end, offset);
            return new("", "void");
        }
    }
}
