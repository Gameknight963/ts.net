using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal sealed record StringArrayForEach(int Source, Node Function, int[] Parameters);
    internal readonly Dictionary<int, StringArrayForEach> StringArrayForEachCalls = [];

    void PlanStringArrayForEach(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        var ids = Enumerable.Range(1, c.node_store.count()).ToArray();
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var density = new MlirPlainClasses.DenseStringArrayProof(c, this, names, declarations, incoming);
        var candidates = new List<(int Argument, StringArrayForEach Plan)>();
        foreach (int id in ids)
        {
            var call = N(id);
            int source = MethodReceiver(call, "forEach", c);
            if (source == 0 || !IsTypedStringArrayForEachSource(source, c) ||
                incoming[id] != 1 || incoming[source] != 1 ||
                call is not { kind: NodeKind.Call, children: not 0, right: 0, third: 0, fourth: 0 } ||
                N(call.children) is not { kind: NodeKind.FunctionValue, left: not 0, next: 0,
                    right: 0, third: 0, fourth: 0, children: 0, constant: false } arrow ||
                !is_text(get_token(arrow.token, c).text, "arrow function", c) ||
                incoming[call.children] != 1 || incoming[arrow.left] != 1 ||
                N(arrow.left) is not { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0,
                    constant: false, internal_continuation: false } function ||
                function.symbol != arrow.symbol ||
                !ClosedBody(function.left, arrow.left)) continue;

            var parameters = new List<int>();
            bool valid = true;
            for (int parameter = function.children; parameter != 0; parameter = N(parameter).next)
            {
                if (parameters.Count == 2 || !OrdinaryForwardingParameter(N(parameter)) ||
                    N(parameter).type == 0 || get_type(N(parameter).type, c).kind !=
                    (parameters.Count == 0 ? TypeKind.String : TypeKind.Number))
                {
                    valid = false;
                    break;
                }
                parameters.Add(parameter);
            }
            if (!valid) continue;

            candidates.Add((call.children, new(source, function, parameters.ToArray())));
        }
        var terminals = candidates.Select(candidate => candidate.Plan.Source).ToHashSet();
        foreach (var (argument, plan) in candidates)
        {
            if (!density.IsDenseSource(plan.Source, terminals)) continue;
            UpdateDirectLocalFunction(new(new(plan.Function, [], []), []));
            VoidDirectArrows.Add(plan.Function.symbol);
            StringArrayForEachCalls.Add(argument, plan);
        }

        bool ClosedBody(int root, int function)
        {
            var pending = new Stack<int>();
            pending.Push(root);
            while (pending.TryPop(out int id))
            {
                var node = N(id);
                if (incoming[id] != 1 || node.kind is NodeKind.Function or NodeKind.FunctionValue or
                    NodeKind.ClassValue or NodeKind.Arguments or NodeKind.ResolveThis) return false;
                if (node.kind == NodeKind.Name && node.symbol != 0 &&
                    (Captured.Contains(node.symbol) || declarations[node.symbol].Any(entry =>
                        entry.Value.Scope > 0 && Owner(entry.Key) != function)) &&
                    (!CapturedNullableStringForEachCallbacks.Contains(N(function).symbol) ||
                        !PlainClasses.ClosureMethods.TryGetValue(N(function).symbol, out var state) ||
                        !state.State.ContainsKey(node.symbol))) return false;
                if (node.left != 0) pending.Push(node.left);
                if (node.right != 0) pending.Push(node.right);
                if (node.third != 0) pending.Push(node.third);
                if (node.fourth != 0) pending.Push(node.fourth);
                for (int child = node.children; child != 0; child = N(child).next) pending.Push(child);
            }
            return true;
        }
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value EmitStringArrayForEach(MlirCapturePlan.StringArrayForEach plan)
        {
            var source = CheckStringRow(Expect(Expression(plan.Source), MlirCapturePlan.StringArrayStorage,
                N(plan.Source)), plan.Source, "forEach");
            var length = Call("__tsnet_string_array_iteration_length", "i32", source);
            string check = Label(), body = Label(), done = Label();
            var index = new Value("%v" + nextValue++, "i32");
            Jump($"{check}({Integer(0).Name} : i32)");
            Mark($"{check}({index.Name}: i32)");
            var more = Instruction($"arith.cmpi ult, {index.Name}, {length.Name} : i32", "i1");
            Line($"cf.cond_br {more.Name}, ^{body}, ^{done}");
            Mark(body);
            var arguments = new List<Value>();
            foreach (int parameterId in plan.Parameters)
            {
                var parameter = N(parameterId);
                var argument = arguments.Count == 0
                    ? Unpack(Call("__tsnet_read_string_array_iteration", "!tsnet.optional_string", source, index))
                        with { Defined = null }
                    : FromInt32(index, unsigned: true);
                arguments.Add(DirectArgument(argument, parameter, plan.Function));
            }
            if (owner.captures.CapturedNullableStringForEachCallbacks.Contains(plan.Function.symbol))
                arguments.Insert(0, VisitorState());
            Effect(owner.FunctionName(plan.Function), arguments.ToArray());
            var next = Instruction($"arith.addi {index.Name}, {Integer(1).Name} : i32", "i32");
            Jump($"{check}({next.Name} : i32)");
            Mark(done);
            return Undefined();
        }
    }
}
