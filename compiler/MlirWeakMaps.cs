using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, string> WeakMapBindings = [];
    internal readonly Dictionary<int, string> WeakMapConstructions = [];
    internal readonly Dictionary<int, (string Method, string ValueType)> WeakMapCalls = [];
    internal readonly HashSet<int> WeakMapKeys = [];
    internal readonly HashSet<int> WeakMapKeyArguments = [];
    readonly Dictionary<int, int[]> weakMapKeyParameters = [];
    internal sealed record WeakMapListPlan(int Construction, Dictionary<int, string> Calls, HashSet<int> Inputs);
    internal readonly Dictionary<int, WeakMapListPlan> WeakMapListPlans = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field[]> WeakMapListLayouts = [];
    internal readonly Dictionary<int, int> WeakMapListConstructions = [];
    internal readonly Dictionary<int, (string Method, int Symbol)> WeakMapListCalls = [];
    internal readonly HashSet<int> StaticWeakMapLists = [];
    internal readonly HashSet<int> UnusedWeakMapDeclarations = [];

    void PlanWeakMaps(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool Text(int id, string value) => is_text(id, value, c);
        var nodes = Enumerable.Range(1, c.node_store.count());
        var builtins = nodes.Where(id => N(id).kind == NodeKind.BuiltinNamespace &&
            Text(get_token(N(id).token, c).text, "WeakMap")).ToArray();
        if (builtins.Length == 0) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = nodes.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => Text(N(id).name, "eval")) ||
            nodes.Any(id => N(id).kind == NodeKind.BuiltinNamespace && Text(get_token(N(id).token, c).text, "globalThis")))
            return;
        // An exposed constructor or prototype can change method dispatch.
        if (builtins.Any(id => incoming[id] != 1 || N(Parents.at(id)) is not
                { kind: NodeKind.Construct, right: 0, third: 0, fourth: 0 } creation || creation.left != id))
            return;

        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        foreach (int builtin in builtins)
        {
            int creation = Parents.at(builtin), declaration = Parents.at(creation);
            var source = N(declaration);
            if (incoming[creation] != 1 || N(creation).children != 0 ||
                source is not { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0, children: 0 } ||
                source.left != creation || !Declarations.TryGetValue(declaration, out var binding) ||
                binding.IsVar || binding.IsParameter || declarations[source.symbol].Count() != 1 ||
                (binding.Scope == 0 ? !module.Contains(declaration) : Captured.Contains(source.symbol))) continue;

            // Imported helpers may have been pruned while their module initializer remains.
            if (!names.Contains(source.symbol))
            {
                UnusedWeakMapDeclarations.Add(declaration);
                Captured.Remove(source.symbol);
                continue;
            }

            var calls = new Dictionary<int, string>();
            var keys = new HashSet<int>();
            var listInputs = new HashSet<int>();
            string valueType = null;
            if (!names[source.symbol].All(Use)) continue;
            if (listInputs.Count != 0)
                WeakMapListPlans.Add(source.symbol, new(creation, calls, listInputs));
            else
            {
                if (valueType == null) continue;
                string type = $"!tsnet.clr_weak_map<{valueType}>";
                WeakMapBindings.Add(source.symbol, type);
                WeakMapConstructions.Add(creation, type);
                foreach (var (call, method) in calls) WeakMapCalls.Add(call, (method, valueType));
            }
            WeakMapKeys.UnionWith(keys);

            bool Use(int read)
            {
                for (int current = read; current != 0;)
                {
                    int parent = Parents.at(current);
                    var member = N(parent);
                    if (incoming[current] != 1) return false;
                    if (member is { kind: NodeKind.Expression } && member.left == current) return current != read;
                    if (member is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                        member.left != current || incoming[parent] != 1) return false;
                    int callId = Parents.at(parent);
                    var call = N(callId);
                    if (call is not { kind: NodeKind.Call, children: not 0, right: 0, third: 0, fourth: 0 } ||
                        call.left != parent || incoming[callId] != 1) return false;
                    var key = N(call.children);
                    if (key.kind == NodeKind.Spread || incoming[call.children] != 1) return false;
                    string method = Text(member.name, "set") ? "set" : Text(member.name, "get") ? "get" :
                        Text(member.name, "has") ? "has" : Text(member.name, "delete") ? "delete" : null;
                    if (method == null) return false;
                    if (method == "set")
                    {
                        var value = N(key.next);
                        if (key.next == 0 || value.next != 0 || value.kind == NodeKind.Spread) return false;
                        if (value.kind != NodeKind.Undefined)
                        {
                            if (value.type == 0) return false;
                            var kind = get_type(value.type, c).kind;
                            if (kind == TypeKind.Array && value.kind is NodeKind.Array or NodeKind.Name)
                            {
                                if (valueType != null || incoming[key.next] != 1) return false;
                                listInputs.Add(key.next);
                            }
                            else
                            {
                                string storage = kind switch
                                {
                                    TypeKind.Number => "!tsnet.number",
                                    TypeKind.Boolean => "!tsnet.optional_boolean",
                                    TypeKind.String => "!tsnet.optional_string",
                                    _ => null
                                };
                                if (listInputs.Count != 0 || storage == null || valueType != null && valueType != storage)
                                    return false;
                                valueType = storage;
                            }
                        }
                    }
                    else if (key.next != 0) return false;
                    calls.Add(callId, method);
                    keys.Add(call.children);
                    if (method != "set") return true;
                    current = callId;
                }
                return false;
            }
        }
    }

    internal void PublishWeakMapList(int symbol, MlirPlainClasses.Field[] layout)
    {
        var plan = WeakMapListPlans[symbol];
        WeakMapListLayouts.Add(symbol, layout);
        WeakMapListConstructions.Add(plan.Construction, symbol);
        foreach (var (call, method) in plan.Calls) WeakMapListCalls.Add(call, (method, symbol));
        if (Bindings[symbol].Scope == 0)
        {
            StaticWeakMapLists.Add(symbol);
            Captured.Remove(symbol);
        }
    }

    void PlanWeakMapKeyArguments(Compiler c)
    {
        if (WeakMapKeys.Count == 0) return;
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        foreach (var (function, _, sites) in MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming))
        {
            int position = 0;
            for (int id = function.children; id != 0; id = N(id).next, position++)
            {
                var parameter = N(id);
                int symbol = parameter.symbol;
                if (!OrdinaryForwardingParameter(parameter) || parameter.constant || Captured.Contains(symbol) ||
                    declarations[symbol].Count() != 1 || !declarations[symbol].Single().IsParameter ||
                    !names.Contains(symbol) || !names[symbol].All(WeakMapKeys.Contains)) continue;

                var arguments = sites.Select(site => site[position]).ToArray();
                if (arguments.Any(argument => argument == 0 || incoming[argument] != 1 ||
                    N(argument).kind is not (NodeKind.Name or NodeKind.Construct or NodeKind.ResolveThis or NodeKind.Property)))
                    continue;
                weakMapKeyParameters.Add(symbol, arguments);
                WeakMapKeyArguments.UnionWith(arguments);
            }
        }
    }

    void ResolveWeakMapKeyParameters(Compiler c)
    {
        if (weakMapKeyParameters.Count == 0) return;
        var nominalLayouts = PlainClasses.LinkedClassLayouts
            .GroupBy(entry => MlirPlainClasses.LinkedClassStorage(entry.Value))
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Key);
        foreach (var (symbol, arguments) in weakMapKeyParameters)
        {
            var layout = ArgumentLayout(arguments[0]);
            // Reuse the original instance representation, including any class-specific fields.
            if (layout == null || !arguments.All(argument => ReferenceEquals(layout, ArgumentLayout(argument))))
                continue;
            if (!PlainClasses.LocalInstances.TryAdd(symbol, layout) &&
                !ReferenceEquals(PlainClasses.LocalInstances[symbol], layout))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A WeakMap key parameter has incompatible CLR layouts.");
        }

        MlirPlainClasses.Field[] ArgumentLayout(int id)
        {
            if (PlainClasses.Constructions.TryGetValue(id, out var construction)) return construction.Fields;
            var argument = get_node(id, c);
            return argument.kind switch
            {
                NodeKind.Name => PlainClasses.Instances.GetValueOrDefault(argument.symbol) ??
                    PlainClasses.LocalInstances.GetValueOrDefault(argument.symbol),
                NodeKind.ResolveThis when !argument.constant =>
                    PlainClasses.Receivers.GetValueOrDefault(get_node(argument.left, c).symbol),
                NodeKind.Property when PlainClasses.Reads.TryGetValue(id, out var field) =>
                    field.Nested ?? (field.Storage is {} storage ? nominalLayouts.GetValueOrDefault(storage) : null),
                _ => null
            };
        }
    }
}

internal sealed partial class MlirFrontend
{
    string WeakMapListValueType(int symbol) => PlainClassType(captures.WeakMapListLayouts[symbol], list: true);

    string WeakMapListType(int symbol) => $"!tsnet.clr_weak_map<{WeakMapListValueType(symbol)}>";

    sealed partial class Body
    {
        Value EmitWeakMapCall(Node node, string method, string valueType)
        {
            var map = Expression(N(node.left).left);
            var key = Expression(node.children);
            if (!key.Type.StartsWith("!tsnet.clr_record<", StringComparison.Ordinal) &&
                !key.Type.StartsWith("!tsnet.clr_class<", StringComparison.Ordinal))
                throw RejectTyped(node, "A WeakMap key needs a proven CLR object");
            string operands = $"{map.Name}, {key.Name}";
            string types = $"{map.Type}, {key.Type}";
            if (method == "set")
            {
                int source = N(node.children).next;
                var value = valueType switch
                {
                    "!tsnet.optional_string" => StringOperand(source),
                    "!tsnet.number" => OptionalNumberOperand(source, node),
                    "!tsnet.optional_boolean" => N(source).kind == NodeKind.Undefined
                        ? MissingWeakMapBoolean(source) : Convert(Expression(source), "i1", node),
                    _ => WeakMapListValue(source, valueType)
                };
                if (Paired(value.Type)) value = Pack(value);
                operands += $", {value.Name}";
                types += $", {value.Type}";
            }
            string resultType = method == "set" ? map.Type : method == "get" ? valueType : "i1";
            return Unpack(Instruction($"\"tsnet.clr_weak_map_call\"({operands}) {{method = \"{method}\"}} : ({types}) -> {resultType}", resultType));
        }

        Value WeakMapListValue(int source, string storage)
        {
            var node = N(source);
            if (node.kind != NodeKind.Undefined) return Expect(Expression(source), storage, node);
            if (node.left != 0) DiscardExpression(node.left);
            return MissingRecord(storage);
        }

        Value MissingWeakMapBoolean(int source)
        {
            if (N(source).left != 0) DiscardExpression(N(source).left);
            return Boolean(false) with { Defined = Boolean(false).Name };
        }
    }
}
