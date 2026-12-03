using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        readonly Dictionary<int, Value> forwardedConstMisses = [];

        bool TryForwardedCall(Node call, Node helper, Func<Value> invoke, out Value result)
        {
            result = default;
            string resultType = owner.AbiType(helper);
            if (knownClosures.Count == 0 || !owner.captures.RootFunctions.ContainsKey(helper.symbol) ||
                resultType is not ("!tsnet.number" or "!tsnet.value") || owner.AbiType(call) != resultType ||
                AnalyzeForwardedCallback(call, helper, C) is not { } proof ||
                owner.AbiType(N(proof.Result)) != resultType) return false;

            var actual = N(proof.Arguments[proof.CallbackIndex]);
            if (actual.kind != NodeKind.Name || !knownClosures.TryGetValue(actual.symbol, out var known) ||
                !owner.forwardedClosureTargets.TryGetValue(actual.symbol, out var closure) ||
                owner.AbiType(closure) != resultType) return false;

            var supplied = proof.Forwarded.Select(index => owner.ParameterType(N(proof.Parameters[index])));
            if (!supplied.SequenceEqual(owner.SourceParameters(closure).Select(owner.ParameterType))) return false;
            var miss = known.Missing;
            var saved = new Dictionary<int, Value> { [proof.CallbackIndex] = cachedConsts[actual.symbol] };
            for (int i = 0; i < proof.Arguments.Count; i++) {
                var argument = N(proof.Arguments[i]);
                if (argument.kind != NodeKind.Name || !forwardedConstMisses.TryGetValue(argument.symbol, out var missing)) continue;
                miss = Instruction($"arith.ori {miss.Name}, {missing.Name} : i1", "i1");
                saved[i] = cachedConsts[argument.symbol];
            }
            result = Merge(miss, invoke, InvokeKnown, call);
            return true;

            Value InvokeKnown()
            {
                // Initialized immutable reads may use their cache. Evaluate
                // the other outer arguments before any parameter conversion.
                var inputs = new Value[proof.Arguments.Count];
                for (int i = 0; i < inputs.Length; i++)
                    inputs[i] = saved.TryGetValue(i, out var value) ? value : Expression(proof.Arguments[i]);
                for (int i = 0; i < inputs.Length; i++) inputs[i] = DirectArgument(inputs[i], N(proof.Parameters[i]), call);
                var returned = Call(owner.FunctionName(closure), resultType,
                    [known.Environment, .. proof.Forwarded.Select(index => inputs[index])]);
                return resultType == "!tsnet.number" ? Unpack(returned) : returned;
            }
        }
    }
}
