namespace Tsnet.Compiler;

using Tsnet.Mlir;
using static CompilerFunctions;

internal sealed partial class MlirFrontend
{
    IEnumerable<Node> IgnoredCallbackParameters(Node function) =>
        captures.IgnoredCallbackParameters.GetValueOrDefault(function.symbol) ?? [];

    IEnumerable<string> IgnoredCallbackAbiTypes(Node function) =>
        IgnoredCallbackParameters(function).Select(ParameterType).Concat(
            captures.IgnoredCallbackParameterTypes.GetValueOrDefault(function.symbol)?.Select(type => CallbackAbiType(type)) ?? []);

    string CallbackType(Node function)
    {
        bool staticMethodValue = captures.PlainClasses.StaticMethodValueMethods.ContainsKey(function.symbol);
        var parameters = staticMethodValue
            ? SourceParameters(function) : Parameters(function);
        return $"!tsnet.clr_delegate<({string.Join(", ", parameters.Select(ParameterType).Concat(IgnoredCallbackAbiTypes(function)))}) -> " +
            $"{(captures.VoidCallbackTargets.Contains(function.symbol) ? "()" : AbiType(function))}>";
    }

    string CallbackType(int signatureType)
    {
        var signature = get_type(signatureType, compiler);
        if (signature.kind != TypeKind.CallbackSignature)
            throw new MlirTypedRejectionException("Dynamic code is disabled. A delegate field needs a declared callback signature.");
        var parameters = new List<string>();
        for (int field = signature.fields; field != 0; field = get_field(field, compiler).next)
            parameters.Add(CallbackAbiType(get_field(field, compiler).type, get_field(field, compiler).arrayFamily));
        string result = (signature.flags & 1) != 0 ? "()" : CallbackAbiType(signature.element);
        return $"!tsnet.clr_delegate<({string.Join(", ", parameters)}) -> {result}>";
    }

    string CallbackAbiType(int type, OwnedArrayFamily arrayFamily = OwnedArrayFamily.None)
    {
        if (arrayFamily == OwnedArrayFamily.Uint8) return MlirCapturePlan.Uint8ArrayStorage;
        if (arrayFamily != OwnedArrayFamily.None)
            throw new MlirTypedRejectionException("Dynamic code is disabled. A delegate field has an unsupported typed-array parameter.");
        return get_type(type, compiler) switch
        {
            { kind: TypeKind.Number } => "!tsnet.number",
            { kind: TypeKind.Boolean } => "!tsnet.optional_boolean",
            { kind: TypeKind.String } => "!tsnet.optional_string",
            { kind: TypeKind.RegExp } => MlirCapturePlan.RegExpStorage,
            { kind: TypeKind.Any, flags: 0 } => "!tsnet.value",
            { kind: TypeKind.Any, flags: var flags } when (flags & TypeFlags.TypedError) != 0 => MlirCapturePlan.ErrorStorage,
            _ => throw new MlirTypedRejectionException("Dynamic code is disabled. A delegate field needs scalar values or supported typed references.")
        };
    }

    string StaticBindingType(int symbol)
    {
        if (captures.StaticRecordBindings.TryGetValue(symbol, out var record)) return PlainClassType(record);
        if (captures.StaticWeakMapLists.Contains(symbol)) return WeakMapListType(symbol);
        if (captures.PlainClasses.ModuleTupleMaps.Contains(symbol))
            return TupleMapType(captures.PlainClasses.TupleMaps[symbol]);
        if (captures.StaticCallbacks.Contains(symbol)) return CallbackType(captures.TypedCallbackBindings[symbol]);
        if (captures.PlainClasses.ModuleLists.Contains(symbol))
            return RecordCollectionType(symbol, captures.PlainClasses.Lists[symbol]);
        return captures.StaticBindings.GetValueOrDefault(symbol);
    }

    sealed partial class Body
    {
        Value MissingReturn(Node function) =>
            owner.captures.PlainClasses.CompletionListResults.Contains(function.symbol)
                ? PackListCompletion(MissingRecord(CompletionListType(owner.StorageType(function))), Boolean(false))
                : owner.captures.PlainClasses.OptionalRecordListResults.Contains(function.symbol) ||
                    owner.captures.PlainClasses.ImplicitUndefinedRecordResults.Contains(function.symbol)
                ? MissingRecord(owner.StorageType(function))
                : owner.captures.ClosedScalarReturns.GetValueOrDefault(function.symbol) == "i1"
                ? Boolean(false) with { Defined = Boolean(false).Name }
                : Undefined();

        void DiscardExpression(int id)
        {
            var node = N(id);
            if (node.kind is NodeKind.Undefined or NodeKind.Null)
            {
                if (node.left != 0) DiscardExpression(node.left);
                return;
            }
            if (node.kind == NodeKind.Sequence)
            {
                DiscardExpression(node.left);
                DiscardExpression(node.right);
                return;
            }
            string op = node.kind == NodeKind.Binary ? owner.Op(node) : "";
            if (node.kind == NodeKind.Conditional || op is "&&" or "||")
            {
                using var source = AtSource(node);
                var condition = Condition(node.left);
                var before = new HashSet<int>(initialized);
                string done = Label();
                int whenTrue = op == "||" ? 0 : node.right;
                int whenFalse = node.kind == NodeKind.Conditional ? node.third : op == "||" ? node.right : 0;
                string yes = whenTrue == 0 ? done : Label();
                string no = whenFalse == 0 ? done : Label();
                Operation($"cf.cond_br {condition.Name}, ^{yes}, ^{no}");
                EmitArm(whenTrue, yes);
                EmitArm(whenFalse, no);
                Mark(done);
                return;

                void EmitArm(int arm, string label)
                {
                    if (arm == 0) return;
                    initialized = new(before);
                    Mark(label);
                    DiscardExpression(arm);
                    Jump(done);
                    initialized = before;
                }
            }
            if (EagerBinary(node, id)) BinaryExpression(id);
            else ExpressionCore(id, discardResult: true);
        }

        bool TryEmitInactiveWrapper(int id, Node call, out Value result)
        {
            result = default;
            if (call.kind != NodeKind.Call) return false;
            bool creation = owner.captures.InactiveWrapperCreations.Contains(id);
            if (!creation && !owner.captures.InactiveWrapperCalls.Contains(id)) return false;
            if (!creation) DiscardExpression(call.left);
            foreach (int argument in MlirPlainClasses.CallbackNodes(C, call.children))
                DiscardExpression(argument);
            result = creation ? Boolean(false) : new("", "void");
            return true;
        }

        Value CreateTypedCallback(Node function, Value? captured = null)
        {
            if (captured == null && owner.captures.VisitorStateCallbacks.Contains(function.symbol))
                captured = VisitorState();
            if (captured == null && owner.captures.CallbackReceiverBindings.TryGetValue(function.symbol, out int symbol))
                captured = owner.captures.PlainClasses.ClosureMethods[function.symbol].ListReceiver
                    ? Read(Binding(symbol)) : ReadLocalArrowCell(Binding(symbol));
            string type = owner.CallbackType(function);
            return Instruction($"\"tsnet.clr_delegate\"({captured?.Name}) {{callee = @{owner.FunctionName(function)}}} : ({captured?.Type}) -> {type}", type);
        }

        Value VisitorState()
        {
            if (function is not {} fn || !owner.captures.VisitorStates.TryGetValue(fn.symbol, out var state))
                throw RejectTyped(function ?? default, "A visitor callback needs its declaring function's state");
            return new("%visitor_state", owner.PlainClassType(state.Layout));
        }

        Value CallbackOption(Node target, string type)
        {
            if (type == "i1") return Boolean(target.symbol != 0);
            if (target.symbol == 0) return Instruction($"\"tsnet.clr_delegate_null\"() : () -> {type}", type);
            var callback = CreateTypedCallback(target);
            if (callback.Type != type) throw RejectTyped(target, "Callback options require the same typed signature");
            return callback;
        }

        Value InvokeTypedCallback(Node call, Node target, bool direct, bool compared,
            Value? callbackOverride = null, int callId = 0)
        {
            Node fixedTarget = default;
            bool fixedCall = callId != 0 && owner.captures.PlainClasses.FixedCallbackCalls.TryGetValue(callId, out fixedTarget);
            var callback = fixedCall ? default : callbackOverride ?? (direct && owner.captures.ElidedScheduledCallbackCallees.Contains(call.left)
                ? default : Expression(call.left));
            var parameters = owner.Parameters(target).ToArray();
            var inputs = new Value[parameters.Length];
            int argument = call.children;
            for (int i = 0; i < inputs.Length; i++, argument = N(argument).next)
                inputs[i] = direct && owner.captures.PlainClasses.MissingScheduledListArguments.Contains(argument)
                    ? MissingRecord(owner.StorageType(parameters[i]))
                    : IsPrimitiveParameter(parameters[i].symbol) ? PrimitiveArgument(argument) : Expression(argument);
            EvaluateIgnoredArguments(argument);
            string result = owner.AbiType(target);
            for (int i = 0; i < inputs.Length; i++)
            {
                if (result == MlirCapturePlan.RegExpStorage && !inputs[i].Missing && inputs[i].Type != owner.StorageType(parameters[i]))
                    throw RejectTyped(call, "A regex callback argument needs general value storage");
                inputs[i] = DirectArgument(inputs[i], parameters[i], call);
            }
            bool returnsVoid = owner.captures.VoidCallbackTargets.Contains(target.symbol);
            if (direct || fixedCall)
            {
                string function = owner.FunctionName(fixedCall ? fixedTarget : target);
                if (!returnsVoid) return Unpack(Call(function, result, inputs));
                Effect(function, inputs);
                return VoidResult();
            }
            var operands = new Value[inputs.Length + 1];
            operands[0] = callback;
            inputs.CopyTo(operands, 1);
            string invoke = $"\"tsnet.clr_delegate_call\"({string.Join(", ", operands.Select(value => value.Name))}) : " +
                $"({string.Join(", ", operands.Select(value => value.Type))}) -> ";
            if (!returnsVoid) return Unpack(Instruction(invoke + result, result));
            Operation(invoke + "()");
            return VoidResult();

            Value VoidResult() => compared ? Boolean(false) with { Defined = Boolean(false).Name } : new("", "void");
        }

        Value InvokeTypedCallback(Node call, int signatureType)
        {
            var signature = get_type(signatureType, C);
            if (signature.kind != TypeKind.CallbackSignature)
                throw RejectTyped(call, "A delegate call needs a declared callback signature");
            var callback = Expression(call.left);
            string expected = owner.CallbackType(signatureType);
            if (callback.Type != expected)
                throw RejectTyped(call, "A delegate field has a different callback signature");
            var operands = new List<Value> { callback };
            int parameter = signature.fields;
            for (int argument = call.children; argument != 0; argument = N(argument).next)
            {
                if (parameter == 0 || N(argument).kind == NodeKind.Spread || N(argument).type == 0)
                    throw RejectTyped(call, "A delegate call needs arguments matching its declared signature");
                var signatureParameter = get_field(parameter, C);
                bool nullError = N(argument).kind == NodeKind.Null &&
                    get_type(signatureParameter.type, C) is { kind: TypeKind.Any, flags: var flags } &&
                    (flags & TypeFlags.TypedError) != 0;
                if (N(argument).type != signatureParameter.type && !nullError &&
                    get_type(signatureParameter.type, C).kind != TypeKind.Any)
                    throw RejectTyped(N(argument), "A delegate call needs arguments matching its declared signature");
                string storage = owner.CallbackAbiType(signatureParameter.type, signatureParameter.arrayFamily);
                var value = Expression(argument);
                if (storage is "!tsnet.number" or "!tsnet.optional_boolean" or "!tsnet.optional_string")
                {
                    string scalar = storage switch
                    {
                        "!tsnet.number" => "f64",
                        "!tsnet.optional_boolean" => "i1",
                        _ => "!tsnet.string"
                    };
                    operands.Add(Pack(Convert(value, scalar, N(argument))));
                }
                else
                {
                    if (nullError) value = Convert(value, storage, N(argument));
                    else if (storage == "!tsnet.value" && value.Type != storage)
                        value = Convert(value, storage, N(argument));
                    else if (value.Type != storage)
                        throw RejectTyped(N(argument), "A delegate argument needs its declared typed-reference storage");
                    operands.Add(value);
                }
                parameter = get_field(parameter, C).next;
            }
            if (parameter != 0) throw RejectTyped(call, "A delegate call has the wrong number of arguments");
            string result = (signature.flags & 1) != 0 ? "()" : owner.CallbackAbiType(signature.element);
            string operation = $"\"tsnet.clr_delegate_call\"({string.Join(", ", operands.Select(value => value.Name))}) : " +
                $"({string.Join(", ", operands.Select(value => value.Type))}) -> {result}";
            if (result == "()")
            {
                Operation(operation);
                return new("", "void");
            }
            return Unpack(Instruction(operation, result));
        }

    }
}
