using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> NumberPromiseConstructors = [];
    internal readonly Dictionary<int, int> NumberPromiseExecutors = [];
    internal readonly HashSet<int> NumberResolverBindings = [];
    internal readonly HashSet<int> NumberResolverParameters = [];
    internal readonly HashSet<int> NumberResolverCalls = [];

    void PlanPromiseExecutors(Compiler c, IEnumerable<int> constructors, ILookup<int, int> functions, ILookup<int, int> names)
    {
        Node N(int id) => get_node(id, c);
        int Owner(int id) => scalar_owner(id, Parents, c);
        bool TokenIs(Node node, string text) => is_text(get_token(node.token, c).text, text, c);
        var declarations = Declarations.GroupBy(pair => pair.Value.Storage.symbol).ToDictionary(group => group.Key, group => group.ToArray());

        bool ResolverCall(int reference, int function, HashSet<int> calls)
        {
            int id = Parents.at(reference);
            if (id == 0 || Owner(reference) != function) return false;
            var call = N(id);
            if (call.kind != NodeKind.Call || call.left != reference || call.children == 0) return false;
            var argument = N(call.children);
            if (argument.kind == NodeKind.Spread || argument.next != 0 || get_type(argument.type, c).kind != TypeKind.Number)
                return false;
            var parent = N(Parents.at(id));
            if (parent.kind != NodeKind.Expression && !(parent.kind == NodeKind.Return && parent.left == id))
                return false;
            return calls.Add(id);
        }

        foreach (int id in constructors)
        {
            var constructor = N(id);
            if (constructor.children == 0) continue;
            var executor = N(constructor.children);
            if (executor.kind != NodeKind.FunctionValue || executor.left == 0 || executor.next != 0 || executor.constant ||
                executor.right != 0 || executor.third != 0 || executor.fourth != 0 || executor.children != 0 ||
                functions[executor.symbol].Count() != 1 || names.Contains(executor.symbol) ||
                executor.left != get_symbol(executor.symbol, c).function) continue;
            var fn = N(executor.left);
            if (fn.kind != NodeKind.Function || fn.left == 0 || fn.right != 0 || fn.third != 0 || fn.fourth != 0 ||
                fn.children == 0 || fn.internal_continuation) continue;
            var resolve = N(fn.children);
            if (resolve.kind != NodeKind.Variable || resolve.next != 0 || !OrdinaryForwardingParameter(resolve)) continue;

            int saved = 0;
            var writes = new HashSet<int>();
            var calls = new HashSet<int>();
            bool ResolverUse(int reference)
            {
                if (ResolverCall(reference, executor.left, calls)) return true;
                int parent = Parents.at(reference);
                if (parent == 0 || Owner(reference) != executor.left) return false;
                var assignment = N(parent);
                if (assignment.kind != NodeKind.Assign || assignment.right != reference || !TokenIs(assignment, "=") ||
                    assignment.left == 0 || N(Parents.at(parent)).kind != NodeKind.Expression) return false;
                var left = N(assignment.left);
                if (left.kind != NodeKind.Name || left.symbol == 0 || left.symbol == resolve.symbol ||
                    saved != 0 && saved != left.symbol) return false;
                saved = left.symbol;
                return writes.Add(assignment.left);
            }
            if (!names[resolve.symbol].All(ResolverUse)) continue;
            if (saved != 0)
            {
                if (!declarations.TryGetValue(saved, out var bindings) || bindings.Length != 1 ||
                    !Captured.Contains(saved) || NumberResolverBindings.Contains(saved)) continue;
                var (declarationId, binding) = bindings[0];
                var source = binding.Source;
                int function = Owner(declarationId);
                if (function == 0 || Owner(id) != function || N(function).left != binding.Scope ||
                    binding.IsVar || binding.IsParameter || source.kind != NodeKind.Variable || source.constant ||
                    source.left == 0 || N(source.left).kind != NodeKind.Undefined || !N(source.left).constant ||
                    !TokenIs(N(source.left), "undefined") ||
                    !names[saved].All(reference => writes.Contains(reference) || ResolverCall(reference, function, calls))) continue;
            }
            if (calls.Count == 0) continue;
            NumberPromiseConstructors.Add(id);
            NumberPromiseExecutors.Add(executor.symbol, saved);
            NumberResolverParameters.Add(resolve.symbol);
            NumberResolverCalls.UnionWith(calls);
            if (saved != 0)
            {
                NumberResolverBindings.Add(saved);
                Captured.Remove(saved);
            }
        }
    }
}
