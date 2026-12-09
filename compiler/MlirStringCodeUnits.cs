using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, int> ByteCodeUnitCalls = [];

    static int ByteCodeUnitSource(Node call, Compiler c)
    {
        int method = MethodReceiver(call, "apply", c);
        if (method == 0 || get_node(method, c) is not
            { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } fromCharCode ||
            !is_text(fromCharCode.name, "fromCharCode", c) ||
            get_node(fromCharCode.left, c) is not { kind: NodeKind.BuiltinNamespace } receiver ||
            !is_text(get_token(receiver.token, c).text, "String", c) || call.children == 0)
            return 0;
        var first = get_node(call.children, c);
        if (first.next == 0 ||
            first is not { kind: NodeKind.Null, left: 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            !IsExplicitUndefined(call.children, c)) return 0;
        return get_node(first.next, c) is { kind: not NodeKind.Spread, next: 0 } ? first.next : 0;
    }
}

internal sealed partial class MlirFrontend
{
    void DeclareByteCodeUnitHelpers()
    {
        if (captures.ByteCodeUnitCalls.Count == 0) return;
        module.AppendLine($"  func.func private @__tsnet_byte_code_units({RawByteArray}) -> !tsnet.string");
        module.AppendLine($"  func.func private @__tsnet_byte_view_code_units({ByteViewStorage}) -> !tsnet.string");
    }

    static void BindByteCodeUnitHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_byte_code_units", new("Tsnet.Runtime", "", "Js", "MlirByteCodeUnits"));
        bindings.Add("__tsnet_byte_view_code_units", new("Tsnet.Runtime", "", "Js", "MlirByteViewCodeUnits"));
    }

    sealed partial class Body
    {
        Value ReadByteCodeUnits(int source, Node call)
        {
            var bytes = Expression(source);
            return bytes.Type == ByteViewStorage
                ? Call("__tsnet_byte_view_code_units", "!tsnet.string", bytes)
                : Call("__tsnet_byte_code_units", "!tsnet.string", Expect(bytes, RawByteArray, call));
        }
    }
}
