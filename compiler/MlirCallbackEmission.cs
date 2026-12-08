namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    string CallbackType(Node function) =>
        $"!tsnet.clr_delegate<({string.Join(", ", Parameters(function).Select(ParameterType))}) -> {AbiType(function)}>";

    string StaticBindingType(int symbol)
    {
        if (captures.StaticCallbacks.Contains(symbol)) return CallbackType(captures.TypedCallbackBindings[symbol]);
        if (captures.PlainClasses.ModuleLists.Contains(symbol))
            return RecordCollectionType(symbol, captures.PlainClasses.Lists[symbol]);
        return captures.StaticBindings.GetValueOrDefault(symbol);
    }

    sealed partial class Body
    {
        Value CreateTypedCallback(Node function)
        {
            string type = owner.CallbackType(function);
            return Instruction($"\"tsnet.clr_delegate\"() {{callee = @{owner.FunctionName(function)}}} : () -> {type}", type);
        }

        Value InvokeTypedCallback(Node call, Node target, bool direct)
        {
            var callback = Expression(call.left);
            var inputs = EvaluateArguments(call.children);
            var parameters = owner.Parameters(target).ToArray();
            for (int i = 0; i < inputs.Length; i++) inputs[i] = DirectArgument(inputs[i], parameters[i], call);
            string result = owner.AbiType(target);
            if (direct) return Unpack(Call(owner.FunctionName(target), result, inputs));
            var operands = new Value[inputs.Length + 1];
            operands[0] = callback;
            inputs.CopyTo(operands, 1);
            return Unpack(Instruction(
                $"\"tsnet.clr_delegate_call\"({string.Join(", ", operands.Select(value => value.Name))}) : " +
                $"({string.Join(", ", operands.Select(value => value.Type))}) -> {result}", result));
        }
    }
}
