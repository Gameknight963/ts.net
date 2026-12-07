using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> NumberPromiseResolves = [];
    internal readonly HashSet<int> NumberPromiseThens = [];
    internal readonly HashSet<int> NumberPromiseBindings = [];
    internal readonly HashSet<int> NumberPromiseHandlers = [];

    void PlanTypedPromises(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var sites = ids.Where(id => N(id).kind == NodeKind.Call && N(id).left != 0 &&
            N(N(id).left) is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0 } member &&
            (is_text(member.name, "then", c) || is_text(member.name, "resolve", c))).ToArray();
        var constructors = ids.Where(id => N(id).kind == NodeKind.Construct && N(id).left != 0 &&
            N(N(id).left) is { kind: NodeKind.BuiltinNamespace } target &&
            is_text(get_token(target.token, c).text, "Promise", c)).ToArray();
        if (sites.Length == 0 && constructors.Length == 0) return;
        var functions = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (constructors.Length != 0) PlanPromiseExecutors(c, constructors, functions, names);
        if (sites.Length == 0) return;
        var locals = Declarations.Values.GroupBy(binding => binding.Storage.symbol)
            .Where(group => group.Count() == 1).Select(group => group.Single())
            .Where(binding => !binding.IsParameter && !binding.IsVar && binding.Source.kind == NodeKind.Variable &&
                binding.Source.constant && binding.Source.left != 0 && !Captured.Contains(binding.Storage.symbol) &&
                !StaticBindings.ContainsKey(binding.Storage.symbol)).ToArray();

        bool NumericHandler(Node value)
        {
            if (value.kind != NodeKind.FunctionValue || value.symbol == 0 || value.left == 0 || value.constant ||
                value.right != 0 || value.third != 0 || value.fourth != 0 || value.children != 0 ||
                functions[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                value.left != get_symbol(value.symbol, c).function) return false;
            var fn = N(value.left);
            if (fn.kind != NodeKind.Function || fn.symbol != value.symbol || fn.left == 0 || fn.right != 0 ||
                fn.third != 0 || fn.fourth != 0 || fn.children == 0 || fn.internal_continuation ||
                get_type(fn.type, c).kind != TypeKind.Number) return false;
            var parameter = N(fn.children);
            return parameter.kind == NodeKind.Variable && parameter.next == 0 && OrdinaryForwardingParameter(parameter) &&
                get_type(parameter.type, c).kind == TypeKind.Number;
        }

        bool NumericPromise(int id) => NumberPromiseConstructors.Contains(id) || NumberPromiseResolves.Contains(id) || NumberPromiseThens.Contains(id) ||
            N(id).kind == NodeKind.Name && NumberPromiseBindings.Contains(N(id).symbol);
        bool changed;
        do
        {
            changed = false;
            foreach (int id in sites)
            {
                if (NumberPromiseResolves.Contains(id) || NumberPromiseThens.Contains(id)) continue;
                var call = N(id);
                if (call.children == 0 || N(call.children).next != 0 || N(call.children).kind == NodeKind.Spread) continue;
                var member = N(call.left);
                var receiver = N(member.left);
                var argument = N(call.children);
                if (is_text(member.name, "resolve", c) && receiver.kind == NodeKind.BuiltinNamespace &&
                    is_text(get_token(receiver.token, c).text, "Promise", c) &&
                    get_type(argument.type, c).kind == TypeKind.Number)
                {
                    NumberPromiseResolves.Add(id);
                    changed = true;
                }
                else if (is_text(member.name, "then", c) && NumericPromise(member.left) && NumericHandler(argument))
                {
                    NumberPromiseThens.Add(id);
                    NumberPromiseHandlers.Add(argument.symbol);
                    changed = true;
                }
            }
            foreach (var binding in locals)
                if (NumericPromise(binding.Source.left))
                    changed |= NumberPromiseBindings.Add(binding.Storage.symbol);
        } while (changed);
    }
}
