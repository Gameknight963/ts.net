namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value EmitTypedNumberPredicate(Node call)
        {
            Value value = default;
            for (int id = call.children; id != 0; id = N(id).next)
            {
                var argument = N(id);
                if (argument.kind == NodeKind.Spread)
                    throw RejectTyped(argument, "A spread argument to Number needs the compatibility path");
                if (id == call.children && argument.kind is not (NodeKind.Undefined or NodeKind.Null))
                    value = Unpack(Expression(id));
                else
                    DiscardExpression(id);
            }

            if (value.Addition == null && value.Type is (null or "!tsnet.string" or "i1" or "void"))
                return Boolean(false);
            if (value.Type != "f64" || value.Addition != null)
                throw RejectTyped(call, "This argument to Number needs the compatibility path");

            string helper = call.kind switch
            {
                NodeKind.NumberIsNaN => "__tsnet_double_is_nan",
                NodeKind.NumberIsFinite => "__tsnet_double_is_finite",
                _ => "__tsnet_double_is_integer"
            };
            var result = Call(helper, "i1", value);
            if (call.kind == NodeKind.NumberIsSafeInteger)
            {
                const double maxSafeInteger = 9007199254740991;
                var min = Constant(-maxSafeInteger);
                var max = Constant(maxSafeInteger);
                var aboveMin = Instruction($"arith.cmpf oge, {value.Name}, {min.Name} : f64", "i1");
                var belowMax = Instruction($"arith.cmpf ole, {value.Name}, {max.Name} : f64", "i1");
                var inRange = Instruction($"arith.andi {aboveMin.Name}, {belowMax.Name} : i1", "i1");
                result = Instruction($"arith.andi {result.Name}, {inRange.Name} : i1", "i1");
            }
            return Present(result, value);
        }
    }
}
