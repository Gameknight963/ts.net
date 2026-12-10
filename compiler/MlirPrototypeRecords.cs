using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed record PrototypeCreation(Field[] Layout, Field[] Inherited);
    internal readonly Dictionary<int, PrototypeCreation> PrototypeCreations = [];
    readonly Dictionary<int, (int Creation, int Push)> prototypePushArguments = [];

    static bool ObjectCreateCall(Node call, Compiler c)
    {
        if (call is not { kind: NodeKind.Call, left: not 0, children: not 0, right: 0, third: 0, fourth: 0 } ||
            get_node(call.left, c) is not
                { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } property ||
            !is_text(property.name, "create", c)) return false;
        var receiver = get_node(property.left, c);
        return receiver.kind == NodeKind.BuiltinNamespace && is_text(get_token(receiver.token, c).text, "Object", c);
    }

    internal void ValidatePrototypeRecordLists()
    {
        if (prototypePushArguments.Values.Any(site => !ListPushes.Contains(site.Push)))
            throw new Mlir.MlirTypedRejectionException("Dynamic code is disabled. An object with a prototype escapes its typed record list.");
    }

    internal void SelectPrototypeRecords(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        string Storage(int type) => type == 0 ? null : get_type(type, c).kind switch
        {
            TypeKind.Number => "!tsnet.number",
            TypeKind.Boolean => "!tsnet.optional_boolean",
            TypeKind.String => "!tsnet.optional_string",
            _ => null
        };
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        bool CreateCall(int id)
        {
            var call = N(id);
            return ObjectCreateCall(call, c) && N(call.children) is { kind: NodeKind.Name, next: 0 };
        }

        var nodes = Enumerable.Range(1, c.node_store.count());
        if (!nodes.Any(CreateCall)) return;
        var names = nodes.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var declarations = captures.Declarations.ToLookup(pair => pair.Value.Storage.symbol);
        var incoming = RecordIncomingEdges(c);
        var module = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();
        foreach (int symbol in nodes.Where(CreateCall).Select(id => N(N(id).children).symbol).Distinct())
            Select(symbol);

        void Select(int prototype)
        {
            if (declarations[prototype].Count() != 1 || Instances.ContainsKey(prototype) || LocalInstances.ContainsKey(prototype)) return;
            var (declaration, binding) = declarations[prototype].Single();
            var source = binding.Source;
            if (binding.IsVar || binding.IsParameter || source is not
                { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } ||
                (binding.Scope == 0 ? !module.Contains(declaration) : captures.Captured.Contains(prototype)) ||
                incoming[source.left] != 1 || RecordLiterals.ContainsKey(source.left) ||
                LiteralFields(source.left, c) is not { } inherited ||
                inherited.Any(field => InheritedObjectProperty(field.Name, c) ||
                    !scalar_class_literal(field.Initializer, get_type(N(field.Initializer).type, c).kind, c))) return;

            inherited = inherited.Select(field => field.Storage switch
            {
                "!tsnet.number" => field with { Storage = "f64" },
                "!tsnet.optional_boolean" => field with { Storage = "i1" },
                _ => field
            }).ToArray();

            var creations = new Dictionary<int, PrototypeCreation>();
            var instances = new Dictionary<int, Field[]>();
            var reads = new Dictionary<int, Field>();
            var stores = new Dictionary<int, Field>();
            var pushes = new Dictionary<int, (int Creation, int Push)>();
            foreach (int reference in names[prototype])
            {
                int call = Parent(reference);
                int local = Parent(call);
                var instance = N(local);
                if (!CreateCall(call) || N(call).children != reference || incoming[reference] != 1 ||
                    incoming[call] != 1 || incoming[local] != 1 ||
                    !captures.Declarations.TryGetValue(local, out var destination) || destination.Scope == 0 ||
                    destination.IsVar || destination.IsParameter || instance is not
                        { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } ||
                    instance.left != call || declarations[instance.symbol].Count() != 1 ||
                    LocalInstances.ContainsKey(instance.symbol) || captures.Captured.Contains(instance.symbol) ||
                    binding.Scope != 0 && (Owner(declaration) != Owner(call) ||
                        !captures.BindingPrecedes(declaration, call, incoming, c))) return;
                var layout = inherited.ToDictionary(field => field.Name);
                var initialized = new HashSet<int>();
                int ready = local;
                for (int statement = instance.next; statement != 0; statement = N(statement).next)
                {
                    var expression = N(statement);
                    var write = N(expression.left);
                    var property = N(write.left);
                    var receiver = N(property.left);
                    if (expression.kind != NodeKind.Expression || !MlirCapturePlan.PlainAssignment(write, c) ||
                        property is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                        receiver.kind != NodeKind.Name || receiver.symbol != instance.symbol) break;
                    string storage = Storage(N(write.right).type);
                    if (storage == null || InheritedObjectProperty(property.name, c) ||
                        incoming[expression.left] != 1 || incoming[write.left] != 1 || incoming[property.left] != 1 ||
                        !layout.TryAdd(property.name, new(property.name, 0, storage))) return;
                    stores.Add(expression.left, layout[property.name]);
                    initialized.Add(property.left);
                    ready = statement;
                }
                bool pushed = false;
                foreach (int use in names[instance.symbol])
                {
                    if (initialized.Contains(use)) continue;
                    int consumer = Parent(use);
                    var node = N(consumer);
                    if (incoming[use] != 1 || incoming[consumer] != 1 ||
                        !captures.BindingPrecedes(ready, use, incoming, c)) return;
                    if (node.left == use && layout.TryGetValue(RecordReadName(node, c), out var field) &&
                        ReadOnlyUse(consumer, c, captures.Parents))
                    {
                        reads.Add(consumer, field);
                        continue;
                    }
                    if (pushed || node is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } ||
                        N(node.left) is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } member ||
                        !is_text(member.name, "push", c)) return;
                    int argument = node.children;
                    while (argument != 0 && argument != use) argument = N(argument).next;
                    if (argument == 0) return;
                    pushes.Add(use, (call, consumer));
                    pushed = true;
                }
                Field[] fields = layout.Values.ToArray();
                creations.Add(call, new(fields, inherited));
                instances.Add(instance.symbol, fields);
            }
            if (creations.Count == 0) return;
            RecordLiterals.Add(source.left, inherited);
            if (binding.Scope == 0)
            {
                Instances.Add(prototype, inherited);
                captures.Captured.Remove(prototype);
            }
            else LocalInstances.Add(prototype, inherited);
            foreach (var (id, plan) in creations) PrototypeCreations.Add(id, plan);
            foreach (var (symbol, layout) in instances) LocalInstances.Add(symbol, layout);
            foreach (var (id, field) in reads) Reads.Add(id, field);
            foreach (var (id, field) in stores) Writes.Add(id, field);
            foreach (var (id, site) in pushes) prototypePushArguments.Add(id, site);
        }
    }
}
