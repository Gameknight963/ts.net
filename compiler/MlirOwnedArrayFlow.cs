using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal static bool PlainAssignment(Node node, Compiler c) =>
        node is { kind: NodeKind.Assign, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
        is_text(get_token(node.token, c).text, "=", c);

    internal bool ReadsHaveValue(int declaration, bool initializer, HashSet<int> reads, HashSet<int> writes, Compiler c, int[] incoming,
        int parameterBody = 0, Func<int, bool?> presenceOnTrue = null, HashSet<int> clears = null,
        Func<int, bool> guardRead = null, bool requiredOnExit = false, bool followKnownBranches = false,
        Func<int, (bool WhenTrue, bool WhenFalse)> assignedOnOutcome = null,
        IReadOnlySet<int> followedBranches = null)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int block = parameterBody == 0 ? Parents.at(declaration) : parameterBody;
        while (parameterBody == 0 && N(block) is { kind: NodeKind.Block, name: 0 }) block = Parents.at(block);
        bool isBlock = N(block).kind == NodeKind.Block;
        bool expressionBody = parameterBody != 0 && !isBlock;
        if (!isBlock && !expressionBody) return false;
        if (!reads.Concat(writes).All(InBlock) || clears != null && !clears.All(InBlock)) return false;

        var canClear = new HashSet<int>();
        var canClearOnBackEdge = new HashSet<int>();
        if (clears != null)
        {
            foreach (int clear in clears)
            {
                int exitedLoop = LoopExitedByClear(clear);
                for (int id = clear; id != block; id = Parents.at(id))
                {
                    canClear.Add(id);
                    if (id != exitedLoop && N(id).kind is NodeKind.While or NodeKind.Do or NodeKind.For)
                        canClearOnBackEdge.Add(id);
                }
            }
        }

        bool declared = parameterBody != 0;
        bool assigned = declared && initializer;
        bool walked = expressionBody ? WalkExpression(block, ref assigned) : Walk(block, ref assigned);
        return walked && (!requiredOnExit || assigned ||
            !expressionBody && MlirPlainClasses.AlwaysReturnsOrThrows(block, c));

        bool InBlock(int id)
        {
            if (id == block) return true;
            for (int parent = Parents.at(id); parent != 0; parent = Parents.at(parent))
            {
                if (parent == block) return true;
                if (N(parent).kind == NodeKind.Function) return false;
            }
            return false;
        }

        int LoopExitedByClear(int clear)
        {
            int expression = clear;
            int statement = Parents.at(expression);
            while (incoming[expression] == 1 && PlainSequence(N(statement)) &&
                   (N(statement).left == expression || N(statement).right == expression))
            {
                expression = statement;
                statement = Parents.at(expression);
            }
            var node = N(statement);
            if (incoming[expression] != 1 || incoming[statement] != 1 || node.kind != NodeKind.Expression ||
                node.left != expression || N(Parents.at(statement)).kind != NodeKind.Block ||
                incoming[node.next] != 1 ||
                N(node.next) is not { kind: NodeKind.Break, left: not 0 } jump) return 0;

            for (int child = statement, parent = Parents.at(child); parent != 0; child = parent, parent = Parents.at(child))
            {
                var enclosing = N(parent);
                if (parent == jump.left)
                    return enclosing.kind switch
                    {
                        NodeKind.While or NodeKind.Do when enclosing.right == child => parent,
                        NodeKind.For when enclosing.fourth == child => parent,
                        _ => 0
                    };
                if (enclosing.kind != NodeKind.Block &&
                    (enclosing.kind != NodeKind.If || enclosing.right != child && enclosing.third != child)) return 0;
            }
            return 0;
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
                if (followedBranches?.Contains(id) == true && KnownBranches.TryGetValue(id, out bool selected))
                    return ReadsAreAssigned(node.left, assigned) && Walk(selected ? node.right : node.third, ref assigned);
                if (followKnownBranches && KnownBranches.TryGetValue(id, out bool taken))
                    return Walk(taken ? node.right : node.third, ref assigned);
                int assignment = clears == null ? 0 : LastConjunct(node.left, c, incoming);
                if (clears?.Contains(assignment) == true)
                {
                    // The RHS reads the old value, but neither branch inherits its presence.
                    if (assignment != node.left && !ReadsAreAssigned(node.left, assigned) ||
                        !WalkExpression(assignment, ref assigned)) return false;
                }
                else if (!ReadsAreAssigned(node.left, assigned)) return false;
                bool? present = presenceOnTrue?.Invoke(node.left);
                var outcomes = assignedOnOutcome?.Invoke(node.left) ?? default;
                var yes = assigned || present == true || outcomes.WhenTrue;
                var no = assigned || present == false || outcomes.WhenFalse;
                if (!Walk(node.right, ref yes) || !Walk(node.third, ref no)) return false;
                assigned = presenceOnTrue == null && !requiredOnExit ? yes && no :
                    (yes || MlirPlainClasses.AlwaysLeavesBranch(node.right, c, includeJumps: clears != null)) &&
                    (no || MlirPlainClasses.AlwaysLeavesBranch(node.third, c, includeJumps: clears != null));
                return true;
            }
            if (node.kind == NodeKind.Expression) return WalkExpression(node.left, ref assigned);
            if (assignedOnOutcome != null && node.kind is NodeKind.While or NodeKind.Do or NodeKind.For)
            {
                bool counted = node.kind == NodeKind.For;
                int test = counted ? node.right : node.left;
                if (counted && !ReadsAreAssigned(node.left, assigned) || !ReadsAreAssigned(test, assigned)) return false;
                var outcomes = assignedOnOutcome(test);
                bool head = assigned || node.kind != NodeKind.Do && outcomes.WhenTrue;
                bool body = head;
                if (!Walk(counted ? node.fourth : node.right, ref body) ||
                    counted && !ReadsAreAssigned(node.third, head)) return false;
                // A break follows a true test, and normal exit follows a false test.
                // A do-while can break before running its test at all.
                assigned |= node.kind != NodeKind.Do && outcomes.WhenTrue && outcomes.WhenFalse;
                return true;
            }
            if (clears != null && node.kind is NodeKind.While or NodeKind.Do or NodeKind.For)
            {
                int test = node.kind == NodeKind.For ? node.right : node.left;
                if (node.kind == NodeKind.For && !ReadsAreAssigned(node.left, assigned)) return false;
                bool head = assigned && !canClearOnBackEdge.Contains(id);
                if (!ReadsAreAssigned(test, head)) return false;
                bool body = head || node.kind != NodeKind.Do && presenceOnTrue?.Invoke(test) == true;
                if (!Walk(node.kind == NodeKind.For ? node.fourth : node.right, ref body)) return false;
                // A continue can reach the update without the body's last write.
                if (node.kind == NodeKind.For && !ReadsAreAssigned(node.third, head)) return false;
                // A clear followed by a break still reaches the loop exit.
                assigned = assigned && !canClear.Contains(id);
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
                if (reads.Contains(current) && (!declared || guardRead?.Invoke(current) != true) ||
                    !declared && writes.Contains(current)) return false;
                var node = N(current);
                if (node.kind is NodeKind.Function or NodeKind.FunctionValue or NodeKind.Break or NodeKind.Continue) continue;
                if (requiredOnExit && node.kind == NodeKind.Return) return false;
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

    internal static bool Conjunction(Node node, Compiler c) =>
        node is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
        is_text(get_token(node.token, c).text, "&&", c);

    internal static int LastConjunct(int condition, Compiler c, int[] incoming)
    {
        while (condition != 0 && incoming[condition] == 1)
        {
            var test = get_node(condition, c);
            if (!Conjunction(test, c) || incoming[test.left] != 1 || incoming[test.right] != 1) break;
            condition = test.right;
        }
        return condition;
    }

    internal bool DiscardedAssignment(int id, Compiler c, int[] incoming)
    {
        for (int parent = Parents.at(id); parent != 0; id = parent, parent = Parents.at(parent))
        {
            var use = get_node(parent, c);
            if (use.kind == NodeKind.Expression) return use.left == id;
            if (incoming[parent] != 1 || !PlainSequence(use) || use.left != id && use.right != id) return false;
        }
        return false;
    }

    static bool PlainSequence(Node node) => node is
        { kind: NodeKind.Sequence, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 };
}

internal sealed partial class MlirPlainClasses
{
    internal static bool AlwaysReturnsOrThrows(int id, Compiler c, Func<Node, bool> followFinally = null) =>
        AlwaysLeavesBranch(id, c, includeJumps: false, followFinally: followFinally);

    internal static bool AlwaysLeavesBranch(int id, Compiler c, bool includeJumps, Func<Node, bool> followFinally = null)
    {
        if (id == 0) return false;
        var node = get_node(id, c);
        if (node.kind is NodeKind.Return or NodeKind.Throw) return true;
        // Only look through constructs that cannot catch an enclosing jump.
        if (includeJumps && node is { kind: NodeKind.Break or NodeKind.Continue, left: not 0 }) return true;
        if (node.kind == NodeKind.If)
            return AlwaysLeavesBranch(node.right, c, includeJumps, followFinally) &&
                AlwaysLeavesBranch(node.third, c, includeJumps, followFinally);
        if (node.kind == NodeKind.Try && followFinally?.Invoke(node) == true)
            return AlwaysLeavesBranch(node.left, c, includeJumps: false, followFinally: followFinally);
        if (node is { kind: NodeKind.For, right: 0 })
            return ConditionlessLoopCannotExit(id, node.fourth, c);
        if (node.kind != NodeKind.Block) return false;
        int last = node.children;
        while (last != 0 && get_node(last, c).next != 0) last = get_node(last, c).next;
        return AlwaysLeavesBranch(last, c, includeJumps, followFinally);
    }

    static bool ConditionlessLoopCannotExit(int loop, int body, Compiler c)
    {
        var inside = new HashSet<int> { loop };
        var jumps = new List<Node>();
        var pending = new Stack<int>();
        pending.Push(body);
        while (pending.TryPop(out int id))
        {
            if (id == 0 || !inside.Add(id)) continue;
            var node = get_node(id, c);
            if (node.kind is NodeKind.Function or NodeKind.FunctionValue) continue;
            if (node.kind is NodeKind.Break or NodeKind.Continue)
            {
                jumps.Add(node);
                continue;
            }
            pending.Push(node.left);
            pending.Push(node.right);
            pending.Push(node.third);
            pending.Push(node.fourth);
            for (int child = node.children; child != 0; child = get_node(child, c).next)
                pending.Push(child);
        }
        return jumps.All(jump => inside.Contains(jump.left) && !(jump.kind == NodeKind.Break && jump.left == loop));
    }
}
