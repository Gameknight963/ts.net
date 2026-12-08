using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal sealed record TypedClosure(int Expression, int CaptureRead, int Parameter = 0, bool NullableCapture = false,
        bool DirectCalls = false);
    internal readonly Dictionary<int, TypedClosure> TypedClosures = [];
    internal readonly HashSet<int> ClosureLists = [];
    internal readonly HashSet<int> ClosureListLiterals = [];
    internal readonly HashSet<int> ClosureListLengths = [];
    internal readonly HashSet<int> ClosureListPushes = [];
    internal readonly HashSet<int> ClosureListCalls = [];

    void PlanTypedClosures(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        var locals = Declarations.Values.Where(binding => binding.Scope > 0 && !binding.IsParameter && !binding.IsVar &&
            binding.Source.kind == NodeKind.Variable && binding.Source.constant && binding.Source.left != 0 &&
            N(binding.Source.left).kind == NodeKind.Array && !Captured.Contains(binding.Storage.symbol) &&
            get_type(binding.Storage.type, c).kind == TypeKind.Array).ToArray();
        if (locals.Length == 0) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var functions = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);

        bool CollectItems(int first, Dictionary<int, TypedClosure> selected)
        {
            for (int id = first; id != 0; id = N(id).next)
            {
                var value = N(id);
                if (value.kind != NodeKind.FunctionValue || value.symbol == 0 || value.left == 0 || value.constant ||
                    value.right != 0 || value.third != 0 || value.fourth != 0 || value.children != 0 ||
                    functions[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                    value.left != get_symbol(value.symbol, c).function) return false;
                var function = N(value.left);
                if (function.kind != NodeKind.Function || function.symbol != value.symbol || function.left == 0 ||
                    function.right != 0 || function.third != 0 || function.fourth != 0 || function.children != 0 ||
                    function.internal_continuation || get_type(function.type, c).kind != TypeKind.Number) return false;
                TypedClosure closure;
                if (LoopClosureSnapshots.TryGetValue(value.symbol, out var snapshot))
                {
                    if (snapshot.Parameter != 0) return false;
                    closure = new(snapshot.Expression, snapshot.CounterRead);
                }
                else
                {
                    var body = N(function.left);
                    if (body.kind == NodeKind.Block)
                    {
                        if (body.children == 0) return false;
                        body = N(body.children);
                    }
                    int budget = 64;
                    if (body.kind != NodeKind.Return || body.next != 0 ||
                        !scalar_numeric_expression(body.left, _ => false, c, ref budget)) return false;
                    closure = new(body.left, 0);
                }
                if (!selected.TryAdd(value.symbol, closure)) return false;
            }
            return true;
        }

        foreach (var binding in locals)
        {
            int literal = binding.Source.left, symbol = binding.Storage.symbol;
            if (declarations[symbol].Count() != 1) continue;
            var selected = new Dictionary<int, TypedClosure>();
            if (!CollectItems(N(literal).children, selected)) continue;
            var lengths = new List<int>();
            var pushes = new List<int>();
            var calls = new List<int>();
            bool SupportedUse(int reference)
            {
                int memberId = Parents.at(reference);
                if (memberId == 0) return false;
                var member = N(memberId);
                if (member.left != reference || member.third != 0 || member.fourth != 0) return false;
                int callId = Parents.at(memberId);
                var call = callId == 0 ? default : N(callId);
                bool directCall = call.kind == NodeKind.Call && call.left == memberId;
                if (member.kind == NodeKind.Index && directCall && member.right != 0 && call.children == 0 &&
                    get_type(N(member.right).type, c).kind == TypeKind.Number)
                {
                    calls.Add(callId);
                    return true;
                }
                if (member.kind != NodeKind.Property || member.right != 0) return false;
                if (is_text(member.name, "push", c) && directCall && CollectItems(call.children, selected))
                {
                    pushes.Add(callId);
                    return true;
                }
                if (!is_text(member.name, "length", c) || directCall ||
                    call.kind == NodeKind.Destructure || call.left == memberId &&
                    (call.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForOf or NodeKind.ForIn ||
                     call.kind == NodeKind.Unary && is_text(get_token(call.token, c).text, "delete", c))) return false;
                lengths.Add(memberId);
                return true;
            }
            if (!names[symbol].All(SupportedUse) || selected.Count == 0) continue;
            ClosureLists.Add(symbol);
            ClosureListLiterals.Add(literal);
            ClosureListLengths.UnionWith(lengths);
            ClosureListPushes.UnionWith(pushes);
            ClosureListCalls.UnionWith(calls);
            foreach (var (function, closure) in selected) TypedClosures.Add(function, closure);
        }
    }
}
