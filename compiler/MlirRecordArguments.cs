using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    sealed class RecordBinding(MlirLexicalBinding lexical)
    {
        internal readonly MlirLexicalBinding Lexical = lexical;
        internal readonly List<RecordBinding> Connected = [];
        internal readonly Dictionary<int, Field[]> Literals = [];
        internal readonly List<int> Reads = [];
        internal bool Unsupported;
    }

    internal void SelectRecordArguments(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => get_node(id, c);
        bool Shape(Node node) => node.type != 0 && get_type(node.type, c).kind == TypeKind.Shape;
        IEnumerable<int> Nodes(int first)
        {
            for (int id = first; id != 0; id = N(id).next) yield return id;
        }
        IEnumerable<int> ModuleDeclarations(int first)
        {
            foreach (int id in Nodes(first))
            {
                var node = N(id);
                if (node.kind == NodeKind.Block && node.name == 0)
                {
                    foreach (int child in ModuleDeclarations(node.children)) yield return child;
                }
                else if (node.kind == NodeKind.Variable) yield return id;
            }
        }

        var flatModule = ModuleDeclarations(c.statements).ToHashSet();
        var bindings = new Dictionary<int, RecordBinding>();
        foreach (var group in captures.Declarations.GroupBy(d => d.Value.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var (id, source) = group.Single();
            var node = source.Source;
            if (!Shape(source.Storage) || node.kind != NodeKind.Variable ||
                source.Scope == 0 && !flatModule.Contains(id) ||
                source.Scope != 0 && captures.Captured.Contains(node.symbol) ||
                Instances.ContainsKey(node.symbol) || LocalInstances.ContainsKey(node.symbol))
                continue;

            if (source.IsParameter
                ? !OrdinaryForwardingParameter(node) || node.constant
                : source.IsVar || !node.constant || node.fourth != 0 || node.left == 0 ||
                    N(node.left).kind is not (NodeKind.Object or NodeKind.Name)) continue;
            bindings.Add(node.symbol, new(source));
        }
        if (bindings.Count == 0 && captures.RootFunctions.Count == 0) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = RecordIncomingEdges(c);
        var consumed = new HashSet<int>();
        var suppliedParameters = new HashSet<int>();

        void AddInput(RecordBinding binding, int id)
        {
            if (incoming[id] != 1 || !consumed.Add(id))
            {
                binding.Unsupported = true;
                return;
            }
            var node = N(id);
            if (node.kind == NodeKind.Name && bindings.TryGetValue(node.symbol, out var input))
            {
                binding.Connected.Add(input);
                input.Connected.Add(binding);
            }
            else if (LiteralFields(id, c) is { } fields && !RecordLiterals.ContainsKey(id))
                binding.Literals.Add(id, fields);
            else
                binding.Unsupported = true;
        }

        foreach (var binding in bindings.Values)
            if (!binding.Lexical.IsParameter) AddInput(binding, binding.Lexical.Source.left);

        var directCalls = new Dictionary<int, int[][]>();
        foreach (var (symbol, function) in captures.RootFunctions)
        {
            if (function.right != 0 || function.fourth != 0 || function.internal_continuation ||
                captures.Captured.Contains(symbol) || captures.WrittenFunctions.Contains(symbol) ||
                functionValues.Contains(symbol)) continue;
            var parameters = Nodes(function.children).Select(N).ToArray();
            if (parameters.Length == 0 || !parameters.All(OrdinaryForwardingParameter)) continue;
            var sites = new List<int[]>();
            foreach (int name in names[symbol])
            {
                int id = captures.Parents.at(name);
                var call = id != 0 ? N(id) : default;
                if (incoming[name] != 1 || id == 0 || incoming[id] > 1 || call.kind != NodeKind.Call ||
                    call.left != name || call.right != 0 || call.third != 0 || call.fourth != 0) break;
                var arguments = Nodes(call.children).ToArray();
                if (arguments.Length != parameters.Length || arguments.Any(arg => N(arg).kind == NodeKind.Spread)) break;
                sites.Add(arguments);
            }
            if (sites.Count == 0 || sites.Count != names[symbol].Count()) continue;
            directCalls.Add(symbol, sites.ToArray());
            for (int i = 0; i < parameters.Length; i++)
            {
                int parameter = parameters[i].symbol;
                if (!bindings.TryGetValue(parameter, out var binding) || !binding.Lexical.IsParameter) continue;
                suppliedParameters.Add(parameter);
                foreach (var arguments in sites) AddInput(binding, arguments[i]);
            }
        }

        var callbacks = FindCallbacks(c, captures, names, functionValues, incoming, flatModule, directCalls);
        var callbackRecords = new Dictionary<CallbackGroup, RecordBinding[]>();
        foreach (var group in callbacks)
        {
            var parameters = group.Targets.Select(target => Nodes(target.children).Select(N).ToArray()).ToArray();
            if (parameters.SelectMany(list => list).Any(parameter => Shape(parameter) && !bindings.ContainsKey(parameter.symbol)))
                continue;
            var actuals = group.Calls.Select(call => Nodes(N(call).children).ToArray()).ToArray();
            var records = new List<RecordBinding>();
            for (int i = 0; i < parameters[0].Length; i++)
            {
                if (!Shape(parameters[0][i])) continue;
                var representative = bindings[parameters[0][i].symbol];
                foreach (var list in parameters)
                {
                    int symbol = list[i].symbol;
                    var binding = bindings[symbol];
                    suppliedParameters.Add(symbol);
                    records.Add(binding);
                    if (binding == representative) continue;
                    representative.Connected.Add(binding);
                    binding.Connected.Add(representative);
                }
                foreach (var arguments in actuals) AddInput(representative, arguments[i]);
            }
            callbackRecords.Add(group, records.ToArray());
        }

        foreach (var (symbol, binding) in bindings)
        {
            if (binding.Lexical.IsParameter && !suppliedParameters.Contains(symbol)) binding.Unsupported = true;
            foreach (int reference in names[symbol])
            {
                if (consumed.Contains(reference)) continue;
                int id = captures.Parents.at(reference);
                var access = id != 0 ? N(id) : default;
                if (id != 0 && incoming[reference] == 1 && incoming[id] <= 1 &&
                    access.kind == NodeKind.Property && access.left == reference &&
                    access.right == 0 && access.third == 0 && access.fourth == 0 &&
                    ReadOnlyUse(id, c, captures.Parents)) binding.Reads.Add(id);
                else binding.Unsupported = true;
            }
        }

        var visited = new HashSet<RecordBinding>();
        var valid = new Dictionary<RecordBinding, RecordBinding>();
        var layouts = new Dictionary<RecordBinding, Field[]>();
        foreach (var root in bindings.Values)
        {
            if (!visited.Add(root)) continue;
            var component = new List<RecordBinding> { root };
            for (int i = 0; i < component.Count; i++)
                foreach (var other in component[i].Connected)
                    if (visited.Add(other)) component.Add(other);
            if (component.Any(binding => binding.Unsupported)) continue;

            var literals = component.SelectMany(binding => binding.Literals).ToArray();
            if (literals.Length == 0) continue;
            var layout = literals[0].Value;
            var fields = layout.ToDictionary(field => field.Name);
            if (literals.Any(literal => literal.Value.Length != layout.Length ||
                literal.Value.Any(field => !fields.TryGetValue(field.Name, out var expected) || field.Storage != expected.Storage)))
                continue;
            if (component.SelectMany(binding => binding.Reads).Any(id => !fields.ContainsKey(N(id).name) || Reads.ContainsKey(id)))
                continue;

            layouts.Add(root, layout);
            foreach (var binding in component) valid.Add(binding, root);
        }

        // Record layouts for separate callback arguments may differ, but the
        // entire invocation must be typed for any of its arguments to use them.
        var pending = callbackRecords.Keys.ToList();
        bool changed;
        do
        {
            changed = false;
            foreach (var group in pending.ToArray())
            {
                var records = callbackRecords[group];
                if (records.All(record => valid.TryGetValue(record, out var root) && layouts.ContainsKey(root))) continue;
                foreach (var record in records)
                    if (valid.TryGetValue(record, out var root)) layouts.Remove(root);
                pending.Remove(group);
                changed = true;
            }
        }
        while (changed);

        foreach (var (binding, root) in valid)
        {
            if (!layouts.TryGetValue(root, out var layout)) continue;
            int symbol = binding.Lexical.Storage.symbol;
            if (binding.Lexical.Scope == 0)
            {
                Instances.Add(symbol, layout);
                captures.Captured.Remove(symbol);
            }
            else LocalInstances.Add(symbol, layout);
            foreach (int read in binding.Reads) Reads.Add(read, layout.First(field => field.Name == N(read).name));
            foreach (var (literal, sourceOrder) in binding.Literals) RecordLiterals.Add(literal, sourceOrder);
        }

        foreach (var group in pending)
        {
            var signature = group.Targets[0];
            captures.TypedCallbackBindings.Add(group.Parameter, signature);
            foreach (int call in group.Calls)
            {
                captures.TypedCallbackCalls.Add(call, signature);
                if (group.Targets.Length == 1) captures.DirectCallbackCalls.Add(call);
            }
            foreach (var target in group.Targets) captures.TypedCallbackTargets.Add(target.symbol);
            foreach (var (symbol, binding) in group.Bindings)
            {
                captures.TypedCallbackBindings.Add(symbol, signature);
                if (binding.Scope != 0) continue;
                captures.StaticCallbacks.Add(symbol);
                captures.Captured.Remove(symbol);
            }
        }
    }
}
