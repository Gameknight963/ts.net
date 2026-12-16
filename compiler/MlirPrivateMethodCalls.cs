using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    readonly Dictionary<int, int> methodClasses = [];
    readonly Dictionary<int, (int Class, Node Method)> privateMethods = [];

    void PlanPrivateMethodCalls()
    {
        // Decorators can replace the callable stored in a private slot.
        for (int id = 1; id <= compiler.node_store.count(); id++)
        {
            var node = get_node(id, compiler);
            if (node.kind == NodeKind.BuiltinNamespace && Op(node).StartsWith("__decorator", StringComparison.Ordinal))
                return;
        }

        for (int id = 1; id <= compiler.node_store.count(); id++)
        {
            var klass = get_node(id, compiler);
            if (klass.kind != NodeKind.ClassValue || klass.children == 0) continue;
            bool simpleMembers = true;
            for (int child = klass.children; child != 0; child = get_node(child, compiler).next)
            {
                var member = get_node(child, compiler);
                // No computed keys or statements can run user code while the
                // private descriptors are being installed.
                if (member.kind != NodeKind.Property || member.fourth == 0 && member.right != 0)
                {
                    simpleMembers = false;
                    break;
                }
            }
            if (!simpleMembers) continue;

            for (int child = klass.children; child != 0; child = get_node(child, compiler).next)
            {
                var member = get_node(child, compiler);
                int entry = scalar_field_function(member.left, compiler);
                if (entry == 0) continue;
                var method = get_node(entry, compiler);
                if (!methodClasses.TryAdd(method.symbol, id)) methodClasses[method.symbol] = 0;
                if (member.fourth != 0 && Op(get_node(member.fourth, compiler)) == "1" &&
                    !UsesArguments(method) &&
                    SourceParameters(method).All(p => p.left == 0 && p.right == 0 && p.third == 0) &&
                    !privateMethods.TryAdd(member.symbol, (id, method)))
                    privateMethods[member.symbol] = (0, default);
            }
        }
    }

    sealed partial class Body
    {
        bool TryDirectPrivateCall(Node call, Node target, bool discardResult, out Value result)
        {
            result = default;
            if (target.kind != NodeKind.Property || target.fourth == 0 ||
                N(target.left) is not { kind: NodeKind.ResolveThis, constant: false } ||
                N(target.fourth) is not { kind: NodeKind.Name } token ||
                !owner.privateMethods.TryGetValue(token.symbol, out var callee) || callee.Class == 0 || function is not { } caller ||
                owner.methodClasses.GetValueOrDefault(caller.symbol) != callee.Class) return false;

            var parameters = owner.SourceParameters(callee.Method).ToArray();
            var inputs = new int[parameters.Length];
            int input = call.children;
            for (int i = 0; i < inputs.Length; i++)
            {
                if (input == 0 || N(input).kind == NodeKind.Spread) return false;
                inputs[i] = input;
                input = N(input).next;
            }
            if (input != 0) return false;

            var reference = PropertyReference(target);
            var receiver = reference.Receiver;
            // Preserve the private receiver check and its exact error. The
            // callable is already known, so it does not need to be invoked.
            ReferenceTarget(reference);
            // Methods from one class definition capture the same parent frame.
            // The brand check also distinguishes separate evaluations of it.
            var arguments = new List<Value>();
            if (owner.captures.Enabled) arguments.Add(new("%parent_environment", "!tsnet.value"));
            if (callee.Method.fourth != 0) arguments.Add(receiver);
            var values = new Value[inputs.Length];
            for (int i = 0; i < values.Length; i++)
            {
                var value = Expression(inputs[i]);
                values[i] = value.Type == owner.StorageType(parameters[i]) && value.Addition == null
                    ? value : Convert(value, "!tsnet.value", N(inputs[i]));
            }
            // The general call evaluates all argument expressions before
            // checking them against the callee's parameter types.
            for (int i = 0; i < values.Length; i++)
                arguments.Add(values[i].Type == "!tsnet.value"
                    ? CheckedArgument(values[i], parameters[i]) : DirectArgument(values[i], parameters[i], call));

            result = Unpack(CallFunctionBody(callee.Method, arguments.ToArray(), discardResult));
            if (!discardResult && result.Type != owner.StorageType(call))
                result = ProducerResult(Convert(result, "!tsnet.value", call), call);
            return true;
        }
    }
}
