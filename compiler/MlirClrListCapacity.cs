using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    readonly Dictionary<int, int> clrListCapacities = [];

    void PlanClrListCapacities()
    {
        if (!NoDynamic) return;
        Node N(int id) => get_node(id, compiler);
        const int maxCapacity = 1 << 20;
        foreach (var binding in captures.Declarations.Values)
        {
            var declaration = binding.Source;
            int literal = declaration.left, loopId = declaration.next;
            if (!(captures.PlainClasses.ListLiterals.ContainsKey(literal) ||
                captures.ClosureListLiterals.Contains(literal) || captures.NumberPromiseListLiterals.Contains(literal)) ||
                N(literal).children != 0 ||
                !(integerLoops.ContainsKey(loopId) || captures.SnapshotLoopCounters.ContainsKey(loopId)))
                continue;

            var loop = N(loopId);
            var bound = N(N(loop.right).right);
            var start = N(N(il_loop_binding(loopId, compiler)).left);
            if (bound.kind != NodeKind.Number || start.kind != NodeKind.Number) continue;
            double lower = number(get_token(start.token, compiler).text, compiler);
            double upper = number(get_token(bound.token, compiler).text, compiler);
            if (!(lower >= 0 && upper <= int.MaxValue && lower < upper) ||
                lower != Math.Truncate(lower) || upper != Math.Truncate(upper)) continue;
            long iterations = (long)upper - (long)lower;
            if (iterations > maxCapacity) continue;

            var body = N(loop.fourth);
            var statement = body.kind == NodeKind.Block ? N(body.children) : body;
            int callId = statement.left;
            if (statement.kind != NodeKind.Expression || statement.next != 0 ||
                !(captures.PlainClasses.ListPushes.Contains(callId) || captures.ClosureListPushes.Contains(callId) ||
                  captures.NumberPromiseListPushes.Contains(callId))) continue;
            var call = N(callId);
            var receiver = N(N(call.left).left);
            if (receiver.kind != NodeKind.Name || receiver.symbol != declaration.symbol) continue;

            long arguments = 0;
            for (int argument = call.children; argument != 0; argument = N(argument).next) arguments++;
            long capacity = iterations * arguments;
            if (capacity is > 0 and <= maxCapacity) clrListCapacities.TryAdd(literal, (int)capacity);
        }
    }
}
