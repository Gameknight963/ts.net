using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly record struct ByteWindow(int Source, int Start, int End, int Subarray = 0);
    internal readonly record struct ByteSet(int Target, ByteWindow Window, int Offset, int LengthGuard = 0);
    internal readonly Dictionary<int, ByteWindow> OwnedByteCopies = [];
    internal readonly record struct ArrayView(ByteWindow Window, string Storage);
    internal readonly Dictionary<int, ArrayView> OwnedArrayViews = [];
    internal readonly Dictionary<int, ByteSet> OwnedByteSets = [];

    void ValidateGuardedByteSets(Compiler c)
    {
        foreach (var transfer in OwnedByteSets.Values)
        {
            if (transfer.LengthGuard == 0) continue;
            int source = get_node(transfer.Window.Source, c).symbol;
            if (!IsStringOrByteViewParameter(source) ||
                byteLengthSources.GetValueOrDefault(transfer.LengthGuard) != source)
                throw new MlirTypedRejectionException("Dynamic code is disabled. A guarded byte copy needs a proven byte-view source.");
        }
    }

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
                !DiscardsByteSetResult(id, incoming, c)) continue;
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

    bool DiscardsByteSetResult(int id, int[] incoming, Compiler c)
    {
        // A comma expression always discards its left operand. Its right
        // operand supplies the result unless the enclosing expression discards it.
        for (int parent = Parents.at(id); parent != 0; parent = Parents.at(id))
        {
            var use = get_node(parent, c);
            if (use.kind == NodeKind.Expression) return use.left == id;
            if (incoming[parent] != 1 || !PlainSequence(use)) return false;
            if (use.left == id) return true;
            if (use.right != id) return false;
            id = parent;
        }
        return false;
    }
}

internal sealed partial class MlirFrontend
{
    const string ByteViewStorage = MlirCapturePlan.ByteViewStorage;
    const string Uint16ViewStorage = MlirCapturePlan.Uint16ViewStorage;
    const string RawByteArray = MlirCapturePlan.Uint8ArrayStorage;
    const string RawUint16Array = MlirCapturePlan.Uint16ArrayStorage;

    static string ViewFamily(string storage) => storage == ByteViewStorage ? "byte" : "uint16";

    void DeclareByteViewHelpers()
    {
        var storages = captures.OwnedArrayViews.Values.Select(view => view.Storage)
            .Concat(captures.TypedArrayBindings.Values.Where(MlirCapturePlan.ArrayViewStorage))
            .Concat(captures.OwnedArrayRecordFields.Values.Where(MlirCapturePlan.ArrayViewStorage))
            .Concat(captures.OwnedArrayTupleElements.Values.Where(MlirCapturePlan.ArrayViewStorage))
            .Concat(captures.GuardedOwnedArrayInitializers.Values.Where(MlirCapturePlan.ArrayViewStorage))
            .Concat(captures.PayloadArrayViewStorage.Values);
        if (captures.ByteRecordCreations.Count != 0 || captures.ByteRecordReads.Count != 0)
            storages = storages.Append(ByteViewStorage);
        if (captures.StringOrByteViewInitializers.Count != 0) storages = storages.Append(ByteViewStorage);
        foreach (string storage in storages.Distinct())
        {
            string family = ViewFamily(storage);
            string raw = storage == ByteViewStorage ? RawByteArray : RawUint16Array;
            module.AppendLine($"  func.func private @__tsnet_whole_{family}_view({raw}) -> {storage}");
            module.AppendLine($"  func.func private @__tsnet_optional_{family}_view({raw}) -> {storage}");
            module.AppendLine($"  func.func private @__tsnet_{family}_view_present({storage}) -> i1");
            module.AppendLine($"  func.func private @__tsnet_subarray_{family}_view({storage}, !tsnet.number, !tsnet.number) -> {storage}");
            module.AppendLine($"  func.func private @__tsnet_{family}_view_length({storage}) -> f64");
            module.AppendLine($"  func.func private @__tsnet_read_{family}_view({storage}, f64) -> !tsnet.number");
            module.AppendLine($"  func.func private @__tsnet_write_{family}_view({storage}, f64, f64)");
            if (storage == ByteViewStorage)
            {
                module.AppendLine($"  func.func private @__tsnet_read_byte_view_bits({storage}, f64) -> i32");
                module.AppendLine($"  func.func private @__tsnet_read_byte_view_bits_at({storage}, i32) -> i32");
                module.AppendLine($"  func.func private @__tsnet_byte_view_prefix({storage}, f64, f64, f64) -> i32");
                module.AppendLine($"  func.func private @__tsnet_copy_byte_view({storage}, !tsnet.number, !tsnet.number) -> {raw}");
                module.AppendLine($"  func.func private @__tsnet_set_byte_view({storage}, {storage}, !tsnet.number, !tsnet.number, !tsnet.number)");
            }
            else module.AppendLine($"  func.func private @__tsnet_uint16_view_to_bytes({storage}) -> {RawByteArray}");
        }
    }

    static void BindByteViewHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_whole_byte_view", new("Tsnet.Runtime", "", "Js", "MlirWholeByteView"));
        bindings.Add("__tsnet_optional_byte_view", new("Tsnet.Runtime", "", "Js", "MlirOptionalByteView"));
        bindings.Add("__tsnet_byte_view_present", new("Tsnet.Runtime", "", "Js", "MlirByteViewPresent"));
        bindings.Add("__tsnet_subarray_byte_view", new("Tsnet.Runtime", "", "Js", "MlirSubarrayByteView"));
        bindings.Add("__tsnet_byte_view_length", new("Tsnet.Runtime", "", "Js", "MlirByteViewLength"));
        bindings.Add("__tsnet_read_byte_view", new("Tsnet.Runtime", "", "Js", "MlirReadByteView"));
        bindings.Add("__tsnet_read_byte_view_bits", new("Tsnet.Runtime", "", "Js", "MlirReadByteViewBits"));
        bindings.Add("__tsnet_read_byte_view_bits_at", new("Tsnet.Runtime", "", "Js", "MlirReadByteViewBitsAt"));
        bindings.Add("__tsnet_byte_view_prefix", new("Tsnet.Runtime", "", "Js", "MlirByteViewPrefix"));
        bindings.Add("__tsnet_write_byte_view", new("Tsnet.Runtime", "", "Js", "MlirWriteByteView"));
        bindings.Add("__tsnet_copy_byte_view", new("Tsnet.Runtime", "", "Js", "MlirCopyByteView"));
        bindings.Add("__tsnet_set_byte_view", new("Tsnet.Runtime", "", "Js", "MlirSetByteView"));
        bindings.Add("__tsnet_whole_uint16_view", new("Tsnet.Runtime", "", "Js", "MlirWholeUint16View"));
        bindings.Add("__tsnet_optional_uint16_view", new("Tsnet.Runtime", "", "Js", "MlirOptionalUint16View"));
        bindings.Add("__tsnet_uint16_view_present", new("Tsnet.Runtime", "", "Js", "MlirUint16ViewPresent"));
        bindings.Add("__tsnet_subarray_uint16_view", new("Tsnet.Runtime", "", "Js", "MlirSubarrayUint16View"));
        bindings.Add("__tsnet_uint16_view_length", new("Tsnet.Runtime", "", "Js", "MlirUint16ViewLength"));
        bindings.Add("__tsnet_read_uint16_view", new("Tsnet.Runtime", "", "Js", "MlirReadUint16View"));
        bindings.Add("__tsnet_write_uint16_view", new("Tsnet.Runtime", "", "Js", "MlirWriteUint16View"));
        bindings.Add("__tsnet_uint16_view_to_bytes", new("Tsnet.Runtime", "", "Js", "MlirUint16ViewToBytes"));
    }

    sealed partial class Body
    {
        Value AsArrayView(Value array, string storage, Node node)
        {
            if (array.Type == storage) return array;
            string raw = storage == ByteViewStorage ? RawByteArray : RawUint16Array;
            return Call($"__tsnet_whole_{ViewFamily(storage)}_view", storage, Expect(array, raw, node));
        }

        Value AsOptionalArrayView(Value array, string storage, Node node) => array.Type == storage ? array :
            Call($"__tsnet_optional_{ViewFamily(storage)}_view", storage,
                Expect(array, MlirCapturePlan.ArrayStorageForView(storage), node));

        Value CreateArrayView(MlirCapturePlan.ArrayView view, Node node)
        {
            var source = AsArrayView(Expression(view.Window.Source), view.Storage, node);
            var start = Pack(OptionalNumberOperand(view.Window.Start, node));
            var end = Pack(OptionalNumberOperand(view.Window.End, node));
            return Call($"__tsnet_subarray_{ViewFamily(view.Storage)}_view", view.Storage, source, start, end);
        }

        Value GuardedOwnedArrayInitializer(Node node, string storage)
        {
            var condition = Condition(node.left);
            var beforeArray = initialized;
            initialized = new(beforeArray);
            try { return Merge(condition, () => Expression(node.right), () => MissingOwnedArray(storage), node); }
            finally { initialized = beforeArray; }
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
            if (transfer.LengthGuard != 0)
            {
                if (source.Type != StringOrByteViewStorage)
                    throw RejectTyped(node, "The guarded byte copy needs a typed view source");
                source = Call("__tsnet_text_or_bytes_as_view", ByteViewStorage, source);
            }
            var start = Pack(OptionalNumberOperand(window.Start, node));
            var end = Pack(OptionalNumberOperand(window.End, node));
            var offset = Pack(OptionalNumberOperand(transfer.Offset, node));
            if (target.Type == ByteViewStorage || source.Type == ByteViewStorage)
                Effect("__tsnet_set_byte_view", AsArrayView(target, ByteViewStorage, node), AsArrayView(source, ByteViewStorage, node), start, end, offset);
            else Effect("__tsnet_set_byte_window", Expect(target, RawByteArray, node), Expect(source, RawByteArray, node), start, end, offset);
            return new("", "void");
        }
    }
}
