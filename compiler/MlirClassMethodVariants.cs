using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFunctionVariants
{
    internal sealed record ClassMethodVariant(int Class, int Property, int Function, int Parameter,
        int[] Calls);

    internal readonly Dictionary<int, int> RedirectedMethodCalls = [];

    internal static MlirFunctionVariants TryCreateClassMethods(Compiler compiler, List<ClassMethodVariant> candidates)
    {
        if (candidates.Count == 0) return null;
        Node N(int id) => id == 0 ? default : get_node(id, compiler);
        var redirected = new HashSet<int>();
        foreach (var candidate in candidates)
            foreach (int call in candidate.Calls)
                if (!redirected.Add(N(call).left)) return null;
        var plans = candidates.Select(candidate => (Candidate: candidate, Body: Plan(candidate))).ToArray();
        if (plans.Any(plan => plan.Body == null)) return null;

        var lowering = Fork(compiler);
        compiler.text_store = compiler.text_store.Copy();
        try
        {
            foreach (var (candidate, body) in plans)
            {
                var originalMethod = N(candidate.Property);
                var originalValue = N(originalMethod.left);
                int symbol = lowering.CloneSymbol(N(candidate.Function).symbol);
                int function = lowering.CopyFunction(body, symbol, stripDefault: candidate.Parameter);
                int name = NewMemberName(symbol);
                int value = compiler.node_store.add(originalValue with { left = function, symbol = symbol });
                int member = compiler.node_store.add(originalMethod with
                {
                    name = name, left = value, next = N(candidate.Class).children
                });
                compiler.node_store.at_mut(candidate.Class).children = member;
                foreach (int call in candidate.Calls)
                {
                    compiler.node_store.at_mut(N(call).left).name = name;
                    lowering.RedirectedMethodCalls.Add(call, symbol);
                }
            }
            return lowering;
        }
        catch
        {
            lowering.Dispose();
            throw;
        }

        Variant Plan(ClassMethodVariant candidate)
        {
            var method = N(candidate.Function);
            if (method.right != 0 || method.internal_continuation || method.left == 0 ||
                get_symbol(method.symbol, compiler).function != candidate.Function ||
                N(N(candidate.Property).left).left != candidate.Function ||
                !MlirPlainClasses.CallbackNodes(compiler, method.children).Contains(candidate.Parameter) ||
                !MlirPlainClasses.OrdinaryDefaultParameter(N(candidate.Parameter)))
                return null;
            var nodes = new HashSet<int> { candidate.Function };
            var locals = new HashSet<int>();
            var jumps = new HashSet<int>();
            var pending = new Stack<int>();
            pending.Push(method.left);
            pending.Push(method.children);
            pending.Push(method.third);
            while (pending.TryPop(out int id))
            {
                if (id == 0 || !nodes.Add(id)) continue;
                var node = N(id);
                if (redirected.Contains(id) || node.symbol == method.symbol ||
                    node.kind is NodeKind.Function or NodeKind.FunctionValue or NodeKind.Arguments or
                        NodeKind.ClassValue or NodeKind.Label or NodeKind.AsyncBindingScope) return null;
                if (node.kind is NodeKind.Variable or NodeKind.Binding)
                {
                    // Removing a default may make the parameter list simple.
                    // Keep methods with a separate var environment on the original path.
                    if (node.symbol == 0 || node.name != 0 && is_text(node.name, "var", compiler) ||
                        node.kind == NodeKind.Variable && node.fourth != 0 &&
                        is_text(get_token(N(node.fourth).token, compiler).text, "var", compiler)) return null;
                    locals.Add(node.symbol);
                }
                bool jump = node.kind is NodeKind.Break or NodeKind.Continue;
                if (jump && node.left != 0) jumps.Add(node.left);
                if (!jump && id != candidate.Parameter) pending.Push(node.left);
                pending.Push(node.right);
                pending.Push(node.third);
                pending.Push(node.fourth);
                pending.Push(node.children);
                pending.Push(node.next);
            }
            if (!jumps.IsSubsetOf(nodes)) return null;
            return new(candidate.Function, nodes.Order().ToArray(), locals.Order().ToArray(), []);
        }

        int NewMemberName(int symbol)
        {
            string name = $"$tsnetMethod{symbol}";
            while (Enumerable.Range(1, compiler.text_store.count()).Any(id => is_text(id, name, compiler))) name += "_";
            byte[] bytes = Encoding.ASCII.GetBytes(name);
            int start = compiler.source.length();
            compiler.source.append(bytes);
            return source_text(start, bytes.Length, compiler);
        }
    }
}
