namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool protectedReturn;

        bool TryTypedCatch(Node node, bool returnsVoid)
        {
            if (!owner.NoDynamic || protectedScope != null || node.right == 0 || node.third != 0 ||
                !LocalProtectedControlFlow(node.left, out bool tryReturns) ||
                !LocalProtectedControlFlow(node.right, out bool catchReturns))
                return false;

            bool enclosingReturn = protectedReturn;
            bool hasReturn = function.HasValue && (tryReturns || catchReturns);
            string storage = hasReturn && !returnsVoid ? owner.StorageType(function.Value) : null;
            bool paired = storage != null && Paired(storage);
            string results = !hasReturn ? "()" : storage == null ? "i1" : paired ? $"(i1, {storage}, i1)" : $"(i1, {storage})";
            string completion = hasReturn ? "%v" + nextValue++ : null;
            string prefix = !hasReturn ? "" : storage == null ? $"{completion} = " : $"{completion}:{(paired ? 3 : 2)} = ";
            protectedReturn = hasReturn;
            var before = initialized;
            bool Region(int statement)
            {
                initialized = new(before);
                terminated = false;
                Statement(statement);
                if (terminated) return false;
                LeaveProtected();
                return true;
            }
            Line(prefix + "\"tsnet.try_catch\"() ({");
            bool tryContinues = Region(node.left);
            Line("}, {");
            bool catchContinues = Region(node.right);
            Line($"}}) : () -> {results}");
            protectedReturn = enclosingReturn;
            initialized = before;
            terminated = false;
            if (!hasReturn) return true;

            string resume = null;
            if (tryContinues || catchContinues)
            {
                string finish = Label();
                resume = Label();
                string pending = storage == null ? completion : completion + "#0";
                Operation($"cf.cond_br {pending}, ^{finish}, ^{resume}");
                Mark(finish);
            }
            if (storage == null)
                EmitVoidReturn();
            else
                BranchToReturn(new(completion + "#1", storage, paired ? completion + "#2" : null));
            if (resume != null) Mark(resume);
            return true;
        }

        void LeaveProtected() => Operation("\"tsnet.leave_protected\"() : () -> ()");

        bool ReturnThroughProtectedRegion(Value? result = null)
        {
            if (!protectedReturn) return false;
            var pending = Boolean(true);
            string operands = pending.Name;
            string types = "i1";
            if (result is {} value)
            {
                operands += ", " + value.Name;
                types += ", " + value.Type;
                if (Paired(value.Type))
                {
                    operands += ", " + Defined(value).Name;
                    types += ", i1";
                }
            }
            Operation($"\"tsnet.leave_protected\"({operands}) : ({types}) -> ()");
            terminated = true;
            return true;
        }

        void EmitVoidReturn()
        {
            if (!ReturnThroughProtectedRegion()) Jump(returnLabel);
        }

        bool LocalProtectedControlFlow(int root, out bool hasReturn)
        {
            hasReturn = false;
            var visited = new HashSet<int>();
            var targets = new HashSet<int>();
            var pending = new Stack<int>();
            pending.Push(root);
            while (pending.TryPop(out int id))
            {
                if (id == 0 || !visited.Add(id)) continue;
                var node = N(id);
                if (node.kind == NodeKind.CatchValue) return false;
                if (node.kind == NodeKind.Return) hasReturn = true;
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
