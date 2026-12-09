using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, Node> TypedMicrotaskCalls = [];
    internal readonly HashSet<int> TypedMicrotaskCallbacks = [];

    void PlanTypedMicrotasks(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var calls = ids.Where(id => N(id) is
            { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0, children: not 0 } call &&
            N(call.left) is { kind: NodeKind.BuiltinNamespace } target &&
            is_text(get_token(target.token, c).text, "queueMicrotask", c)).ToArray();
        if (calls.Length == 0) return;
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        foreach (int id in calls)
        {
            var call = N(id);
            int parent = Parents.at(id);
            if (parent == 0 || incoming[id] != 1 || N(parent) is not { kind: NodeKind.Expression } statement ||
                statement.left != id || incoming[call.children] != 1 ||
                N(call.children) is not { kind: NodeKind.FunctionValue, left: not 0, symbol: not 0, constant: false,
                    next: 0, right: 0, third: 0, fourth: 0, children: 0 } callback ||
                !is_text(get_token(callback.token, c).text, "arrow function", c) ||
                values[callback.symbol].Count() != 1 || names.Contains(callback.symbol) ||
                get_symbol(callback.symbol, c).function != callback.left ||
                N(callback.left) is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, internal_continuation: false } function) continue;
            TypedMicrotaskCalls.Add(id, function);
            TypedMicrotaskCallbacks.Add(function.symbol);
        }
    }
}

internal sealed partial class MlirFrontend
{
    const string MicrotaskActionType = "!tsnet.clr_delegate<() -> ()>";

    sealed partial class Body
    {
        Value EnqueueMicrotask(Node callback)
        {
            var action = Instruction(
                $"\"tsnet.clr_delegate\"() {{callee = @{owner.FunctionName(callback)}}} : () -> {MicrotaskActionType}",
                MicrotaskActionType);
            Effect("__tsnet_typed_microtask_enqueue", action);
            return new("", "void");
        }
    }
}
