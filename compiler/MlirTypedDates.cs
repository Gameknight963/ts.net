using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    void DeclareTypedDateHelpers()
    {
        module.AppendLine("  func.func private @__tsnet_date_now() -> f64");
        module.AppendLine("  func.func private @__tsnet_clip_date(f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_parse_date(!tsnet.string) -> f64");
    }

    static void BindTypedDateHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_date_now", new("Tsnet.Runtime", "", "Js", "MlirDateNow"));
        bindings.Add("__tsnet_clip_date", new("Tsnet.Runtime", "", "Js", "MlirClipDate"));
        bindings.Add("__tsnet_parse_date", new("Tsnet.Runtime", "", "Js", "MlirParseDate"));
    }

    sealed partial class Body
    {
        bool IsDateBuiltin(int id) => N(id) is { kind: NodeKind.BuiltinNamespace } builtin &&
            owner.Op(builtin) == "Date";

        bool ImmediateDate(Node node) =>
            node is { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0 } &&
            IsDateBuiltin(node.left) && (node.children == 0 ||
                N(node.children) is { kind: not NodeKind.Spread, next: 0 });

        bool IsDateNowCall(Node call, Node target) =>
            call is { right: 0, third: 0, fourth: 0, children: 0 } &&
            target is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            owner.Text(target.name) == "now" && IsDateBuiltin(target.left);

        Value DateTimestamp(Node node)
        {
            if (node.children == 0) return Call("__tsnet_date_now", "f64");
            if (MlirCapturePlan.IsExplicitUndefined(node.children, C)) return Constant(double.NaN);
            var input = Expression(node.children);
            if (input.Type == "f64") return Call("__tsnet_clip_date", "f64", NumericValue(input, node));
            if (input.Type == "!tsnet.string")
                return input.Defined == null ? Parsed() :
                    Merge(Defined(input), Parsed, () => Constant(double.NaN), node);
            throw RejectTyped(node, "A numeric Date conversion requires a typed number or string");

            Value Parsed() => Call("__tsnet_parse_date", "f64", input with { Defined = null });
        }
    }
}
