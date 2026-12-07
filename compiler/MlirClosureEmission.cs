namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    const string NumberDelegateListType = "!tsnet.clr_number_delegate_list";
    const string NumberUnaryDelegateType = "!tsnet.clr_number_unary_delegate";
    const string NumberPromiseType = "!tsnet.clr_number_promise";
    const string NumberPromiseListType = "!tsnet.clr_number_promise_list";
    const string NumberArrayPromiseType = "!tsnet.clr_number_array_promise";
    const string NumberArrayDelegateType = "!tsnet.clr_number_array_delegate";

    sealed partial class Body
    {
        const string NumberDelegateType = "!tsnet.clr_number_delegate";
        const string NumberCaptureType = "!tsnet.clr_record<{captured = f64}>";

        Value CreateTypedClosure(Node fn, int captureRead, string type)
        {
            string callee = owner.FunctionName(fn);
            if (captureRead == 0)
                return Instruction($"\"tsnet.clr_number_delegate\"() {{callee = @{callee}}} : () -> {type}", type);
            var captured = NumericValue(Expression(captureRead), N(captureRead));
            var record = Instruction($"\"tsnet.clr_record_new\"() : () -> {NumberCaptureType}", NumberCaptureType);
            Line($"\"tsnet.clr_record_write\"({record.Name}, {captured.Name}) {{field = \"captured\"}} : ({NumberCaptureType}, f64) -> ()");
            return Instruction($"\"tsnet.clr_number_delegate\"({record.Name}) {{callee = @{callee}}} : ({NumberCaptureType}) -> {type}", type);
        }

        internal void EmitTypedClosure(MlirCapturePlan.TypedClosure closure, int parameter = 0)
        {
            string parameters = closure.CaptureRead == 0 ? "" : $"%capture: {NumberCaptureType}";
            if (parameter != 0) parameters += ", %argument: !tsnet.number";
            owner.module.AppendLine($"  func.func private @{owner.FunctionName(function.Value)}({parameters}) -> !tsnet.number {{");
            if (closure.CaptureRead != 0)
            {
                var captured = Instruction($"\"tsnet.clr_record_read\"(%capture) {{field = \"captured\"}} : ({NumberCaptureType}) -> f64", "f64");
                packedValues.Add(N(closure.CaptureRead).symbol, captured);
            }
            if (parameter != 0) packedValues.Add(parameter, Unpack(new("%argument", "!tsnet.number")));
            var result = Pack(Expression(closure.Expression));
            Line($"func.return {result.Name} : !tsnet.number");
            owner.module.AppendLine("  }");
        }

        Value CallTypedClosure(Node index)
        {
            var callback = ReadClrList(index, NumberDelegateType);
            return Unpack(Instruction($"\"tsnet.clr_number_delegate_call\"({callback.Name}) : ({NumberDelegateType}) -> !tsnet.number", "!tsnet.number"));
        }

        Value ThenTypedPromise(Node call)
        {
            var receiver = Expression(N(call.left).left);
            var fn = owner.functions[N(call.children).symbol];
            bool array = receiver.Type == NumberArrayPromiseType;
            int captureRead = owner.captures.LoopClosureSnapshots.TryGetValue(fn.symbol, out var snapshot) ? snapshot.CounterRead : 0;
            var handler = CreateTypedClosure(fn, captureRead, array ? NumberArrayDelegateType : NumberUnaryDelegateType);
            return Call(array ? "__tsnet_typed_promise_then_array" : "__tsnet_typed_promise_then", NumberPromiseType, receiver, handler);
        }

        Value DiscardTypedPromiseThen(Node call)
        {
            var receiver = Expression(N(call.left).left);
            var fn = owner.functions[N(call.children).symbol];
            var handler = CreateTypedClosure(fn, 0, NumberResolverType);
            Effect("__tsnet_typed_promise_then_discarded", receiver, handler);
            return new("", "void");
        }
    }
}
