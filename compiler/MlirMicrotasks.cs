using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly record struct TypedScheduledCall(Node Callback, int ModuleAlias, int? TimeoutDelay);
    internal readonly Dictionary<int, TypedScheduledCall> TypedScheduledCalls = [];
    internal readonly HashSet<int> TypedScheduledCallbacks = [];
    internal readonly Dictionary<int, bool> TypedMicrotaskAliases = [];

    void PlanTypedScheduledCalls(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var calls = ids.Where(id => N(id) is { kind: NodeKind.Call, left: not 0 } call &&
            (IsQueue(N(call.left)) || IsTimeout(N(call.left)))).ToArray();
        var aliases = Declarations.Where(entry => !entry.Value.IsVar && !entry.Value.IsParameter &&
            entry.Value.Source is { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } source &&
            QueueInitializer(source.left, out _)).ToArray();
        if (calls.Length == 0 && aliases.Length == 0) return;
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        foreach (int id in calls)
        {
            var call = N(id);
            bool timeout = IsTimeout(N(call.left));
            if (!TryCallback(id, out var function, timeout)) continue;
            int? delay = timeout ? N(call.children).next : null;
            SelectCall(id, function, 0, delay);
        }

        if (aliases.Length == 0 || names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var nestedFunctions = ids.Where(id => N(id).kind == NodeKind.Function)
            .ToLookup(id => Parents.at(id) == 0 ? 0 : scalar_owner(Parents.at(id), Parents, c));
        foreach (var (declaration, alias) in aliases)
        {
            int symbol = alias.Storage.symbol;
            bool isModule = alias.Scope == 0;
            if (declarations[symbol].Count() != 1 || RootFunctions.ContainsKey(symbol) ||
                StaticBindings.ContainsKey(symbol) || (isModule ? !module.Contains(declaration) : Captured.Contains(symbol)) ||
                incoming[alias.Source.left] != 1 || !QueueInitializer(alias.Source.left, out int fallback)) continue;
            var dormant = new List<int>();
            if (fallback != 0 && !CollectFallback(fallback, dormant)) continue;
            var sites = new List<(int Call, Node Callback)>();
            bool valid = true;
            foreach (int reference in names[symbol])
            {
                int call = Parents.at(reference);
                if (call == 0 || N(call).left != reference || incoming[reference] != 1 ||
                    !TryCallback(call, out var function) ||
                    (!isModule && !BindingPrecedes(declaration, reference, incoming, c)))
                {
                    valid = false;
                    break;
                }
                sites.Add((call, function));
            }
            if (!valid) continue;
            TypedMicrotaskAliases.Add(symbol, isModule);
            Captured.Remove(symbol);
            PlainClasses.ErasedFunctions.UnionWith(dormant);
            foreach (var (call, function) in sites) SelectCall(call, function, isModule ? symbol : 0);
        }

        bool TryCallback(int id, out Node function, bool timeout = false)
        {
            function = default;
            var call = N(id);
            int parent = Parents.at(id);
            if (call is not { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0, children: not 0 } ||
                parent == 0 || incoming[id] != 1 || N(parent) is not { kind: NodeKind.Expression } statement ||
                statement.left != id || incoming[call.children] != 1 ||
                N(call.children) is not { kind: NodeKind.FunctionValue, left: not 0, symbol: not 0, constant: false,
                    right: 0, third: 0, fourth: 0, children: 0 } callback ||
                values[callback.symbol].Count() != 1 || names.Contains(callback.symbol) ||
                get_symbol(callback.symbol, c).function != callback.left ||
                N(callback.left) is not { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0,
                    children: 0, internal_continuation: false } body) return false;
            int form = get_token(callback.token, c).text;
            if (!(body.third == 0 && is_text(form, "arrow function", c)) &&
                !(timeout && is_text(form, "function", c) && N(body.third) is { kind: NodeKind.Undefined } prototype &&
                    is_text(get_token(prototype.token, c).text, "function prototype", c))) return false;
            if (callback.next != 0)
            {
                var delay = N(callback.next);
                if (!timeout || incoming[callback.next] != 1 || delay.next != 0 || delay.kind == NodeKind.Spread ||
                    delay.kind != NodeKind.Undefined && (delay.type == 0 || get_type(delay.type, c).kind != TypeKind.Number))
                    return false;
            }
            function = body;
            return true;
        }

        void SelectCall(int id, Node function, int moduleAlias, int? timeoutDelay = null)
        {
            TypedScheduledCalls.Add(id, new(function, moduleAlias, timeoutDelay));
            TypedScheduledCallbacks.Add(function.symbol);
        }

        bool QueueInitializer(int id, out int fallback)
        {
            fallback = 0;
            var initializer = N(id);
            if (IsQueue(initializer)) return true;
            if (initializer is not { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 } ||
                !IsQueue(N(initializer.right)) || !BuiltinFunctionTest(N(initializer.left), out var tested) ||
                !IsQueue(tested)) return false;
            // The runtime provides this native global as a read-only binding.
            fallback = initializer.third;
            return true;
        }

        bool CollectFallback(int id, List<int> dormant)
        {
            var node = N(id);
            if (incoming[id] != 1) return false;
            if (node is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 } &&
                BuiltinFunctionTest(N(node.left), out _))
                return CollectFallback(node.right, dormant) && CollectFallback(node.third, dormant);
            if (node is { kind: NodeKind.BuiltinNamespace or NodeKind.Name or NodeKind.Undefined or NodeKind.Number or
                NodeKind.String or NodeKind.Boolean or NodeKind.Null, left: 0, right: 0, third: 0, fourth: 0, children: 0 }) return true;
            if (node is not { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0,
                    constant: false } || incoming[node.left] != 1 || values[node.symbol].Count() != 1 ||
                names.Contains(node.symbol) || RootFunctions.ContainsKey(node.symbol) || nestedFunctions.Contains(node.left) ||
                Parents.at(node.left) != id || get_symbol(node.symbol, c).function != node.left ||
                N(node.left) is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                    internal_continuation: false } function || function.symbol != node.symbol) return false;
            dormant.Add(node.symbol);
            return true;
        }

        bool BuiltinFunctionTest(Node test, out Node builtin)
        {
            builtin = default;
            if (test is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 }) return false;
            int op = get_token(test.token, c).text;
            if (!is_text(op, "==", c) && !is_text(op, "===", c)) return false;
            return Matches(N(test.left), N(test.right), out builtin) || Matches(N(test.right), N(test.left), out builtin);

            bool Matches(Node kind, Node text, out Node target)
            {
                target = default;
                if (kind is not { kind: NodeKind.TypeOf, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                    text is not { kind: NodeKind.String, left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                    !is_text(get_token(text.token, c).text, "function", c)) return false;
                target = N(kind.left);
                return target is { kind: NodeKind.BuiltinNamespace, left: 0, right: 0, third: 0, fourth: 0, children: 0 };
            }
        }

        bool IsQueue(Node target) =>
            target is { kind: NodeKind.BuiltinNamespace, left: 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            is_text(get_token(target.token, c).text, "queueMicrotask", c);

        bool IsTimeout(Node target) =>
            target is { kind: NodeKind.BuiltinNamespace, left: 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            is_text(get_token(target.token, c).text, "setTimeout", c);
    }
}

internal sealed partial class MlirFrontend
{
    const string ScheduledActionType = "!tsnet.clr_delegate<() -> ()>";

    sealed partial class Body
    {
        Value EnqueueScheduledCall(MlirCapturePlan.TypedScheduledCall call, Node source)
        {
            if (call.ModuleAlias != 0)
                Line($"\"tsnet.static_check\"() {{slot = \"{call.ModuleAlias}\"}} : () -> ()");
            var action = Instruction(
                $"\"tsnet.clr_delegate\"() {{callee = @{owner.FunctionName(call.Callback)}}} : () -> {ScheduledActionType}",
                ScheduledActionType);
            if (call.TimeoutDelay is int delay)
                Effect("__tsnet_typed_timeout_enqueue", action, NumericValue(OptionalNumberOperand(delay, source, exact: true), source));
            else Effect("__tsnet_typed_microtask_enqueue", action);
            return new("", "void");
        }
    }
}
