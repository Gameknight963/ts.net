namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    string CallbackType(Node function) =>
        $"!tsnet.clr_delegate<({string.Join(", ", Parameters(function).Select(ParameterType))}) -> " +
        $"{(captures.VoidCallbackTargets.Contains(function.symbol) ? "()" : AbiType(function))}>";

    string StaticBindingType(int symbol)
    {
        if (captures.PlainClasses.ModuleTupleMaps.Contains(symbol))
            return TupleMapType(captures.PlainClasses.TupleMaps[symbol]);
        if (captures.StaticCallbacks.Contains(symbol)) return CallbackType(captures.TypedCallbackBindings[symbol]);
        if (captures.PlainClasses.ModuleLists.Contains(symbol))
            return RecordCollectionType(symbol, captures.PlainClasses.Lists[symbol]);
        return captures.StaticBindings.GetValueOrDefault(symbol);
    }

    sealed partial class Body
    {
        Value CreateTypedCallback(Node function, Value? captured = null)
        {
            string type = owner.CallbackType(function);
            return Instruction($"\"tsnet.clr_delegate\"({captured?.Name}) {{callee = @{owner.FunctionName(function)}}} : ({captured?.Type}) -> {type}", type);
        }

        Value CallbackOption(Node target, string type)
        {
            if (type == "i1") return Boolean(target.symbol != 0);
            if (target.symbol == 0) return Instruction($"\"tsnet.clr_delegate_null\"() : () -> {type}", type);
            var callback = CreateTypedCallback(target);
            if (callback.Type != type) throw RejectTyped(target, "Callback options require the same typed signature");
            return callback;
        }

        Value InvokeTypedCallback(Node call, Node target, bool direct)
        {
            var callback = Expression(call.left);
            var parameters = owner.Parameters(target).ToArray();
            var inputs = new Value[parameters.Length];
            int argument = call.children;
            for (int i = 0; i < inputs.Length; i++, argument = N(argument).next)
                inputs[i] = Expression(argument);
            EvaluateIgnoredArguments(argument);
            string result = owner.AbiType(target);
            for (int i = 0; i < inputs.Length; i++)
            {
                if (result == MlirCapturePlan.RegExpStorage && !inputs[i].Missing && inputs[i].Type != owner.StorageType(parameters[i]))
                    throw RejectTyped(call, "A regex callback argument needs general value storage");
                inputs[i] = DirectArgument(inputs[i], parameters[i], call);
            }
            bool returnsVoid = owner.captures.VoidCallbackTargets.Contains(target.symbol);
            if (direct)
            {
                string function = owner.FunctionName(target);
                if (!returnsVoid) return Unpack(Call(function, result, inputs));
                Effect(function, inputs);
                return new("", "void");
            }
            var operands = new Value[inputs.Length + 1];
            operands[0] = callback;
            inputs.CopyTo(operands, 1);
            string invoke = $"\"tsnet.clr_delegate_call\"({string.Join(", ", operands.Select(value => value.Name))}) : " +
                $"({string.Join(", ", operands.Select(value => value.Type))}) -> ";
            if (!returnsVoid) return Unpack(Instruction(invoke + result, result));
            Operation(invoke + "()");
            return new("", "void");
        }
    }
}
