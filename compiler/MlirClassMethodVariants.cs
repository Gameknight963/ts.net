using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFunctionVariants
{
    internal sealed record ClassMethodVariant(int Class, int Property, int Function, int Parameter,
        int[] Calls, bool GuardMissing = false);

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
                if (candidate.GuardMissing) AddMissingFallback(candidate, function);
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
            if (candidate.GuardMissing && (method.fourth == 0 || method.type == 0 ||
                !MlirPlainClasses.CallbackNodes(compiler, N(method.fourth).next)
                    .Where(id => id != candidate.Parameter)
                    .All(id => OrdinaryForwardingParameter(N(id)) && !N(id).constant)))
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

        void AddMissingFallback(ClassMethodVariant candidate, int functionId)
        {
            var function = N(functionId);
            var original = N(candidate.Function);
            var receiver = N(function.fourth);
            int receiverUse = compiler.node_store.add(new Node
            {
                kind = NodeKind.ResolveThis, left = Name(receiver), type = receiver.type, token = receiver.token
            });
            var property = N(candidate.Property);
            int member = compiler.node_store.add(new Node
            {
                kind = NodeKind.Property, left = receiverUse, name = property.name, token = property.token
            });
            var originalParameters = MlirPlainClasses.CallbackNodes(compiler, N(original.fourth).next).ToArray();
            var parameters = MlirPlainClasses.CallbackNodes(compiler, receiver.next).Select(N).ToArray();
            int guarded = Array.IndexOf(originalParameters, candidate.Parameter);
            int arguments = 0;
            for (int index = parameters.Length - 1; index >= 0; index--)
            {
                var parameter = parameters[index];
                arguments = index == guarded
                    ? compiler.node_store.add(new Node { kind = NodeKind.Undefined, type = parameter.type,
                        token = parameter.token, next = arguments })
                    : Name(parameter, arguments);
            }
            int call = compiler.node_store.add(new Node
            {
                kind = NodeKind.Call, left = member, children = arguments, type = original.type, token = property.token
            });
            int fallback = compiler.node_store.add(new Node { kind = NodeKind.Return, left = call, token = property.token });
            int branch = compiler.node_store.add(new Node
            {
                kind = NodeKind.If, left = Name(parameters[guarded]), right = function.left, third = fallback,
                token = parameters[guarded].token
            });
            compiler.node_store.at_mut(functionId).left = compiler.node_store.add(new Node
            {
                kind = NodeKind.Block, children = branch, token = property.token
            });

            int Name(Node parameter, int next = 0) => compiler.node_store.add(new Node
            {
                kind = NodeKind.Name, symbol = parameter.symbol, name = parameter.name, type = parameter.type,
                token = parameter.token, next = next
            });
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
