namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool TryTypedNumberBuiltin(Node call, out Value result)
        {
            result = default;
            if (!owner.NoDynamic || call.left == 0 || call.right != 0 || call.third != 0 || call.fourth != 0 ||
                N(call.left) is not { kind: NodeKind.BuiltinNamespace } target ||
                owner.Op(target) is not ("Number" or "isNaN" or "isFinite"))
                return false;

            string name = owner.Op(target);
            int first = call.children;
            Value number;
            if (first == 0)
                number = Constant(name == "Number" ? 0 : double.NaN);
            else
            {
                var argument = N(first);
                if (argument.kind == NodeKind.Spread)
                    throw RejectTyped(argument, "Spread arguments require the compatibility path");
                var value = argument.kind switch {
                    NodeKind.Null => Constant(0),
                    NodeKind.Undefined when argument.left == 0 => Constant(double.NaN),
                    NodeKind.Undefined => Expression(argument.left) with { Missing = true },
                    _ => Expression(first)
                };
                EvaluateIgnoredArguments(argument.next);
                number = value switch {
                    { Missing: true } or { Type: "void" } => Constant(double.NaN),
                    { Type: "f64", Addition: null } => NumericValue(value, argument),
                    { Type: "i1" } => NumericValue(BooleanNumber(value), argument),
                    { Type: "!tsnet.string" } => Call("__tsnet_parse_number", "f64", Pack(value)),
                    _ => throw RejectTyped(argument, "Number conversion requires a typed primitive argument")
                };
            }
            if (name == "Number")
            {
                result = number;
                return true;
            }
            if (name == "isNaN")
            {
                result = Instruction($"arith.cmpf une, {number.Name}, {number.Name} : f64", "i1");
                return true;
            }
            var lower = Constant(double.NegativeInfinity);
            var upper = Constant(double.PositiveInfinity);
            var aboveLower = Instruction($"arith.cmpf olt, {lower.Name}, {number.Name} : f64", "i1");
            var belowUpper = Instruction($"arith.cmpf olt, {number.Name}, {upper.Name} : f64", "i1");
            result = Instruction($"arith.andi {aboveLower.Name}, {belowUpper.Name} : i1", "i1");
            return true;
        }
    }
}
