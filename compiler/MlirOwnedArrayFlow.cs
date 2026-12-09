using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal static bool PlainAssignment(Node node, Compiler c) =>
        node is { kind: NodeKind.Assign, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
        is_text(get_token(node.token, c).text, "=", c);

    internal bool ReadsHaveValue(int declaration, bool initializer, HashSet<int> reads, HashSet<int> writes, Compiler c, int[] incoming,
        int parameterBody = 0, Func<int, bool?> presenceOnTrue = null, HashSet<int> clears = null)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int block = parameterBody == 0 ? Parents.at(declaration) : parameterBody;
        while (parameterBody == 0 && N(block) is { kind: NodeKind.Block, name: 0 }) block = Parents.at(block);
        if (N(block).kind != NodeKind.Block) return false;
        if (!reads.Concat(writes).All(InBlock) || clears != null && !clears.All(InBlock)) return false;

        var canClear = new HashSet<int>();
        if (clears != null)
            foreach (int clear in clears)
                for (int id = clear; id != block && canClear.Add(id); id = Parents.at(id)) { }

        bool declared = parameterBody != 0;
        bool assigned = declared && initializer;
        return Walk(block, ref assigned);

        bool InBlock(int id)
        {
            for (int parent = Parents.at(id); parent != 0; parent = Parents.at(parent))
            {
                if (parent == block) return true;
                if (N(parent).kind == NodeKind.Function) return false;
            }
            return false;
        }

        bool Walk(int id, ref bool assigned)
        {
            if (id == 0) return true;
            var node = N(id);
            if (id == declaration)
            {
                if (!ReadsAreAssigned(node.left, assigned)) return false;
                declared = true;
                assigned = initializer;
                return true;
            }
            if (node.kind == NodeKind.Block)
            {
                for (int child = node.children; child != 0; child = N(child).next)
                    if (!Walk(child, ref assigned)) return false;
                return true;
            }
            if (node.kind == NodeKind.If)
            {
                if (!ReadsAreAssigned(node.left, assigned)) return false;
                bool? present = presenceOnTrue?.Invoke(node.left);
                var yes = assigned || present == true;
                var no = assigned || present == false;
                if (!Walk(node.right, ref yes) || !Walk(node.third, ref no)) return false;
                assigned = presenceOnTrue == null ? yes && no :
                    (yes || MlirPlainClasses.AlwaysLeavesBranch(node.right, c, includeJumps: clears != null)) &&
                    (no || MlirPlainClasses.AlwaysLeavesBranch(node.third, c, includeJumps: clears != null));
                return true;
            }
            if (node.kind == NodeKind.Expression) return WalkExpression(node.left, ref assigned);
            if (clears != null && node.kind is NodeKind.While or NodeKind.Do or NodeKind.For)
            {
                int test = node.kind == NodeKind.For ? node.right : node.left;
                if (node.kind == NodeKind.For && !ReadsAreAssigned(node.left, assigned)) return false;
                bool head = assigned && !canClear.Contains(id);
                if (!ReadsAreAssigned(test, head)) return false;
                bool body = head || node.kind != NodeKind.Do && presenceOnTrue?.Invoke(test) == true;
                if (!Walk(node.kind == NodeKind.For ? node.fourth : node.right, ref body)) return false;
                // A continue can reach the update without the body's last write.
                if (node.kind == NodeKind.For && !ReadsAreAssigned(node.third, head)) return false;
                assigned = head;
                return true;
            }
            // Writes in an opaque region cannot establish a fact outside it.
            if (canClear.Contains(id)) assigned = false;
            return ReadsAreAssigned(id, assigned);
        }

        bool WalkExpression(int id, ref bool assigned)
        {
            bool clear = clears?.Contains(id) == true;
            if (clear || writes.Contains(id))
            {
                if (!declared || !ReadsAreAssigned(N(id).right, assigned)) return false;
                assigned = !clear;
                return true;
            }
            if (incoming[id] == 1 && PlainSequence(N(id)))
            {
                var sequence = N(id);
                return WalkExpression(sequence.left, ref assigned) && WalkExpression(sequence.right, ref assigned);
            }
            return ReadsAreAssigned(id, assigned);
        }

        bool ReadsAreAssigned(int id, bool assigned)
        {
            if (assigned || id == 0) return true;
            var pending = new Stack<int>();
            pending.Push(id);
            while (pending.TryPop(out int current))
            {
                if (current == 0) continue;
                if (reads.Contains(current) || !declared && writes.Contains(current)) return false;
                var node = N(current);
                if (node.kind is NodeKind.Function or NodeKind.FunctionValue or NodeKind.Break or NodeKind.Continue) continue;
                if (presenceOnTrue != null && node is { left: not 0, right: not 0, fourth: 0, children: 0 })
                {
                    if (node.kind == NodeKind.Conditional && node.third != 0)
                    {
                        var present = presenceOnTrue(node.left);
                        pending.Push(node.left);
                        if (present != true) pending.Push(node.right);
                        if (present != false) pending.Push(node.third);
                        continue;
                    }
                    if (node.kind == NodeKind.Binary && node.third == 0)
                    {
                        int token = get_token(node.token, c).text;
                        bool and = is_text(token, "&&", c);
                        if (and || is_text(token, "||", c))
                        {
                            pending.Push(node.left);
                            if (presenceOnTrue(node.left) != and) pending.Push(node.right);
                            continue;
                        }
                    }
                }
                pending.Push(node.left);
                pending.Push(node.right);
                pending.Push(node.third);
                pending.Push(node.fourth);
                for (int child = node.children; child != 0; child = N(child).next) pending.Push(child);
            }
            return true;
        }
    }

    static bool PlainSequence(Node node) => node is
        { kind: NodeKind.Sequence, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 };
}

internal sealed partial class MlirPlainClasses
{
    internal static bool AlwaysReturnsOrThrows(int id, Compiler c) => AlwaysLeavesBranch(id, c, includeJumps: false);

    internal static bool AlwaysLeavesBranch(int id, Compiler c, bool includeJumps)
    {
        if (id == 0) return false;
        var node = get_node(id, c);
        if (node.kind is NodeKind.Return or NodeKind.Throw) return true;
        // Only look through constructs that cannot catch an enclosing jump.
        if (includeJumps && node is { kind: NodeKind.Break or NodeKind.Continue, left: not 0 }) return true;
        if (node.kind == NodeKind.If)
            return AlwaysLeavesBranch(node.right, c, includeJumps) && AlwaysLeavesBranch(node.third, c, includeJumps);
        if (node.kind != NodeKind.Block) return false;
        int last = node.children;
        while (last != 0 && get_node(last, c).next != 0) last = get_node(last, c).next;
        return AlwaysLeavesBranch(last, c, includeJumps);
    }
}
