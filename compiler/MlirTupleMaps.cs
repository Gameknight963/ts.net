using static Tsnet.Compiler.CompilerFunctions;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed record TupleMap(int Creation, int[] Bindings, int[] Reads, int[] Writes, TupleResult Values);

    internal readonly List<TupleMap> TupleMapCandidates = [];
    internal readonly Dictionary<int, Field[]> TupleMaps = [];
    internal readonly Dictionary<int, Field[]> TupleMapCreations = [];
    internal readonly HashSet<int> ModuleTupleMaps = [];
    internal readonly HashSet<int> TupleMapReads = [];
    internal readonly HashSet<int> TupleMapWrites = [];

    internal void PlanTupleMaps(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool EmptyObject(Node node) => node is
            { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, children: 0, constant: false };
        var candidates = captures.Declarations.Where(pair => EmptyObject(N(pair.Value.Source.left))).ToArray();
        if (candidates.Length == 0) return;
        var declarations = captures.Declarations.ToLookup(pair => pair.Value.Storage.symbol);
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var module = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var incoming = RecordIncomingEdges(c);

        foreach (var (id, declaration) in candidates)
        {
            var bindings = new HashSet<int>();
            var reads = new List<int>();
            var writes = new List<int>();
            var patterns = new List<int>();
            var literals = new List<(int Expression, int[] Elements)>();
            int creation = declaration.Source.left;
            if (incoming[creation] != 1 || !AddBinding(id) || reads.Count == 0 || writes.Count == 0) continue;
            TupleMapCandidates.Add(new(creation, bindings.ToArray(), reads.ToArray(), writes.ToArray(),
                new(patterns.ToArray(), literals.ToArray())));

            bool AddBinding(int binding)
            {
                if (!captures.Declarations.TryGetValue(binding, out var lexical) ||
                    lexical.IsParameter || lexical.IsVar || lexical.Source is not
                        { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } variable ||
                    declarations[variable.symbol].Count() != 1 ||
                    (lexical.Scope == 0 ? !module.Contains(binding) : captures.Captured.Contains(variable.symbol)))
                    return false;
                return bindings.Add(variable.symbol) && names[variable.symbol].All(Use);
            }

            bool Use(int value)
            {
                int access = captures.Parents.at(value);
                var use = N(access);
                if (access == 0 || incoming[value] != 1 || incoming[access] != 1 || use.left != value) return false;
                if (use.kind == NodeKind.Variable) return AddBinding(access);
                int key = RecordReadName(use, c);
                if (key == 0 || InheritedObjectProperty(key, c)) return false;

                int operation = captures.Parents.at(access);
                var parent = N(operation);
                if (parent.left == access && MlirCapturePlan.PlainAssignment(parent, c))
                {
                    if (incoming[operation] != 1 ||
                        N(captures.Parents.at(operation)) is not { kind: NodeKind.Expression } statement ||
                        statement.left != operation) return false;
                    int source = parent.right;
                    var tuple = N(source);
                    if (incoming[source] != 1 || tuple is not
                        { kind: NodeKind.Array, children: not 0, left: 0, right: 0, third: 0, fourth: 0 }) return false;
                    var elements = CallbackNodes(c, tuple.children).ToArray();
                    if (literals.Count != 0 && literals[0].Elements.Length != elements.Length ||
                        elements.Any(element => incoming[element] != 1 || N(element).kind is NodeKind.Spread or NodeKind.Undefined))
                        return false;
                    writes.Add(operation);
                    literals.Add((source, elements));
                    return true;
                }
                if (!CanDestructureRecord(operation, access, parent, c, captures, objectPattern: false)) return false;
                reads.Add(access);
                patterns.Add(operation);
                return true;
            }
        }
    }
}

internal sealed partial class MlirFrontend
{
    void DeclareTupleMapHelpers()
    {
        if (captures.PlainClasses.TupleMapReads.Count != 0)
            module.AppendLine("  func.func private @__tsnet_require_iterable_value(i1)");
    }

    static void BindTupleMapHelpers(Dictionary<string, MlirExternalBinding> bindings) =>
        bindings.Add("__tsnet_require_iterable_value", new("Tsnet.Runtime", "", "Js", "RequireIterableValue"));

    string TupleMapType(MlirPlainClasses.Field[] fields) =>
        $"!tsnet.clr_record_map<{PlainClassFields(fields)}>";

    sealed partial class Body
    {
        Value CreateTupleMap(MlirPlainClasses.Field[] fields)
        {
            string type = owner.TupleMapType(fields);
            return Instruction($"\"tsnet.clr_record_map_new\"() : () -> {type}", type);
        }

        Value TupleMapKey(Node access) => Literal(MlirPlainClasses.RecordReadName(access, C));

        Value ReadTupleMap(Node access)
        {
            var receiver = N(access.left);
            string type = owner.PlainClassType(owner.captures.PlainClasses.TupleMaps[receiver.symbol]);
            var map = Expression(access.left);
            var key = TupleMapKey(access);
            var tuple = Instruction($"\"tsnet.clr_record_map_read\"({map.Name}, {key.Name}) : ({map.Type}, {key.Type}) -> {type}", type);
            Effect("__tsnet_require_iterable_value", Not(RecordsEqual(tuple, MissingRecord(type))));
            return tuple;
        }

        Value WriteTupleMap(Node assignment)
        {
            var access = N(assignment.left);
            var map = Expression(access.left);
            var key = TupleMapKey(access);
            var tuple = Expression(assignment.right);
            Line($"\"tsnet.clr_record_map_write\"({map.Name}, {key.Name}, {tuple.Name}) : ({map.Type}, {key.Type}, {tuple.Type}) -> ()");
            return tuple;
        }
    }
}
