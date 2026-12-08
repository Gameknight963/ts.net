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
            Plan(declaration.left, declaration.next, declaration.symbol);
        }
        foreach (int literal in captures.PlainClasses.ListLiterals.Keys)
        {
            int assignment = captures.Parents.at(literal);
            if (assignment == 0 || N(assignment) is not { kind: NodeKind.Assign, left: not 0 } update ||
                update.right != literal || N(update.left) is not { kind: NodeKind.Name } binding ||
                !captures.PlainClasses.ModuleLists.Contains(binding.symbol)) continue;
            int statement = captures.Parents.at(assignment);
            if (statement != 0 && N(statement) is { kind: NodeKind.Expression } expression && expression.left == assignment)
                Plan(literal, expression.next, binding.symbol);
        }

        void Plan(int literal, int loopId, int symbol)
        {
            if (!(captures.PlainClasses.ListLiterals.ContainsKey(literal) ||
                captures.ClosureListLiterals.Contains(literal) || captures.NumberPromiseListLiterals.Contains(literal)) ||
                N(literal).children != 0 ||
                !(integerLoops.ContainsKey(loopId) || captures.SnapshotLoopCounters.ContainsKey(loopId)))
                return;

            var loop = N(loopId);
            var bound = N(N(loop.right).right);
            var start = N(N(il_loop_binding(loopId, compiler)).left);
            if (bound.kind != NodeKind.Number || start.kind != NodeKind.Number) return;
            double lower = number(get_token(start.token, compiler).text, compiler);
            double upper = number(get_token(bound.token, compiler).text, compiler);
            if (!(lower >= 0 && upper <= int.MaxValue && lower < upper) ||
                lower != Math.Truncate(lower) || upper != Math.Truncate(upper)) return;
            long iterations = (long)upper - (long)lower;
            if (iterations > maxCapacity) return;

            var body = N(loop.fourth);
            var statement = body.kind == NodeKind.Block ? N(body.children) : body;
            int callId = statement.left;
            if (statement.kind != NodeKind.Expression || statement.next != 0 ||
                !(captures.PlainClasses.ListPushes.Contains(callId) || captures.ClosureListPushes.Contains(callId) ||
                  captures.NumberPromiseListPushes.Contains(callId))) return;
            var call = N(callId);
            var receiver = N(N(call.left).left);
            if (receiver.kind != NodeKind.Name || receiver.symbol != symbol) return;

            long arguments = 0;
            for (int argument = call.children; argument != 0; argument = N(argument).next) arguments++;
            long capacity = iterations * arguments;
            if (capacity is > 0 and <= maxCapacity) clrListCapacities.TryAdd(literal, (int)capacity);
        }
    }
}
