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
            if (knownClosures.Count == 0 || !owner.captures.RootFunctions.ContainsKey(helper.symbol) ||
                owner.AbiType(helper) != "!tsnet.number" || owner.StorageType(call) != "f64" ||
                AnalyzeForwardedCallback(call, helper, C) is not { Forwarded.Count: 2 } proof) return false;

            var actual = N(proof.Arguments[proof.CallbackIndex]);
            if (actual.kind != NodeKind.Name || !knownClosures.TryGetValue(actual.symbol, out var known) ||
                !owner.valueNumberClosureTargets.TryGetValue(actual.symbol, out var closure)) return false;

            if (owner.ParameterType(N(proof.Parameters[proof.Forwarded[0]])) != "!tsnet.value" ||
                owner.ParameterType(N(proof.Parameters[proof.Forwarded[1]])) != "!tsnet.number") return false;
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
                return Unpack(Call(owner.FunctionName(closure), "!tsnet.number", known.Environment,
                    inputs[proof.Forwarded[0]], inputs[proof.Forwarded[1]]));
            }
        }
    }
}
