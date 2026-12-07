using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> NumberPromiseResolves = [];
    internal readonly HashSet<int> NumberPromiseThens = [];
    internal readonly HashSet<int> NumberPromiseBindings = [];
    internal readonly HashSet<int> NumberPromiseHandlers = [];
    internal readonly HashSet<int> NumberPromiseAll = [];
    internal readonly HashSet<int> NumberArrayPromiseThens = [];
    internal readonly HashSet<int> NumberArrayPromiseBindings = [];
    internal readonly HashSet<int> NumberArrayPromiseParameters = [];
    internal readonly HashSet<int> NumberPromiseLists = [];
    internal readonly HashSet<int> NumberPromiseListLiterals = [];
    internal readonly HashSet<int> NumberPromiseListPushes = [];
    internal readonly HashSet<int> NumberPromiseListLengths = [];
    internal readonly HashSet<int> NumberPromiseReturns = [];
    internal readonly HashSet<int> NumberPromiseDiscardedThens = [];
    internal readonly HashSet<int> NumberPromiseDiscardedHandlers = [];

    void PlanTypedPromises(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        bool BuiltinPromise(Node node) => node.kind == NodeKind.BuiltinNamespace &&
            is_text(get_token(node.token, c).text, "Promise", c);
        bool StaticAll(Node node) => node.kind == NodeKind.Call && node.left != 0 &&
            N(node.left) is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0 } target &&
            is_text(target.name, "all", c) && BuiltinPromise(N(target.left));
        var ids = Enumerable.Range(1, c.node_store.count());
        var sites = ids.Where(id => N(id).kind == NodeKind.Call && N(id).left != 0 &&
            N(N(id).left) is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0 } member &&
            (is_text(member.name, "then", c) || is_text(member.name, "resolve", c) || StaticAll(N(id)))).ToArray();
        var constructors = ids.Where(id => N(id).kind == NodeKind.Construct && N(id).left != 0 &&
            BuiltinPromise(N(N(id).left))).ToArray();
        if (sites.Length == 0 && constructors.Length == 0) return;
        var functions = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (constructors.Length != 0) PlanPromiseExecutors(c, constructors, functions, names);
        if (sites.Length == 0) return;
        var returns = ids.Where(id => N(id).kind == NodeKind.Return)
            .ToLookup(id => scalar_owner(id, Parents, c));
        var locals = Declarations.Values.GroupBy(binding => binding.Storage.symbol)
            .Where(group => group.Count() == 1).Select(group => group.Single())
            .Where(binding => !binding.IsParameter && !binding.IsVar && binding.Source.kind == NodeKind.Variable &&
                binding.Source.constant && binding.Source.left != 0 && !Captured.Contains(binding.Storage.symbol) &&
                !StaticBindings.ContainsKey(binding.Storage.symbol)).ToArray();

        bool ConsoleLog(Node call)
        {
            if (call.kind != NodeKind.Call || call.left == 0) return false;
            var member = N(call.left);
            if (member.kind != NodeKind.Property || member.left == 0 || member.right != 0 || member.fourth != 0 ||
                !is_text(member.name, "log", c)) return false;
            var receiver = N(member.left);
            return (receiver.kind == NodeKind.BuiltinNamespace || receiver.kind == NodeKind.Name && receiver.symbol == 0) &&
                is_text(get_token(receiver.token, c).text, "console", c);
        }

        bool NumericHandler(Node value, bool array, bool discarded = false)
        {
            if (value.kind != NodeKind.FunctionValue || value.symbol == 0 || value.left == 0 || value.constant ||
                value.right != 0 || value.third != 0 || value.fourth != 0 || value.children != 0 ||
                functions[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                value.left != get_symbol(value.symbol, c).function) return false;
            var fn = N(value.left);
            if (fn.kind != NodeKind.Function || fn.symbol != value.symbol || fn.left == 0 || fn.right != 0 ||
                fn.third != 0 || fn.fourth != 0 || fn.children == 0 || fn.internal_continuation) return false;
            if (discarded)
            {
                if (returns[value.left].Any(id => N(id).left != 0 && N(N(id).left).kind != NodeKind.Undefined &&
                    !ConsoleLog(N(N(id).left)))) return false;
            }
            else if (get_type(fn.type, c).kind != TypeKind.Number) return false;
            var parameter = N(fn.children);
            if (parameter.kind != NodeKind.Variable || parameter.next != 0 || !OrdinaryForwardingParameter(parameter)) return false;
            var type = get_type(parameter.type, c);
            return array ? type.kind == TypeKind.Array && type.element != 0 && get_type(type.element, c).kind == TypeKind.Number :
                type.kind == TypeKind.Number;
        }

        bool NumericPromise(int id)
        {
            if (NumberPromiseConstructors.Contains(id) || NumberPromiseResolves.Contains(id) ||
                NumberPromiseThens.Contains(id) || NumberArrayPromiseThens.Contains(id)) return true;
            var node = N(id);
            return node.kind == NodeKind.Name && NumberPromiseBindings.Contains(node.symbol) ||
                node.kind == NodeKind.Call && node.left != 0 && N(node.left) is { kind: NodeKind.Name } target &&
                NumberPromiseReturns.Contains(target.symbol);
        }

        bool ReturnsOnEveryPath(int id)
        {
            var node = N(id);
            if (node.kind == NodeKind.Return) return true;
            if (node.kind == NodeKind.If)
                return node.third != 0 && ReturnsOnEveryPath(node.right) && ReturnsOnEveryPath(node.third);
            if (node.kind != NodeKind.Block) return false;
            for (int child = node.children; child != 0; child = N(child).next)
                if (ReturnsOnEveryPath(child)) return true;
            return false;
        }
        var returning = RootFunctions.Values.Where(fn => fn.left != 0 && fn.right == 0 && fn.fourth == 0 &&
            !Captured.Contains(fn.symbol) && !WrittenFunctions.Contains(fn.symbol) && ReturnsOnEveryPath(fn.left))
            .Select(fn => (fn.symbol, Sites: returns[get_symbol(fn.symbol, c).function].Select(id => N(id).left).ToArray()))
            .Where(fn => fn.Sites.Length != 0 && fn.Sites.All(id => id != 0)).ToArray();
        bool NumberArrayPromise(int id) => NumberPromiseAll.Contains(id) ||
            N(id).kind == NodeKind.Name && NumberArrayPromiseBindings.Contains(N(id).symbol);
        bool PromiseItems(int id)
        {
            for (; id != 0; id = N(id).next)
                if (!NumericPromise(id)) return false;
            return true;
        }

        bool SelectPromiseList(MlirLexicalBinding binding)
        {
            int symbol = binding.Storage.symbol;
            int literal = binding.Source.left;
            if (NumberPromiseLists.Contains(symbol) || TypedArrayBindings.ContainsKey(symbol) ||
                N(literal).kind != NodeKind.Array || !PromiseItems(N(literal).children)) return false;
            bool combined = false;
            var pushes = new List<int>();
            var lengths = new List<int>();
            foreach (int reference in names[symbol])
            {
                int memberId = Parents.at(reference);
                var member = N(memberId);
                if (StaticAll(member) && member.children == reference && N(reference).next == 0)
                {
                    combined = true;
                    continue;
                }
                if (member.kind != NodeKind.Property || member.left != reference || member.right != 0 ||
                    member.third != 0 || member.fourth != 0) return false;
                int callId = Parents.at(memberId);
                var call = N(callId);
                if (is_text(member.name, "push", c) && call.kind == NodeKind.Call && call.left == memberId && PromiseItems(call.children))
                    pushes.Add(callId);
                else if (is_text(member.name, "length", c) && call.kind is NodeKind.Binary or NodeKind.Return)
                    lengths.Add(memberId);
                else return false;
            }
            if (!combined) return false;
            NumberPromiseLists.Add(symbol);
            NumberPromiseListLiterals.Add(literal);
            NumberPromiseListPushes.UnionWith(pushes);
            NumberPromiseListLengths.UnionWith(lengths);
            return true;
        }

        bool changed;
        do
        {
            changed = false;
            foreach (int id in sites)
            {
                if (NumericPromise(id) || NumberArrayPromise(id) || NumberPromiseDiscardedThens.Contains(id)) continue;
                var call = N(id);
                if (call.children == 0 || N(call.children).next != 0 || N(call.children).kind == NodeKind.Spread) continue;
                var member = N(call.left);
                var receiver = N(member.left);
                var argument = N(call.children);
                if (is_text(member.name, "resolve", c) && BuiltinPromise(receiver) &&
                    get_type(argument.type, c).kind == TypeKind.Number)
                {
                    NumberPromiseResolves.Add(id);
                    changed = true;
                }
                else if (StaticAll(call) &&
                    (argument.kind == NodeKind.Name && NumberPromiseLists.Contains(argument.symbol) ||
                     argument.kind == NodeKind.Array && PromiseItems(argument.children)))
                {
                    NumberPromiseAll.Add(id);
                    if (argument.kind == NodeKind.Array) NumberPromiseListLiterals.Add(call.children);
                    changed = true;
                }
                else if (is_text(member.name, "then", c) && NumericPromise(member.left) && NumericHandler(argument, array: false))
                {
                    NumberPromiseThens.Add(id);
                    NumberPromiseHandlers.Add(argument.symbol);
                    changed = true;
                }
                else if (is_text(member.name, "then", c) && NumberArrayPromise(member.left) && NumericHandler(argument, array: true))
                {
                    NumberArrayPromiseThens.Add(id);
                    NumberPromiseHandlers.Add(argument.symbol);
                    NumberArrayPromiseParameters.Add(N(N(argument.left).children).symbol);
                    changed = true;
                }
                else if (is_text(member.name, "then", c) && NumericPromise(member.left) &&
                    N(Parents.at(id)) is { kind: NodeKind.Expression } statement && statement.left == id &&
                    NumericHandler(argument, array: false, discarded: true))
                {
                    NumberPromiseDiscardedThens.Add(id);
                    NumberPromiseHandlers.Add(argument.symbol);
                    NumberPromiseDiscardedHandlers.Add(argument.symbol);
                    changed = true;
                }
            }
            foreach (var binding in locals)
            {
                if (NumericPromise(binding.Source.left))
                    changed |= NumberPromiseBindings.Add(binding.Storage.symbol);
                else if (NumberArrayPromise(binding.Source.left))
                    changed |= NumberArrayPromiseBindings.Add(binding.Storage.symbol);
                else if (get_type(binding.Storage.type, c).kind == TypeKind.Array)
                    changed |= SelectPromiseList(binding);
            }
            foreach (var fn in returning)
                if (fn.Sites.All(NumericPromise)) changed |= NumberPromiseReturns.Add(fn.symbol);
        } while (changed);
    }
}
