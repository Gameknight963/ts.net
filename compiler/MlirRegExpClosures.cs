using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, int> RegExpClosureCalls = [];

    sealed record RegExpClosure(Node Factory, Node Function, int Creation,
        int[] State, int[] Bindings, int[] Calls, int[] StoredValues);

    Dictionary<int, RegExpClosure> FindRegExpClosures(Compiler c,
        MlirPlainClasses.RootCallSites[] roots, ILookup<int, int> names, ILookup<int, int> functionValues,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, HashSet<int> module, int[] incoming)
    {
        var closures = new Dictionary<int, RegExpClosure>();
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => id == 0 ? 0 : Parents.at(id);
        IEnumerable<int> List(int id)
        {
            for (; id != 0; id = N(id).next) yield return id;
        }
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        foreach (var (factory, sites, _) in roots)
        {
            if (N(factory.left) is not { kind: NodeKind.Block } body ||
                PlainClasses.RecordResults.ContainsKey(factory.symbol) || declarations.Contains(factory.symbol)) continue;
            var statements = List(body.children).ToArray();
            if (statements.Length == 0 || !statements.Take(statements.Length - 1).All(ImmutableLocal)) continue;
            var exit = N(statements[^1]);
            int creation = exit.left;
            if (exit.kind != NodeKind.Return || N(creation) is not { kind: NodeKind.FunctionValue, left: not 0,
                    right: 0, third: 0, fourth: 0, children: 0, constant: false } value || incoming[creation] != 1 ||
                functionValues[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                value.left != get_symbol(value.symbol, c).function || Parent(value.left) != creation) continue;
            var function = N(value.left);
            var parameters = List(function.children).Select(N).ToArray();
            if (function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                    internal_continuation: false } || function.symbol != value.symbol ||
                PlainClasses.Methods.Contains(function.symbol) ||
                parameters.Any(p => !OrdinaryForwardingParameter(p) || p.type == 0 ||
                    get_type(p.type, c).kind is not (TypeKind.Number or TypeKind.Boolean or TypeKind.String))) continue;

            int factoryId = get_symbol(factory.symbol, c).function;
            var state = List(factory.children).Concat(statements.Take(statements.Length - 1))
                .Where(id => Captured.Contains(N(id).symbol)).ToArray();
            if (state.Length == 0 || state.Select(id => N(id).name).Distinct().Count() != state.Length ||
                !state.All(ValidCapture)) continue;

            var calls = new HashSet<int>();
            var bindings = new HashSet<int>();
            var storedValues = new HashSet<int>();
            var uses = new Queue<int>(sites);
            bool closed = true;
            while (uses.TryDequeue(out int id))
            {
                int parent = Parent(id);
                var consumer = N(parent);
                if (incoming[id] != 1 || consumer.left != id) { closed = false; break; }
                if (consumer is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } && incoming[parent] == 1)
                {
                    var actuals = List(consumer.children).Select(N).ToArray();
                    if (actuals.Length != parameters.Length || actuals.Any(arg => arg.kind == NodeKind.Spread) ||
                        !calls.Add(parent)) { closed = false; break; }
                    continue;
                }
                if (consumer.kind == NodeKind.Property && N(Parent(parent)).kind == NodeKind.Object &&
                    incoming[parent] == 1 && storedValues.Add(id)) continue;
                if (!ImmutableLocal(parent) || !bindings.Add(parent) ||
                    PlainClasses.Instances.ContainsKey(consumer.symbol) || PlainClasses.LocalInstances.ContainsKey(consumer.symbol))
                { closed = false; break; }
                var binding = Declarations[parent];
                if (!module.Contains(parent) && (binding.Scope == 0 || Captured.Contains(consumer.symbol) ||
                    !names[consumer.symbol].All(read => Follows(parent, read)))) { closed = false; break; }
                foreach (int read in names[consumer.symbol]) uses.Enqueue(read);
            }
            if (closed && (calls.Count != 0 || storedValues.Count != 0))
                closures.Add(function.symbol, new(factory, function, creation,
                    state, bindings.ToArray(), calls.ToArray(), storedValues.ToArray()));

            bool ValidCapture(int id)
            {
                var binding = N(id);
                if (binding.name == 0 || declarations[binding.symbol].Count() != 1) return false;
                bool parameter = Declarations.TryGetValue(id, out var declaration) && declaration.IsParameter;
                bool usedByClosure = false;
                foreach (int read in names[binding.symbol])
                {
                    if (incoming[read] != 1 || WritesBinding(read)) return false;
                    int scope = Owner(read);
                    if (scope == value.left) usedByClosure = true;
                    else if (scope != factoryId || !parameter && !Follows(id, read)) return false;
                }
                return usedByClosure;
            }
        }
        return closures;

        bool ImmutableLocal(int id) => N(id) is { kind: NodeKind.Variable, constant: true, left: not 0,
                right: 0, third: 0, fourth: 0 } node && declarations[node.symbol].Count() == 1 &&
            Declarations.TryGetValue(id, out var binding) && !binding.IsVar && !binding.IsParameter;

        bool Follows(int declaration, int read)
        {
            int block = Parent(declaration);
            if (N(block).kind != NodeKind.Block || Owner(declaration) != Owner(read)) return false;
            int statement = read;
            while (statement != 0 && Parent(statement) != block) statement = Parent(statement);
            return statement != 0 && List(N(declaration).next).Contains(statement);
        }

        bool WritesBinding(int read)
        {
            bool bindingTarget = true;
            for (int child = read, outer = Parent(read); outer != 0; child = outer, outer = Parent(outer))
            {
                var node = N(outer);
                if (node.kind == NodeKind.Function) break;
                if (node.kind is NodeKind.Property or NodeKind.Index) bindingTarget = false;
                if (node.kind == NodeKind.Destructure || bindingTarget && node.left == child &&
                    node.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForOf or NodeKind.ForIn) return true;
            }
            return false;
        }
    }
}
