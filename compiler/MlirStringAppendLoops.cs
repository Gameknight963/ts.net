using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool stringAppendFallback;

        bool TryStringAppendLoop(int id, Node loop)
        {
            if (!owner.NoDynamic || stringAppendFallback || protectedScope != null ||
                function is { right: not 0 } or { internal_continuation: true } ||
                loop is not { kind: NodeKind.For, left: not 0, right: not 0, third: not 0, fourth: not 0 })
                return false;
            var binding = N(il_loop_binding(id, C));
            if (binding is not { kind: NodeKind.Variable, symbol: not 0, constant: false, left: not 0 } ||
                IsVar(binding) || Captured(binding.symbol) || !NumberInput(binding.left)) return false;
            var condition = N(loop.right);
            var step = N(loop.third);
            if (condition is not { kind: NodeKind.Binary, left: not 0, right: not 0 } ||
                owner.Op(condition) != "<" || !Counter(condition.left) ||
                step is not { kind: NodeKind.Update, left: not 0, right: 0 } ||
                owner.Op(step) != "++" || !Counter(step.left)) return false;

            var statement = SingleStatement(loop.fourth);
            int filter = 0;
            if (statement is { kind: NodeKind.If, left: not 0, right: not 0, third: 0, fourth: 0, children: 0, next: 0 })
            {
                filter = statement.left;
                statement = SingleStatement(statement.right);
            }
            if (statement is not { kind: NodeKind.Expression, left: not 0, next: 0 }) return false;
            var call = N(statement.left);
            int destination = MlirCapturePlan.MethodReceiver(call, "push", C);
            if (destination == 0 || !SingleArgument(call.children) || !StringArrayName(destination)) return false;
            var read = N(call.children);
            if (!IndexedString(read)) return false;
            if (filter != 0)
            {
                var test = N(filter);
                int output = N(destination).symbol;
                if (!IndexedString(test) || N(test.left).symbol != N(read.left).symbol ||
                    !slots.ContainsKey(output) || Captured(output)) return false;
            }

            int bound = condition.right;
            var limit = N(bound);
            bool length = limit is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                owner.Text(limit.name) == "length" && N(limit.left).kind == NodeKind.Name &&
                N(limit.left).symbol == N(read.left).symbol;
            if (!length && !NumberInput(bound)) return false;

            var initial = NumericValue(Expression(binding.left), binding);
            var end = NumericValue(Expression(bound), condition);
            var hasItems = Instruction($"arith.cmpf olt, {initial.Name}, {end.Name} : f64", "i1");
            string tryCopy = Label(), fallback = Label(), done = Label();
            Line($"cf.cond_br {hasItems.Name}, ^{tryCopy}, ^{done}");

            Mark(tryCopy);
            var copied = Call(filter == 0 ? "__tsnet_try_append_string_range" : "__tsnet_try_append_nonempty_string_range", "i1",
                Expression(destination), Expression(read.left), initial, end);
            Line($"cf.cond_br {copied.Name}, ^{done}, ^{fallback}");

            var before = new HashSet<int>(initialized);
            Mark(fallback);
            stringAppendFallback = true;
            try { Statement(id); }
            finally { stringAppendFallback = false; }
            Jump(done);
            initialized = before;
            Mark(done);
            return true;

            bool Counter(int syntax) => N(syntax) is { kind: NodeKind.Name } name && name.symbol == binding.symbol;

            Node SingleStatement(int syntax)
            {
                var node = N(syntax);
                return node is { kind: NodeKind.Block, next: 0 } ? N(node.children) : node;
            }

            bool IndexedString(Node node) => node is
                { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                StringArrayName(node.left) && Counter(node.right);

            bool NumberInput(int syntax)
            {
                var node = N(syntax);
                if (node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    owner.Op(node) == "non-null assertion") node = N(node.left);
                return node.kind == NodeKind.Number || node.kind == NodeKind.Name && node.symbol != binding.symbol &&
                    initialized.Contains(node.symbol) && !Captured(node.symbol) && owner.StorageType(node) == "f64";
            }

            bool StringArrayName(int syntax)
            {
                var node = N(syntax);
                return node.kind == NodeKind.Name && initialized.Contains(node.symbol) &&
                    owner.StorageType(node) == StringArrayStorage;
            }
        }
    }
}
