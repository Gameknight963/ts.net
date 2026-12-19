using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed record CallbackFieldRead(int Name, int CallbackParameter, int SignatureType = 0);

    internal sealed record CallbackFieldRecord(int Parameter, Dictionary<int, CallbackFieldRead> Reads,
        Dictionary<int, (int Name, int Initializer)[]> Literals, Dictionary<int, bool> Bindings)
    {
        internal Dictionary<int, int[]> Actuals()
        {
            var values = Literals.Values.SelectMany(fields => fields).ToLookup(field => field.Name, field => field.Initializer);
            return Reads.ToDictionary(pair => pair.Key, pair => values[pair.Value.Name].ToArray());
        }

        internal void Select(MlirPlainClasses classes, Dictionary<int, CallbackGroup> callbacks, HashSet<int> absent)
        {
            var fields = Reads.Values.Distinct().ToDictionary(read => read.Name,
                read => absent.Contains(read.CallbackParameter) ? new Field(read.Name, 0, "i1") :
                    new Field(read.Name, 0, "!tsnet.clr_delegate",
                        CallbackSignature: callbacks[read.CallbackParameter].Targets[0])
                        { CallbackSignatureType = read.SignatureType });
            var layout = fields.Values.ToArray();
            classes.LocalInstances.Add(Parameter, layout);
            foreach (var (binding, module) in Bindings)
                (module ? classes.Instances : classes.LocalInstances).Add(binding, layout);
            foreach (var (id, read) in Reads) classes.Reads.Add(id, fields[read.Name]);
            foreach (var (literal, initialized) in Literals)
            {
                classes.RecordLiterals.Add(literal, layout);
                // Omitted callbacks use the CLR field's null default.
                classes.RecordInitializers.Add(literal, initialized.Select(field =>
                    new LiteralInitializer(fields[field.Name] with { Initializer = field.Initializer })).ToArray());
            }
        }
    }

    internal IEnumerable<CallbackFieldRecord> FindCallbackFieldRecords(Compiler c, MlirCapturePlan captures,
        RootCallSites[] factories, IEnumerable<RootCallSites> recordRoots, ILookup<int, int> names, int[] incoming,
        HashSet<int> callbackParameters)
    {
        Node N(int id) => get_node(id, c);
        var sourceParameters = new Dictionary<int, int>();
        var declarations = captures.Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        foreach (var (function, _, sites) in factories)
        {
            int position = 0;
            foreach (int id in CallbackNodes(c, function.children))
            {
                var parameter = N(id);
                if (callbackParameters.Contains(parameter.symbol) && OptionalRecordCandidate(parameter, c))
                    foreach (var actual in sites)
                    {
                        int expression = actual[position];
                        if (expression != 0 && incoming[expression] == 1 && N(expression).kind == NodeKind.Property)
                            sourceParameters.TryAdd(expression, parameter.symbol);
                    }
                position++;
            }
        }
        if (sourceParameters.Count == 0) yield break;
        var moduleDeclarations = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();

        foreach (var (function, _, sites) in recordRoots)
        {
            int position = 0;
            foreach (int id in CallbackNodes(c, function.children))
            {
                if (Plan(N(id), sites.Select(args => args[position]).Distinct()) is {} record) yield return record;
                position++;
            }
        }

        CallbackFieldRecord Plan(Node parameter, IEnumerable<int> actuals)
        {
            int symbol = parameter.symbol;
            if (parameter.constant || parameter.type == 0 || get_type(parameter.type, c).kind is not (TypeKind.Shape or TypeKind.Any) ||
                declarations[symbol].Count() != 1 || captures.Captured.Contains(symbol) ||
                captures.TypedCallbackBindings.ContainsKey(symbol) || captures.ProjectedCallbackBindings.Contains(symbol) ||
                Instances.ContainsKey(symbol) || LocalInstances.ContainsKey(symbol)) return null;
            var reads = new Dictionary<int, CallbackFieldRead>();
            var fields = new Dictionary<int, int>();
            foreach (int reference in names[symbol])
            {
                int read = captures.Parents.at(reference);
                if (read == 0 || incoming[reference] != 1 || incoming[read] != 1 ||
                    N(read) is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0, name: not 0 } member ||
                    member.left != reference || InheritedObjectProperty(member.name, c) || Reads.ContainsKey(read) ||
                    !sourceParameters.TryGetValue(read, out int callback)) return null;
                if (fields.TryGetValue(member.name, out int expected) && expected != callback) return null;
                fields.TryAdd(member.name, callback);
                int signatureType = parameter.type == 0 ? 0 : CompilerFunctions.field(parameter.type, member.name, c);
                signatureType = signatureType == 0 ? 0 : get_field(signatureType, c).callbackSignature;
                reads.Add(read, new(member.name, callback, signatureType));
            }
            if (fields.Count == 0) return null;
            var inputs = actuals.ToHashSet();
            var literals = new Dictionary<int, (int Name, int Initializer)[]>();
            var bindings = new Dictionary<int, bool>();
            foreach (int input in inputs)
            {
                if (input == 0 || incoming[input] != 1) return null;
                int actual = input;
                if (N(input) is { kind: NodeKind.Name } reference)
                {
                    if (declarations[reference.symbol].Count() != 1) return null;
                    var (declaration, binding) = declarations[reference.symbol].Single();
                    if (binding is not { IsVar: false, IsParameter: false, Source:
                        { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } source } ||
                        !names[reference.symbol].All(inputs.Contains))
                        return null;
                    bool module = binding.Scope == 0;
                    if (module ? !moduleDeclarations.Contains(declaration) :
                        captures.Captured.Contains(reference.symbol) ||
                        CallbackOwner(declaration, c, captures) != CallbackOwner(input, c, captures) ||
                        !captures.BindingPrecedes(declaration, input, incoming, c))
                        return null;
                    bindings.TryAdd(reference.symbol, module);
                    actual = source.left;
                }
                if (literals.ContainsKey(actual)) continue;
                if (actual == 0 || incoming[actual] != 1 || RecordLiterals.ContainsKey(actual) || RecordInitializers.ContainsKey(actual) ||
                    N(actual) is not { kind: NodeKind.Object, constant: false, left: 0, right: 0, third: 0, fourth: 0 } literal)
                    return null;
                var initialized = new List<(int Name, int Initializer)>();
                var seen = new HashSet<int>();
                foreach (int id in CallbackNodes(c, literal.children))
                {
                    var property = N(id);
                    if (incoming[id] != 1 || property is not
                        { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                        !fields.ContainsKey(property.name) || incoming[property.left] != 1 ||
                        !seen.Add(property.name)) return null;
                    initialized.Add((property.name, property.left));
                }
                literals.Add(actual, initialized.ToArray());
            }
            return new(symbol, reads, literals, bindings);
        }
    }

    static int CallbackOwner(int id, Compiler c, MlirCapturePlan captures)
    {
        while (id != 0)
        {
            if (id < 0 || id > c.node_store.count()) return 0;
            if (get_node(id, c).kind == NodeKind.Function) return id;
            id = captures.Parents.at(id);
        }
        return 0;
    }
}
