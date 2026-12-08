using Tsnet.Mlir;

namespace Tsnet.Compiler;

using static CompilerFunctions;

internal sealed partial class MlirFrontend
{
    void DeclareTypedStringMethods()
    {
        module.AppendLine("""
          func.func private @__tsnet_repeat_text(!tsnet.string, !tsnet.number) -> !tsnet.string
          func.func private @__tsnet_slice_text(!tsnet.string, !tsnet.number, !tsnet.number) -> !tsnet.string
          func.func private @__tsnet_read_char_code(!tsnet.string, !tsnet.number) -> f64
        """);
    }

    static void BindTypedStringMethods(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_repeat_text", new("Tsnet.Runtime", "", "Js", "MlirRepeatText"));
        bindings.Add("__tsnet_slice_text", new("Tsnet.Runtime", "", "Js", "MlirSliceText"));
        bindings.Add("__tsnet_read_char_code", new("Tsnet.Runtime", "", "Js", "MlirReadCharCode"));
    }

    sealed partial class Body
    {
        bool TryTypedStringMethod(Node call, out Value result)
        {
            result = default;
            if (!owner.NoDynamic || call.left == 0 || call.right != 0 || call.third != 0 || call.fourth != 0)
                return false;
            var target = N(call.left);
            if (target is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                N(target.left).type == 0 || get_type(N(target.left).type, C).kind != TypeKind.String) return false;
            string method = owner.Text(target.name);
            if (method is not ("repeat" or "slice" or "charCodeAt")) return false;

            var receiver = Convert(Expression(target.left), "!tsnet.string", target);
            if (receiver.Defined != null)
                receiver = Call("__tsnet_require_string", "!tsnet.string", receiver, Defined(receiver));

            int arity = method == "slice" ? 2 : 1;
            var arguments = new List<Value>(arity);
            Value Missing() => Pack(Constant(0) with { Defined = Boolean(false).Name });
            for (int id = call.children, position = 0; id != 0; id = N(id).next, position++)
            {
                var source = N(id);
                if (source.kind == NodeKind.Spread)
                    throw RejectTyped(source, "Spread string method arguments require the compatibility path");
                if (source.kind == NodeKind.Undefined)
                {
                    if (position < arity) arguments.Add(Missing());
                    continue;
                }
                var value = Expression(id);
                if (position >= arity) continue;
                if (value.Type != "f64" && !value.Missing)
                    throw RejectTyped(source, "String method arguments require numeric values");
                arguments.Add(Pack(Convert(value, "f64", source)));
            }
            while (arguments.Count < arity) arguments.Add(Missing());
            result = method switch
            {
                "repeat" => Call("__tsnet_repeat_text", "!tsnet.string", receiver, arguments[0]),
                "slice" => Call("__tsnet_slice_text", "!tsnet.string", receiver, arguments[0], arguments[1]),
                _ => Call("__tsnet_read_char_code", "f64", receiver, arguments[0])
            };
            return true;
        }
    }
}
