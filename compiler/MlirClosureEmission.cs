namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    const string NumberDelegateListType = "!tsnet.clr_number_delegate_list";

    sealed partial class Body
    {
        const string NumberDelegateType = "!tsnet.clr_number_delegate";
        const string NumberCaptureType = "!tsnet.clr_record<{captured = f64}>";

        Value CreateTypedClosure(Node fn, MlirCapturePlan.TypedClosure closure)
        {
            string callee = owner.FunctionName(fn);
            if (closure.CaptureRead == 0)
                return Instruction($"\"tsnet.clr_number_delegate\"() {{callee = @{callee}}} : () -> {NumberDelegateType}", NumberDelegateType);
            var captured = NumericValue(Expression(closure.CaptureRead), N(closure.CaptureRead));
            var record = Instruction($"\"tsnet.clr_record_new\"() : () -> {NumberCaptureType}", NumberCaptureType);
            Line($"\"tsnet.clr_record_write\"({record.Name}, {captured.Name}) {{field = \"captured\"}} : ({NumberCaptureType}, f64) -> ()");
            return Instruction($"\"tsnet.clr_number_delegate\"({record.Name}) {{callee = @{callee}}} : ({NumberCaptureType}) -> {NumberDelegateType}", NumberDelegateType);
        }

        internal void EmitTypedClosure(MlirCapturePlan.TypedClosure closure)
        {
            string parameters = closure.CaptureRead == 0 ? "" : $"%capture: {NumberCaptureType}";
            owner.module.AppendLine($"  func.func private @{owner.FunctionName(function.Value)}({parameters}) -> !tsnet.number {{");
            if (closure.CaptureRead != 0)
            {
                var captured = Instruction($"\"tsnet.clr_record_read\"(%capture) {{field = \"captured\"}} : ({NumberCaptureType}) -> f64", "f64");
                packedValues.Add(N(closure.CaptureRead).symbol, captured);
            }
            var result = Pack(Expression(closure.Expression));
            Line($"func.return {result.Name} : !tsnet.number");
            owner.module.AppendLine("  }");
        }

        Value CallTypedClosure(Node index)
        {
            var callback = ReadClrList(index, NumberDelegateType);
            return Unpack(Instruction($"\"tsnet.clr_number_delegate_call\"({callback.Name}) : ({NumberDelegateType}) -> !tsnet.number", "!tsnet.number"));
        }
    }
}
