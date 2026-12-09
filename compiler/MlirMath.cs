namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool TryTypedMathCall(Node call, out Value result)
        {
            result = default;
            if (!owner.NoDynamic || call.left == 0 || call.right != 0 || call.third != 0 || call.fourth != 0 ||
                N(call.left) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } target ||
                N(target.left) is not { kind: NodeKind.BuiltinNamespace } receiver || owner.Op(receiver) != "Math")
                return false;
            string name = owner.Text(target.name);
            if (name is "ceil" or "floor" or "log" && call.children != 0 && N(call.children).next == 0)
            {
                result = Call("__tsnet_math_" + name, "f64", Argument(call.children));
                return true;
            }
            if (name is not ("min" or "max")) return false;

            // Uses that can alter the builtin are rejected by typed-code validation.
            if (call.children == 0)
            {
                result = Constant(name == "min" ? double.PositiveInfinity : double.NegativeInfinity);
                return true;
            }
            string helper = name == "min" ? "__tsnet_math_min" : "__tsnet_math_max";
            result = Argument(call.children);
            for (int id = N(call.children).next; id != 0; id = N(id).next)
                result = Call(helper, "f64", result, Argument(id));
            return true;

            Value Argument(int id)
            {
                var node = N(id);
                if (node.kind == NodeKind.Undefined)
                {
                    if (node.left != 0) Expression(node.left);
                    return Constant(double.NaN);
                }
                if (node.kind == NodeKind.Spread)
                    throw RejectTyped(node, "Spread Math arguments require the compatibility path");
                var value = Expression(id);
                if (value.Type == "void") return Constant(double.NaN);
                if (value.Type != "f64")
                    throw RejectTyped(node, "Math argument coercion requires the compatibility path");
                return NumericValue(value, node);
            }
        }
    }
}
