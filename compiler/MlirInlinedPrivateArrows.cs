using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, int> InlinedPrivateArrowCalls = [];
    internal readonly HashSet<int> InlinedPrivateArrowFunctions = [];
    readonly HashSet<int> inlinedPrivateArrowReads = [];

    void PlanInlinedPrivateArrows(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Owner(int id)
        {
            for (; id != 0; id = Parents.at(id))
                if (N(id).kind == NodeKind.Function) return id;
            return 0;
        }
        string Text(int id)
        {
            byte[] bytes = new byte[text_size(id, c)];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = text_byte(id, i, c);
            return System.Text.Encoding.UTF8.GetString(bytes);
        }
        string Op(Node node) => Text(get_token(node.token, c).text);
        int EnclosingClass(int id)
        {
            for (; id != 0; id = Parents.at(id))
                if (N(id).kind == NodeKind.ClassValue) return id;
            return 0;
        }
        bool StableModuleClass(int id)
        {
            if (id == 0) return false;
            for (int parent = Parents.at(id); parent != 0; parent = Parents.at(parent))
            {
                var node = N(parent);
                if (node.kind is NodeKind.If or NodeKind.For or NodeKind.ForOf or
                    NodeKind.ForIn or NodeKind.While or NodeKind.Do or NodeKind.Switch or NodeKind.Try)
                    return false;
                if (node.kind == NodeKind.Function)
                {
                    int value = Parents.at(parent), call = Parents.at(value);
                    if (N(value) is not { kind: NodeKind.FunctionValue, left: var function } || function != parent ||
                        N(call) is not { kind: NodeKind.Call, left: var target } || target != value ||
                        node.right != 0 || node.fourth != 0 || node.internal_continuation)
                        return false;
                    int symbol = node.symbol;
                    if (symbol != 0 && Enumerable.Range(1, c.node_store.count()).Any(read =>
                    {
                        if (N(read) is not { kind: NodeKind.Name, symbol: var reference } || reference != symbol)
                            return false;
                        for (int current = Parents.at(read); current != 0; current = Parents.at(current))
                            if (current == node.left) return true;
                        return false;
                    })) return false;
                }
            }
            return true;
        }

        // Inlining puts the private call back in the class method, where the
        // existing private-brand proof and direct-call lowering can handle it.
        // The arrow itself must remain local, with no observable function value.
        // A decorator can replace a private method even when the method body
        // and its source-level call look static.
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var node = N(id);
            if (node.kind == NodeKind.BuiltinNamespace && Op(node).StartsWith("__decorator", StringComparison.Ordinal))
                return;
        }

        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        var functionValues = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
            .ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        foreach (var (declarationId, binding) in Declarations)
        {
            if (binding.Scope == 0 || binding.IsVar || binding.IsParameter ||
                binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0,
                    right: 0, third: 0, fourth: 0 } source || incoming[declarationId] != 1)
                continue;
            int initializer = LocalFunctionInitializer(source, c);
            if (N(initializer) is not { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0,
                    right: 0, third: 0, fourth: 0, children: 0, constant: false } value ||
                functionValues[value.symbol].Count() != 1 || names[value.symbol].Any() ||
                get_symbol(value.symbol, c).function != value.left ||
                N(value.left) is not { kind: NodeKind.Function, symbol: not 0, children: 0,
                    right: 0, third: 0, fourth: 0, internal_continuation: false } arrow ||
                !Op(value).Equals("arrow function", StringComparison.Ordinal))
                continue;

            int expression = MlirPlainClasses.SoleReturn(arrow, c);
            if (N(expression) is not { kind: NodeKind.Call, left: not 0 } call ||
                N(call.left) is not { kind: NodeKind.Property, fourth: not 0, left: not 0 } target ||
                N(target.left) is not { kind: NodeKind.ResolveThis, constant: false } ||
                N(target.fourth) is not { kind: NodeKind.Name, symbol: not 0 } privateName)
                continue;

            int owner = Owner(declarationId), classId = EnclosingClass(owner);
            if (owner == 0 || !StableModuleClass(classId)) continue;
            Node method = default;
            for (int memberId = N(classId).children; memberId != 0; memberId = N(memberId).next)
            {
                var member = N(memberId);
                if (member.kind != NodeKind.Property || member.symbol != privateName.symbol ||
                    member.fourth == 0 || Op(N(member.fourth)) != "1") continue;
                int entry = scalar_field_function(member.left, c);
                if (entry != 0) method = N(entry);
                break;
            }
            if (method.kind != NodeKind.Function || method.right != 0 || method.internal_continuation ||
                method.fourth != 0 && Text(N(method.fourth).name) == "arguments receiver") continue;
            int arguments = call.children;
            bool validArguments = true;
            for (int parameter = method.children; parameter != 0; parameter = N(parameter).next)
            {
                if (N(parameter).left != 0 || N(parameter).right != 0 || N(parameter).third != 0 ||
                    arguments == 0 || N(arguments).kind == NodeKind.Spread)
                {
                    validArguments = false;
                    break;
                }
                arguments = N(arguments).next;
            }
            if (!validArguments || arguments != 0) continue;

            var sites = names[binding.Storage.symbol].ToArray();
            if (sites.Length == 0 || sites.Any(read =>
            {
                int invocation = Parents.at(read);
                return N(invocation) is not { kind: NodeKind.Call, left: var targetId, children: 0 } ||
                    targetId != read || Owner(invocation) != owner;
            })) continue;

            var thisArrowReads = Enumerable.Range(1, c.node_store.count()).Where(id =>
            {
                for (int current = Parents.at(id); current != 0; current = Parents.at(current))
                    if (current == arrow.left) return N(id).kind == NodeKind.Name;
                return false;
            }).ToArray();
            foreach (int callSite in sites.Select(Parents.at))
                InlinedPrivateArrowCalls.Add(callSite, expression);
            InlinedPrivateArrowFunctions.Add(arrow.symbol);
            ElidedLocalFunctionBindings.Add(binding.Storage.symbol);
            inlinedPrivateArrowReads.UnionWith(thisArrowReads);
        }
    }

    internal bool IsInlinedPrivateArrowRead(int node) => inlinedPrivateArrowReads.Contains(node);
}
