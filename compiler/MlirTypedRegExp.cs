using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string RegExpStorage = "!tsnet.regexp";
    internal enum RegExpMember { Source, LastIndex }
    internal readonly HashSet<int> RegExpBindings = [];
    internal readonly HashSet<int> RegExpConstructions = [];
    internal readonly Dictionary<int, RegExpMember> RegExpReads = [];
    internal readonly HashSet<int> RegExpWrites = [];
    internal readonly HashSet<int> RegExpTests = [];

    void PlanTypedRegExp(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        int Parent(int id) => Parents.at(id);
        bool Op(Node node, string name) => is_text(get_token(node.token, c).text, name, c);
        bool Scalar(int id, TypeKind kind) => N(id).kind == NodeKind.Undefined ||
            N(id).type != 0 && get_type(N(id).type, c).kind == kind;
        IEnumerable<int> List(int id)
        {
            for (; id != 0; id = N(id).next) yield return id;
        }
        bool Constructor(int id)
        {
            var node = N(id);
            if (node is not { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0 } ||
                N(node.left) is not { kind: NodeKind.BuiltinNamespace } target || !Op(target, "RegExp")) return false;
            return List(node.children).Take(3).Count() <= 2 && List(node.children).All(arg => Scalar(arg, TypeKind.String));
        }

        var ids = Enumerable.Range(1, c.node_store.count());
        var origins = ids.Where(Constructor).ToArray();
        if (origins.Length == 0) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).Select(id => N(id).symbol).ToHashSet();
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        var values = new HashSet<int>();
        var bindings = new HashSet<int>();
        var requiredArguments = new HashSet<int>();
        var reads = new Dictionary<int, RegExpMember>();
        var tests = new HashSet<int>();
        var writes = new HashSet<int>();
        var pending = new Queue<int>(origins);
        while (pending.TryDequeue(out int id))
        {
            if (!values.Add(id)) continue;
            if (incoming[id] != 1) return;
            int parent = Parent(id);
            var use = N(parent);
            if (use is { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } && use.left == id)
            {
                if (!Declarations.TryGetValue(parent, out var binding) || binding.IsVar || binding.IsParameter ||
                    binding.Scope == 0 && !module.Contains(parent) || !Bind(use.symbol, module.Contains(parent))) return;
                continue;
            }
            if (use.kind == NodeKind.Call && use.left != id)
            {
                if (!BindParameter(use, id)) return;
                continue;
            }
            if (use is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                use.left != id || incoming[parent] != 1) return;
            if (is_text(use.name, "test", c))
            {
                int callId = Parent(parent);
                var call = N(callId);
                if (call is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: not 0 } ||
                    call.left != parent || N(call.children).next != 0 || !Scalar(call.children, TypeKind.String)) return;
                tests.Add(callId);
            }
            else if (is_text(use.name, "source", c))
            {
                if (!MlirPlainClasses.ReadOnlyUse(parent, c, Parents)) return;
                reads.Add(parent, RegExpMember.Source);
            }
            else if (is_text(use.name, "lastIndex", c))
            {
                int assignmentId = Parent(parent);
                var assignment = N(assignmentId);
                if (assignment.kind == NodeKind.Assign && assignment.left == parent && Op(assignment, "=") &&
                    Scalar(assignment.right, TypeKind.Number)) writes.Add(assignmentId);
                else if (MlirPlainClasses.ReadOnlyUse(parent, c, Parents)) reads.Add(parent, RegExpMember.LastIndex);
                else return;
            }
            else return;
        }
        if (!requiredArguments.IsSubsetOf(values)) return;
        RegExpBindings.UnionWith(bindings);
        RegExpConstructions.UnionWith(origins);
        foreach (var (id, member) in reads) RegExpReads.Add(id, member);
        RegExpTests.UnionWith(tests);
        RegExpWrites.UnionWith(writes);

        bool Bind(int symbol, bool staticBinding)
        {
            if (declarations[symbol].Count() != 1 || !staticBinding && Captured.Contains(symbol)) return false;
            if (bindings.Add(symbol))
                foreach (int read in names[symbol]) pending.Enqueue(read);
            return true;
        }

        bool BindParameter(Node call, int argument)
        {
            if (N(call.left) is not { kind: NodeKind.Name } target ||
                !RootFunctions.TryGetValue(target.symbol, out var function) ||
                function.right != 0 || function.fourth != 0 || function.internal_continuation ||
                Captured.Contains(target.symbol) || functionValues.Contains(target.symbol) ||
                declarations.Contains(target.symbol)) return false;
            int position = List(call.children).TakeWhile(id => id != argument).Count();
            var parameters = List(function.children).ToArray();
            if (position >= parameters.Length || !OrdinaryForwardingParameter(N(parameters[position]))) return false;
            foreach (int read in names[target.symbol])
            {
                var invocation = N(Parent(read));
                if (invocation is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } || invocation.left != read ||
                    incoming[read] != 1 || List(invocation.children).Any(id => N(id).kind == NodeKind.Spread)) return false;
                int supplied = List(invocation.children).Skip(position).FirstOrDefault();
                if (supplied == 0) return false;
                requiredArguments.Add(supplied);
            }
            return Bind(N(parameters[position]).symbol, staticBinding: false);
        }
    }
}
