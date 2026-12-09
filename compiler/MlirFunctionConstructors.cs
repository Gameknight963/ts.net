using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly HashSet<int> ErasedConstructorDeclarations = [];

    internal void SelectFunctionConstructors(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }
        bool Text(Node node, string text) => is_text(get_token(node.token, c).text, text, c);
        string Storage(int type) => type == 0 ? null : get_type(type, c).kind switch
        {
            TypeKind.Number => "!tsnet.number",
            TypeKind.Boolean => "!tsnet.optional_boolean",
            TypeKind.String => "!tsnet.optional_string",
            _ => null
        };
        var candidates = captures.Declarations.Where(entry => entry.Value.Scope > 0 &&
            !entry.Value.IsVar && !entry.Value.IsParameter && entry.Value.Source is
                { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } &&
            scalar_field_function(entry.Value.Source.left, c) != 0).ToArray();
        if (candidates.Length == 0) return;
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = captures.Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var incoming = RecordIncomingEdges(c);
        foreach (var (declaration, binding) in candidates) Select(declaration, binding.Source);

        void Select(int declaration, Node binding)
        {
            int owner = Owner(declaration);
            int functionId = scalar_field_function(binding.left, c);
            var function = N(functionId);
            var receiver = N(function.fourth);
            if (owner == 0 || captures.Captured.Contains(binding.symbol) ||
                incoming[declaration] != 1 || incoming[binding.left] != 1 || incoming[functionId] != 1 ||
                Parent(functionId) != binding.left || declarations[binding.symbol].Count() != 1 ||
                values[function.symbol].Count() != 1 || names.Contains(function.symbol) ||
                function.fourth == 0 || function.fourth != function.children ||
                receiver is not { kind: NodeKind.Variable, constant: false, name: 0, symbol: not 0 } ||
                receiver.type == 0 || get_type(receiver.type, c).kind != TypeKind.Any || !Text(receiver, "this") ||
                function.third == 0 || !Text(N(function.third), "function prototype") ||
                N(function.left) is not { kind: NodeKind.Block, children: not 0 } body) return;

            var parameters = new Dictionary<int, (int Index, string Type)>();
            for (int id = receiver.next; id != 0; id = N(id).next)
            {
                var node = N(id);
                string type = Storage(node.type);
                if (node.constant || !OrdinaryForwardingParameter(node) || type == null ||
                    !parameters.TryAdd(node.symbol, (parameters.Count, type))) return;
            }
            var fields = new Dictionary<int, Field>();
            var assignments = new List<Assignment>();
            for (int id = body.children; id != 0; id = N(id).next)
            {
                if (N(id) is not { kind: NodeKind.Expression, left: not 0 } statement ||
                    !MlirCapturePlan.PlainAssignment(N(statement.left), c)) return;
                var write = N(statement.left);
                var property = N(write.left);
                var target = N(property.left);
                if (property is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                    InheritedObjectProperty(property.name, c) ||
                    target is not { kind: NodeKind.ResolveThis, constant: false, left: not 0 } ||
                    N(target.left) is not { kind: NodeKind.Name } self || self.symbol != receiver.symbol) return;
                var value = N(write.right);
                if (value.kind == NodeKind.Name && parameters.TryGetValue(value.symbol, out var argument))
                {
                    if (!fields.TryAdd(property.name, new(property.name, 0, argument.Type))) return;
                    assignments.Add(new(property.name, argument.Index));
                }
                else
                {
                    string type = Storage(value.type);
                    if (type == null || !scalar_class_literal(write.right, get_type(value.type, c).kind, c) ||
                        !fields.TryAdd(property.name, new(property.name, write.right, type))) return;
                }
            }

            var sites = new List<int>();
            var assertions = new HashSet<int>();
            var instances = new HashSet<int>();
            var reads = new Dictionary<int, Field>();
            foreach (int reference in names[binding.symbol])
            {
                int site = Parent(reference);
                var construction = N(site);
                if (construction is not { kind: NodeKind.Construct, right: 0, third: 0, fourth: 0 } ||
                    construction.left != reference || incoming[reference] != 1 || incoming[site] != 1 ||
                    Owner(site) != owner || !captures.BindingPrecedes(declaration, site, incoming, c)) return;
                int actual = construction.children;
                foreach (var parameter in parameters.Values)
                {
                    if (actual == 0 || N(actual).kind is NodeKind.Spread or NodeKind.Assert ||
                        Storage(N(actual).type) != parameter.Type) return;
                    actual = N(actual).next;
                }
                if (actual != 0 || !UseInstance(site)) return;
                sites.Add(site);
            }
            if (sites.Count == 0) return;
            var layout = fields.Values.ToArray();
            var initialization = assignments.ToArray();
            foreach (int site in sites) Constructions.Add(site, new(0, layout, initialization));
            foreach (int symbol in instances) LocalInstances.Add(symbol, layout);
            foreach (var (id, field) in reads) Reads.Add(id, field);
            RecordAssertions.UnionWith(assertions);
            ErasedFunctions.Add(function.symbol);
            ErasedConstructorDeclarations.Add(declaration);

            bool UseInstance(int site)
            {
                int parent = Parent(site);
                var use = N(parent);
                if (use is { kind: NodeKind.Assert, right: 0, third: 0, fourth: 0, children: 0 } &&
                    use.left == site && incoming[parent] == 1 && MatchesLayout(use.type))
                {
                    assertions.Add(parent);
                    site = parent;
                    parent = Parent(site);
                    use = N(parent);
                }
                if (use is { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } &&
                    use.left == site && incoming[parent] == 1 && captures.Declarations.TryGetValue(parent, out var instance) &&
                    instance.Scope > 0 && !instance.IsVar && !captures.Captured.Contains(use.symbol) &&
                    declarations[use.symbol].Count() == 1 && !LocalInstances.ContainsKey(use.symbol) &&
                    MatchesBindingType(instance.Storage.type) && instances.Add(use.symbol))
                    return names[use.symbol].All(ReadField);
                return ReadField(site);
            }

            bool MatchesBindingType(int type) => type != 0 && (get_type(type, c).kind == TypeKind.Any || MatchesLayout(type));

            bool ReadField(int target)
            {
                int id = Parent(target);
                var read = N(id);
                return incoming[target] == 1 && incoming[id] == 1 &&
                    read is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } &&
                    read.left == target && ReadOnlyUse(id, c, captures.Parents) &&
                    fields.TryGetValue(read.name, out var field) && !Reads.ContainsKey(id) && reads.TryAdd(id, field);
            }

            bool MatchesLayout(int type)
            {
                if (type == 0 || get_type(type, c) is not { kind: TypeKind.Shape, element: 0 } shape) return false;
                int count = 0;
                for (int id = shape.fields; id != 0;)
                {
                    var member = get_field(id, c);
                    if (member.optional || !fields.TryGetValue(member.name, out var actual) ||
                        actual.Storage != Storage(member.type)) return false;
                    count++;
                    id = member.next;
                }
                return count == fields.Count;
            }
        }
    }
}
