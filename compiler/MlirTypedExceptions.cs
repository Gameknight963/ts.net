namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool TryThrowError(Node statement)
        {
            if (!owner.NoDynamic || statement.left == 0) return false;
            var construct = N(statement.left);
            if (construct.kind != NodeKind.Construct || construct.left == 0 ||
                construct.right != 0 || construct.third != 0 || construct.fourth != 0) return false;
            var target = N(construct.left);
            if (target.kind != NodeKind.BuiltinError || owner.Op(target) != "Error") return false;
            var argument = construct.children != 0 ? N(construct.children) : default;
            if (construct.children != 0 && (argument.next != 0 || argument.kind == NodeKind.Spread)) return false;

            Value message, present;
            if (construct.children == 0 || argument.kind == NodeKind.Undefined)
            {
                if (argument.left != 0) Expression(argument.left);
                message = Text("");
                present = Boolean(false);
            }
            else
            {
                message = Expression(construct.children);
                if (message.Type != "!tsnet.string")
                    throw RejectTyped(construct, "Error message coercion needs the compatibility runtime");
                present = Defined(message);
            }
            Operation($"\"tsnet.throw\"({message.Name}, {present.Name}) : (!tsnet.string, i1) -> ()");
            terminated = true;
            return true;
        }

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
