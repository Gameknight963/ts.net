using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool TryForwardedCall(Node call, Node helper, List<Value> inputs, Func<Value> invoke, out Value result)
        {
            result = default;
            if (knownClosures.Count == 0 || !owner.captures.RootFunctions.ContainsKey(helper.symbol) ||
                owner.AbiType(helper) != "!tsnet.number" || owner.StorageType(call) != "f64" ||
                AnalyzeForwardedCallback(call, helper, C) is not { Forwarded.Count: 2 } proof) return false;

            var actual = N(proof.Arguments[proof.CallbackIndex]);
            if (actual.kind != NodeKind.Name || !knownClosures.TryGetValue(actual.symbol, out var known) ||
                !owner.valueNumberClosureTargets.TryGetValue(actual.symbol, out var closure)) return false;

            // Ordinary helper argument conversion happens before the forwarded
            // call. Reuse those already-evaluated values, even when reordered.
            var first = inputs[proof.Forwarded[0] + 1];
            var second = inputs[proof.Forwarded[1] + 1];
            if (first.Type != "!tsnet.value" || second.Type != "!tsnet.number") return false;
            result = Merge(known.Missing, invoke, () => Unpack(Call(owner.FunctionName(closure), "!tsnet.number",
                known.Environment, first, second)), call);
            return true;
        }
    }
}
