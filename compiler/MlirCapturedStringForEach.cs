using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, (int Callback, int Call)> CapturedNullableStringForEach = [];
    internal readonly HashSet<int> CapturedNullableStringForEachCallbacks = [];
    readonly Dictionary<int, int> capturedStringForEachCandidates = [];

    void PlanCapturedStringForEach(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        int Owner(int id)
        {
            for (; id != 0 && N(id).kind != NodeKind.Function; id = Parent(id)) { }
            return id;
        }

        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        foreach (int callId in Enumerable.Range(1, c.node_store.count()))
        {
            var call = N(callId);
            int source = MethodReceiver(call, "forEach", c);
            if (source == 0 || !IsTypedStringArrayExpression(source, c, requirePresent: true) ||
                call is not { kind: NodeKind.Call, children: not 0, right: 0, third: 0, fourth: 0 } ||
                N(call.children) is not { kind: NodeKind.FunctionValue, left: not 0, next: 0,
                    right: 0, third: 0, fourth: 0, children: 0, constant: false } value ||
                !is_text(get_token(value.token, c).text, "arrow function", c) ||
                N(value.left) is not { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0,
                    internal_continuation: false } callback || callback.symbol != value.symbol ||
                incoming[callId] != 1 || incoming[call.children] != 1 || incoming[value.left] != 1)
                continue;

            int hostId = Owner(callId);
            if (hostId == 0 || N(hostId).symbol == 0 || VisitorStates.ContainsKey(N(hostId).symbol) ||
                PlainClasses.ClosureMethods.ContainsKey(callback.symbol) || PlainClasses.Methods.Contains(callback.symbol))
                continue;
            int[] captures = names.SelectMany(group => group).Where(id => Owner(id) == value.left)
                .Select(id => N(id).symbol).Distinct().Where(symbol => declarations[symbol].Any(entry =>
                    entry.Value.Scope > 0 && Owner(entry.Key) != value.left)).ToArray();
            if (captures.Length != 1) continue;
            int symbol = captures[0];
            if (!Captured.Contains(symbol) || declarations[symbol].Count() != 1 ||
                CapturedNullableStringForEach.ContainsKey(symbol) || BindingAlreadyTyped(symbol)) continue;
            var (declaration, binding) = declarations[symbol].Single();
            if (Owner(declaration) != hostId || binding.IsParameter || binding.IsVar ||
                binding.Source is not { kind: NodeKind.Variable, constant: false, left: not 0,
                    right: 0, third: 0, fourth: 0 } local || N(local.left).kind != NodeKind.Null ||
                binding.Storage.type == 0 || get_type(binding.Storage.type, c) is not
                    { kind: TypeKind.Any, flags: TypeFlags.NullableString } ||
                !BindingPrecedes(declaration, callId, incoming, c) ||
                names[symbol].Any(read => incoming[read] != 1 ||
                    Owner(read) != hostId && Owner(read) != value.left)) continue;

            var field = new MlirPlainClasses.Field(binding.Storage.name, 0, PrimitiveValueStorage);
            var state = new MlirPlainClasses.ClosureObject(null, new() { [symbol] = field }, [field]);
            VisitorStates.Add(N(hostId).symbol, state);
            VisitorStateFields.Add(symbol, field);
            PlainClasses.ClosureMethods.Add(callback.symbol, state);
            PlainClasses.Methods.Add(callback.symbol);
            CapturedNullableStringForEach.Add(symbol, (value.left, callId));
            CapturedNullableStringForEachCallbacks.Add(callback.symbol);
            capturedStringForEachCandidates.Add(call.children, symbol);
            Captured.Remove(symbol);
        }
    }

    void ValidateCapturedStringForEach()
    {
        if (capturedStringForEachCandidates.Keys.Any(argument => !StringArrayForEachCalls.ContainsKey(argument)) ||
            capturedStringForEachCandidates.Values.Any(symbol => !MutableNullableStringLocals.Contains(symbol)))
            throw new MlirTypedRejectionException(
                "Dynamic code is disabled. A captured nullable string needs a proved direct callback.");
    }
}
