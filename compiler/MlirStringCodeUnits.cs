using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, int> ByteCodeUnitCalls = [];

    static int ByteCodeUnitSource(Node call, Compiler c)
    {
        // A single spread over a proven typed byte array has the same code
        // units as the existing .apply(null, bytes) specialization. The
        // typed-array representation guarantees the ordinary byte iterator;
        // values whose iterator can be user-defined never reach this path.
        if (call is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } &&
            get_node(call.left, c) is { kind: NodeKind.Property, left: not 0, right: 0, third: 0,
                fourth: 0, children: 0 } directFromCharCode &&
            is_text(directFromCharCode.name, "fromCharCode", c) &&
            get_node(directFromCharCode.left, c) is { kind: NodeKind.BuiltinNamespace } directString &&
            is_text(get_token(directString.token, c).text, "String", c) &&
            get_node(call.children, c) is { kind: NodeKind.Spread, left: not 0, next: 0 } spread)
            return spread.left;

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
    void DeclareCodeUnitHelpers()
    {
        module.AppendLine("  func.func private @__tsnet_code_unit(f64) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_code_unit_pair(f64, f64) -> !tsnet.string");
        if (captures.ByteCodeUnitCalls.Count == 0) return;
        module.AppendLine($"  func.func private @__tsnet_byte_code_units({RawByteArray}) -> !tsnet.string");
        module.AppendLine($"  func.func private @__tsnet_byte_view_code_units({ByteViewStorage}) -> !tsnet.string");
    }

    static void BindCodeUnitHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_code_unit", new("Tsnet.Runtime", "", "Js", "MlirCodeUnit"));
        bindings.Add("__tsnet_code_unit_pair", new("Tsnet.Runtime", "", "Js", "MlirCodeUnitPair"));
        bindings.Add("__tsnet_byte_code_units", new("Tsnet.Runtime", "", "Js", "MlirByteCodeUnits"));
        bindings.Add("__tsnet_byte_view_code_units", new("Tsnet.Runtime", "", "Js", "MlirByteViewCodeUnits"));
    }

    sealed partial class Body
    {
        bool TryScalarCodeUnits(Node call, out Value result)
        {
            result = default;
            int receiver = MlirCapturePlan.MethodReceiver(call, "fromCharCode", C);
            if (!owner.NoDynamic || receiver == 0 ||
                N(receiver) is not { kind: NodeKind.BuiltinNamespace } builtin || owner.Op(builtin) != "String")
                return false;
            int first = call.children;
            int second = first == 0 ? 0 : N(first).next;
            if (first != 0 && N(first).kind == NodeKind.Spread ||
                second != 0 && (N(second).kind == NodeKind.Spread || N(second).next != 0))
                return false;
            result = first == 0 ? Text("") :
                second == 0 ? Call("__tsnet_code_unit", "!tsnet.string", ReadUnit(first)) :
                Call("__tsnet_code_unit_pair", "!tsnet.string", ReadUnit(first), ReadUnit(second));
            return true;

            Value ReadUnit(int id)
            {
                var node = N(id);
                var value = Expression(id);
                if (value.Missing || value.Type == "void") return Constant(double.NaN);
                if (value.Type != "f64" || value.Addition != null)
                    throw RejectTyped(node, "String.fromCharCode argument coercion requires the compatibility path");
                return NumericValue(value, node);
            }
        }

        Value ReadByteCodeUnits(int source, Node call)
        {
            while (N(source) is { kind: NodeKind.Assert, left: not 0 } assertion &&
                is_text(get_token(assertion.token, C).text, "as", C)) source = assertion.left;
            var bytes = Expression(source);
            return bytes.Type == ByteViewStorage
                ? Call("__tsnet_byte_view_code_units", "!tsnet.string", bytes)
                : Call("__tsnet_byte_code_units", "!tsnet.string", Expect(bytes, RawByteArray, call));
        }
    }
}
