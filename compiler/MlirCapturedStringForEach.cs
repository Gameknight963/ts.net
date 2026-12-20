using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, (int Callback, int Call)> CapturedNullableStringForEach = [];
    internal readonly HashSet<int> CapturedNullableStringForEachCallbacks = [];
    readonly Dictionary<int, int[]> capturedStringForEachCandidates = [];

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
            if (captures.Length == 0) continue;
            var fields = new Dictionary<int, MlirPlainClasses.Field>();
            var nullable = new List<int>();
            var arrays = new List<(int Symbol, int Literal)>();
            foreach (int symbol in captures)
            {
                if (!Captured.Contains(symbol) || declarations[symbol].Count() != 1 ||
                    CapturedNullableStringForEach.ContainsKey(symbol) || BindingAlreadyTyped(symbol)) break;
                var (declaration, binding) = declarations[symbol].Single();
                if (Owner(declaration) != hostId || binding.IsParameter || binding.IsVar ||
                    binding.Source is not { kind: NodeKind.Variable, left: not 0,
                        right: 0, third: 0, fourth: 0 } local || binding.Storage.type == 0 ||
                    !BindingPrecedes(declaration, callId, incoming, c) ||
                    names[symbol].Any(read => incoming[read] != 1 ||
                        Owner(read) != hostId && Owner(read) != value.left ||
                        Owner(read) == hostId && !BindingPrecedes(declaration, read, incoming, c))) break;

                string storage;
                var type = get_type(binding.Storage.type, c);
                if (!local.constant && N(local.left).kind == NodeKind.Null &&
                    type is { kind: TypeKind.Any, flags: TypeFlags.NullableString })
                {
                    nullable.Add(symbol);
                    storage = PrimitiveValueStorage;
                }
                else if (local.constant && type.kind == TypeKind.Array && type.element != 0 &&
                    get_type(type.element, c).kind == TypeKind.String &&
                    N(local.left) is { kind: NodeKind.Array, children: 0 } && incoming[local.left] == 1 &&
                    names[symbol].All(read => StringArrayUse(read, hostId)))
                {
                    arrays.Add((symbol, local.left));
                    storage = StringArrayStorage;
                }
                else break;
                fields.Add(symbol, new(binding.Storage.name, 0, storage));
            }
            if (fields.Count != captures.Length || nullable.Count == 0 ||
                fields.Values.Select(field => field.Name).Distinct().Count() != fields.Count) continue;
            var state = new MlirPlainClasses.ClosureObject(null, fields, fields.Values.ToArray());
            VisitorStates.Add(N(hostId).symbol, state);
            foreach (var (symbol, field) in fields) VisitorStateFields.Add(symbol, field);
            foreach (var (symbol, literal) in arrays)
            {
                TypedArrayBindings.Add(symbol, StringArrayStorage);
                StringArrayLiterals.Add(literal);
            }
            PlainClasses.ClosureMethods.Add(callback.symbol, state);
            PlainClasses.Methods.Add(callback.symbol);
            foreach (int symbol in nullable)
                CapturedNullableStringForEach.Add(symbol, (value.left, callId));
            CapturedNullableStringForEachCallbacks.Add(callback.symbol);
            capturedStringForEachCandidates.Add(call.children, nullable.ToArray());
            foreach (int symbol in captures) Captured.Remove(symbol);
        }

        bool StringArrayUse(int read, int host)
        {
            int parentId = Parent(read);
            var parent = N(parentId);
            if (parent.kind == NodeKind.Return && parent.left == read && Owner(read) == host) return true;
            if (parent.kind == NodeKind.Index && parent.left == read && parent.right != 0 &&
                N(parent.right).type != 0 && get_type(N(parent.right).type, c).kind == TypeKind.Number)
                return MlirPlainClasses.ReadOnlyUse(parentId, c, Parents);
            if (parent.kind != NodeKind.Property || parent.left != read || parent.right != 0 ||
                parent.third != 0 || parent.fourth != 0 || parent.children != 0) return false;
            if (is_text(parent.name, "length", c))
                return MlirPlainClasses.ReadOnlyUse(parentId, c, Parents);
            int callId = Parent(parentId);
            var call = N(callId);
            return call.kind == NodeKind.Call && call.left == parentId && call.right == 0 &&
                call.third == 0 && call.fourth == 0 &&
                (MethodReceiver(call, "push", c) == read || MethodReceiver(call, "pop", c) == read ||
                    MethodReceiver(call, "join", c) == read);
        }
    }

    void ValidateCapturedStringForEach()
    {
        if (capturedStringForEachCandidates.Keys.Any(argument => !StringArrayForEachCalls.ContainsKey(argument)) ||
            capturedStringForEachCandidates.Values.SelectMany(symbols => symbols)
                .Any(symbol => !MutableNullableStringLocals.Contains(symbol)))
            throw new MlirTypedRejectionException(
                "Dynamic code is disabled. A captured nullable string needs a proved direct callback.");
    }
}
