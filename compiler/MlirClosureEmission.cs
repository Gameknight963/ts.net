namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    const string NumberUnaryDelegateType = MlirCapturePlan.UnaryClosureType;
    const string NumberPromiseType = "!tsnet.clr_number_promise";
    const string NumberPromiseListType = "!tsnet.clr_number_promise_list";
    const string NumberArrayPromiseType = "!tsnet.clr_number_array_promise";
    const string NumberArrayDelegateType = "!tsnet.clr_number_array_delegate";

    sealed partial class Body
    {
        const string NumberDelegateType = "!tsnet.clr_number_delegate";

        static string CaptureStorage(bool nullable) => nullable ? "!tsnet.number" : "f64";
        static string CaptureType(bool nullable) => nullable ? MlirCapturePlan.NullableClosureCaptureType :
            "!tsnet.clr_record<{captured = f64}>";

        Value CreateTypedClosure(Node fn, int captureRead, string type, bool nullableCapture = false)
        {
            string callee = owner.FunctionName(fn);
            if (captureRead == 0)
                return Instruction($"\"tsnet.clr_number_delegate\"() {{callee = @{callee}}} : () -> {type}", type);
            var record = CreateClosureCapture(captureRead, nullableCapture);
            return Instruction($"\"tsnet.clr_number_delegate\"({record.Name}) {{callee = @{callee}}} : ({record.Type}) -> {type}", type);
        }

        Value CreateClosureCapture(int captureRead, bool nullableCapture)
        {
            var captured = Expression(captureRead);
            captured = nullableCapture ? Pack(captured) : NumericValue(captured, N(captureRead));
            string recordType = CaptureType(nullableCapture);
            var record = Instruction($"\"tsnet.clr_record_new\"() : () -> {recordType}", recordType);
            Line($"\"tsnet.clr_record_write\"({record.Name}, {captured.Name}) {{field = \"captured\"}} : ({recordType}, {captured.Type}) -> ()");
            return record;
        }

        Value CreateRecordClosureCapture(int captureRead) => Expression(captureRead);

        internal void EmitTypedClosure(MlirCapturePlan.TypedClosure closure)
        {
            string recordType = closure.RecordCaptureStorage ?? CaptureType(closure.NullableCapture);
            string storage = CaptureStorage(closure.NullableCapture);
            var parameters = new List<string>();
            if (closure.CaptureRead != 0)
                parameters.Add($"%capture: {(closure.ByteCaptureConstants != null ? MlirCapturePlan.Uint8ArrayStorage : recordType)}");
            if (closure.Parameter != 0) parameters.Add("%argument: !tsnet.number");
            if (closure.AdditionalParameters != null)
                for (int i = 0; i < closure.AdditionalParameters.Length; i++)
                    parameters.Add($"%argument{i + 2}: !tsnet.number");
            owner.module.AppendLine($"  func.func private @{owner.FunctionName(function.Value)}({string.Join(", ", parameters)}) -> !tsnet.number {{");
            if (closure.ByteCaptureConstants is {} constants)
            {
                packedValues.Add(N(closure.CaptureRead).symbol, new("%capture", MlirCapturePlan.Uint8ArrayStorage));
                foreach (var (symbol, literal) in constants) packedValues.Add(symbol, Expression(literal));
            }
            else if (closure.CaptureRead != 0 && closure.RecordCaptureStorage != null)
                packedValues.Add(N(closure.CaptureRead).symbol, new("%capture", recordType));
            else if (closure.CaptureRead != 0)
            {
                var captured = Instruction($"\"tsnet.clr_record_read\"(%capture) {{field = \"captured\"}} : ({recordType}) -> {storage}", storage);
                packedValues.Add(N(closure.CaptureRead).symbol, Unpack(captured));
            }
            if (closure.Parameter != 0) packedValues.Add(closure.Parameter, Unpack(new("%argument", "!tsnet.number")));
            if (closure.AdditionalParameters != null)
                for (int i = 0; i < closure.AdditionalParameters.Length; i++)
                    packedValues.Add(closure.AdditionalParameters[i], Unpack(new($"%argument{i + 2}", "!tsnet.number")));
            var result = Pack(Expression(closure.Expression));
            Line($"func.return {result.Name} : !tsnet.number");
            owner.module.AppendLine("  }");
        }

        Value CallStoredClosure(Node index)
        {
            var array = Expression(index.left);
            var key = Pack(Convert(Expression(index.right), "f64", index));
            return Call("__tsnet_call_stored_closure", "f64", array, key);
        }

        Value CallReturnedClosure(Node call, int closure)
        {
            var callback = Expression(call.left);
            var typed = owner.captures.TypedClosures[closure];
            if (typed.RecordCaptureStorage != null)
            {
                var arguments = new List<Value> { callback };
                int input = call.children;
                int parameterCount = (typed.Parameter == 0 ? 0 : 1) + (typed.AdditionalParameters?.Length ?? 0);
                for (int i = 0; i < parameterCount; i++)
                {
                    var value = input == 0 ? Constant(0) with { Defined = Boolean(false).Name } : Expression(input);
                    arguments.Add(Pack(Convert(value, "f64", call)));
                    input = input == 0 ? 0 : N(input).next;
                }
                for (int ignored = input; ignored != 0; ignored = N(ignored).next) Expression(ignored);
                return Unpack(Call(owner.FunctionName(owner.functions[closure]), "!tsnet.number", arguments.ToArray()));
            }
            var first = call.children == 0 ? Constant(0) with { Defined = Boolean(false).Name } : Expression(call.children);
            for (int ignored = call.children == 0 ? 0 : N(call.children).next; ignored != 0; ignored = N(ignored).next)
                Expression(ignored);
            var argument = Pack(Convert(first, "f64", call));
            if (typed.DirectCalls)
                return Unpack(Call(owner.FunctionName(owner.functions[closure]), "!tsnet.number", callback, argument));
            return Unpack(Instruction($"\"tsnet.clr_number_delegate_call\"({callback.Name}, {argument.Name}) : " +
                $"({NumberUnaryDelegateType}, !tsnet.number) -> !tsnet.number", "!tsnet.number"));
        }

        Value CallRecordClosure(Node call, Node target)
        {
            var state = Expression(call.left);
            var inputs = EvaluateArguments(call.children);
            var parameters = owner.Parameters(target).ToArray();
            var arguments = new Value[inputs.Length + 1];
            arguments[0] = state;
            for (int i = 0; i < inputs.Length; i++)
            {
                string storage = owner.StorageType(parameters[i]);
                if (inputs[i].Type != storage && (!inputs[i].Missing || storage == StringArrayStorage))
                    throw RejectTyped(call, "A returned closure argument needs general value storage");
                arguments[i + 1] = DirectArgument(inputs[i], parameters[i], call);
            }
            string function = owner.FunctionName(target);
            if (!owner.captures.VoidRecordClosures.Contains(target.symbol))
                return Unpack(Call(function, owner.AbiType(target), arguments));
            Effect(function, arguments);
            return new("", "void");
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
