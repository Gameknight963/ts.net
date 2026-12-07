namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool TryTypedCatch(Node node)
        {
            if (!owner.NoDynamic || protectedScope != null || node.right == 0 || node.third != 0 ||
                !LocalProtectedControlFlow(node.left) || !LocalProtectedControlFlow(node.right))
                return false;

            var before = initialized;
            void Region(int statement)
            {
                initialized = new(before);
                terminated = false;
                Statement(statement);
                if (!terminated) Line("\"tsnet.leave_protected\"() : () -> ()");
            }
            Line("\"tsnet.try_catch\"() ({");
            Region(node.left);
            Line("}, {");
            Region(node.right);
            Line("}) : () -> ()");
            initialized = before;
            terminated = false;
            return true;
        }

        bool LocalProtectedControlFlow(int root)
        {
            var visited = new HashSet<int>();
            var targets = new HashSet<int>();
            var pending = new Stack<int>();
            pending.Push(root);
            while (pending.TryPop(out int id))
            {
                if (id == 0 || !visited.Add(id)) continue;
                var node = N(id);
                if (node.kind is NodeKind.Return or NodeKind.CatchValue) return false;
                if (node.kind is NodeKind.Break or NodeKind.Continue)
                {
                    targets.Add(node.left);
                    continue;
                }
                if (node.kind is NodeKind.Function or NodeKind.FunctionValue) continue;
                pending.Push(node.left);
                pending.Push(node.right);
                pending.Push(node.third);
                pending.Push(node.fourth);
                for (int child = node.children; child != 0; child = N(child).next) pending.Push(child);
            }
            return targets.IsSubsetOf(visited);
        }
    }
}
