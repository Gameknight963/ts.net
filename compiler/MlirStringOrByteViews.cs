using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string StringOrByteViewStorage = "!tsnet.string_or_byte_view";
    internal readonly HashSet<int> StringOrByteViewLocals = [];
    internal readonly HashSet<int> StringOrByteViewInitializers = [];
    internal readonly HashSet<int> ByteLengthNumberFallbacks = [];
    readonly Dictionary<int, int> byteLengthSources = [];
    internal readonly HashSet<(int Argument, int Parameter)> ByteLengthNumberArguments = [];

    internal bool IsStringOrByteView(int id, Compiler c) =>
        get_node(id, c) is { kind: NodeKind.Name } name &&
        (StringOrByteViewLocals.Contains(name.symbol) || IsStringOrByteViewParameter(name.symbol)) ||
        PlainClasses.Reads.GetValueOrDefault(id)?.Storage == StringOrByteViewStorage;

    internal bool IsStringOrByteViewParameter(int symbol) =>
        ClosedScalarParameters.GetValueOrDefault(symbol) == StringOrByteViewStorage;

    void PlanMixedPrimitiveParameters(Compiler c)
    {
        if (StringOrByteViewLocals.Count == 0) return;
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var selected = new List<(int Symbol, string Storage)>();
        foreach (var (function, _, arguments) in MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming,
                     canOmit: OrdinaryForwardingParameter))
        {
            int position = 0;
            foreach (int id in MlirPlainClasses.CallbackNodes(c, function.children))
            {
                var parameter = N(id);
                int index = position++;
                int symbol = parameter.symbol;
                if (!OrdinaryForwardingParameter(parameter) || declarations[symbol].Count() != 1 ||
                    Captured.Contains(symbol) || BindingAlreadyTyped(symbol) || ClosedScalarParameters.ContainsKey(symbol) ||
                    StringOrRegExpParameters.Contains(symbol) || RegExpBindings.Contains(symbol) ||
                    StringDefaultParameters.Contains(symbol) || StringFallbackParameters.Contains(symbol) ||
                    Uint8ArrayParameters.Contains(symbol) || ErrorBindings.Contains(symbol) ||
                    !names[symbol].All(read => incoming[read] == 1 &&
                        MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true))) continue;

                var inputs = arguments.Select(site => site[index]);
                bool UnionInput(int input) => input != 0 && incoming[input] == 1 && IsStringOrByteView(input, c);
                if (inputs.Any(UnionInput) &&
                    inputs.All(input => UnionInput(input) || IsMissingOwnedArrayArgument(input, c)))
                    selected.Add((symbol, StringOrByteViewStorage));
                else if (inputs.Any(input => IsPackedPrimitive(input, c)) &&
                    inputs.All(input => (input == 0 || incoming[input] == 1) && CanPackPrimitive(input, c)))
                    selected.Add((symbol, PrimitiveValueStorage));
            }
        }
        foreach (var (symbol, storage) in selected) ClosedScalarParameters.TryAdd(symbol, storage);
        if (selected.Count != 0) PlanStringOrByteViewAliases(c);
    }

    void PlanStringOrByteViewAliases(Compiler c)
    {
        if (StringOrByteViewLocals.Count == 0) return;
        Node N(int id) => get_node(id, c);
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var unique = Declarations.GroupBy(entry => entry.Value.Storage.symbol)
            .Where(group => group.Count() == 1).Select(group => group.Single());
        var aliases = new Dictionary<int, KeyValuePair<int, MlirLexicalBinding>>();
        var pending = new Queue<int>();
        bool StableUnion(int symbol) => IsStringOrByteViewParameter(symbol) ||
            StringOrByteViewLocals.Contains(symbol) &&
            Bindings.TryGetValue(symbol, out var binding) && binding.Source.constant;
        // Seed copies from proved values, then follow aliases without inferring
        // storage from annotations. Field reads become seeds after layout selection.
        foreach (var entry in unique)
        {
            var binding = entry.Value;
            if (binding is not { IsParameter: false, IsVar: false, Scope: > 0 } ||
                binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } local ||
                incoming[local.left] != 1 || Captured.Contains(local.symbol) || BindingAlreadyTyped(local.symbol) ||
                StringOrByteViewLocals.Contains(local.symbol)) continue;
            aliases.Add(local.left, entry);
            if (IsStringOrByteView(local.left, c)) pending.Enqueue(local.left);
        }
        while (pending.TryDequeue(out int source))
        {
            if (!aliases.Remove(source, out var entry)) continue;
            int symbol = entry.Value.Storage.symbol;
            var reads = names[symbol];
            if (!reads.All(read => BindingPrecedes(entry.Key, read, incoming, c) &&
                    MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true))) continue;
            StringOrByteViewLocals.Add(symbol);
            foreach (int read in reads)
                if (aliases.ContainsKey(read)) pending.Enqueue(read);
        }

        foreach (var (initializer, entry) in aliases)
        {
            int source = ByteLengthSource(initializer, c, incoming);
            if (source == 0 || !StableUnion(source)) continue;
            int symbol = entry.Value.Storage.symbol;
            var reads = names[symbol];
            if (!reads.All(read => BindingPrecedes(entry.Key, read, incoming, c) &&
                    MlirPlainClasses.ReadOnlyUse(read, c, Parents))) continue;
            PrimitiveLocals.Add(symbol);
            byteLengthSources.TryAdd(symbol, source);
            foreach (int read in reads)
            {
                if (InsideTruthyArm(read, symbol, c, incoming))
                    PrimitiveReads.TryAdd(read, (TypeKind.Number, false));
                int parent = Parents.at(read);
                if (incoming[parent] == 1 && N(parent) is { kind: NodeKind.Binary, right: not 0 } fallback &&
                    fallback.left == read && is_text(get_token(fallback.token, c).text, "||", c) &&
                    N(fallback.right) is { type: not 0 } alternative && get_type(alternative.type, c).kind == TypeKind.Number)
                    ByteLengthNumberFallbacks.Add(parent);
            }
        }
        foreach (var (initializer, entry) in aliases)
        {
            if (!IsPackedPrimitive(initializer, c)) continue;
            int symbol = entry.Value.Storage.symbol;
            if (names[symbol].All(read => BindingPrecedes(entry.Key, read, incoming, c) &&
                    MlirPlainClasses.ReadOnlyUse(read, c, Parents))) PrimitiveLocals.Add(symbol);
        }
    }

    static int ByteLengthSource(int initializer, Compiler c, int[] incoming)
    {
        if (incoming[initializer] != 1 ||
            get_node(initializer, c) is not
                { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } test ||
            !is_text(get_token(test.token, c).text, "&&", c) ||
            incoming[test.left] != 1 || incoming[test.right] != 1 ||
            get_node(test.left, c) is not { kind: NodeKind.Name } source ||
            get_node(test.right, c) is not
                { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } length ||
            !is_text(length.name, "length", c) || incoming[length.left] != 1 ||
            get_node(length.left, c) is not { kind: NodeKind.Name } receiver || receiver.symbol != source.symbol)
            return 0;
        return source.symbol;
    }

    // The immediate branch controls the observation. In particular, a do
    // loop may enter its body before testing the value.
    bool InsideTruthyArm(int read, int symbol, Compiler c, int[] incoming)
    {
        for (int child = read, parent = Parents.at(read); parent != 0; child = parent, parent = Parents.at(parent))
        {
            if (incoming[child] != 1 || incoming[parent] != 1) return false;
            var node = get_node(parent, c);
            if (node.kind == NodeKind.Function) return false;
            int test = node.kind switch
            {
                NodeKind.If or NodeKind.While or NodeKind.Conditional when node.right == child => node.left,
                NodeKind.For when node.fourth == child => node.right,
                NodeKind.Binary when node.right == child && is_text(get_token(node.token, c).text, "&&", c) => node.left,
                _ => 0
            };
            if (test != 0 && incoming[test] == 1 &&
                get_node(test, c) is { kind: NodeKind.Name } name && name.symbol == symbol) return true;
        }
        return false;
    }

    void PlanByteLengthNumberArguments(Compiler c)
    {
        if (byteLengthSources.Count == 0) return;
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        foreach (var (function, _, arguments) in MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming))
        {
            if (function is not { left: not 0, right: 0, fourth: 0, internal_continuation: false }) continue;
            int position = 0;
            foreach (int id in MlirPlainClasses.CallbackNodes(c, function.children))
            {
                var parameter = N(id);
                int index = position++;
                int symbol = parameter.symbol;
                if (!OrdinaryForwardingParameter(parameter) || parameter.type == 0 ||
                    get_type(parameter.type, c).kind != TypeKind.Number || Captured.Contains(symbol)) continue;
                var lengths = arguments.Select(site => site[index]).Where(input => input != 0 && incoming[input] == 1 &&
                    N(input) is { kind: NodeKind.Name } length && byteLengthSources.ContainsKey(length.symbol)).ToArray();
                if (lengths.Length == 0 || !names[symbol].All(read => ObservesOnlyNumbers(read, symbol))) continue;
                foreach (int length in lengths) ByteLengthNumberArguments.Add((length, symbol));
            }
        }

        bool ObservesOnlyNumbers(int read, int symbol)
        {
            if (incoming[read] != 1) return false;
            if (MlirPlainClasses.IsTruthRead(read, c, Parents, incoming)) return true;
            if (!InsideTruthyArm(read, symbol, c, incoming)) return false;
            var use = N(Parents.at(read));
            // Each subsequent write must preserve numeric storage, even if
            // it makes the value falsy before another read in the same arm.
            if (use.kind == NodeKind.Assign && use.left == read)
                return is_text(get_token(use.token, c).text, ">>>=", c);
            return MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true);
        }
    }
}

internal sealed partial class MlirFrontend
{
    const string StringOrByteViewStorage = MlirCapturePlan.StringOrByteViewStorage;

    void DeclareStringOrByteViews()
    {
        if (captures.StringOrByteViewInitializers.Count == 0) return;
        module.AppendLine("""
          func.func private @__tsnet_text_or_bytes_from_text(!tsnet.optional_string) -> !tsnet.string_or_byte_view
          func.func private @__tsnet_text_or_bytes_from_view(!tsnet.byte_view) -> !tsnet.string_or_byte_view
          func.func private @__tsnet_text_or_bytes_as_view(!tsnet.string_or_byte_view) -> !tsnet.byte_view
          func.func private @__tsnet_text_or_bytes_truthy(!tsnet.string_or_byte_view) -> i1
          func.func private @__tsnet_text_or_bytes_typeof(!tsnet.string_or_byte_view) -> !tsnet.string
          func.func private @__tsnet_text_or_bytes_equals_text(!tsnet.string_or_byte_view, !tsnet.optional_string) -> i1
          func.func private @__tsnet_text_or_bytes_length(!tsnet.string_or_byte_view) -> f64
          func.func private @__tsnet_text_or_bytes_short_circuit(!tsnet.string_or_byte_view) -> !tsnet.primitive_value
        """);
    }

    static void BindStringOrByteViews(Dictionary<string, MlirExternalBinding> bindings)
    {
        foreach (var (name, method) in new (string, string)[]
        {
            ("from_text", "FromString"), ("from_view", "FromBytes"), ("as_view", "AsBytes"),
            ("truthy", "IsTruthy"), ("typeof", "TypeOf"), ("equals_text", "EqualsString"),
            ("length", "Length"), ("short_circuit", "ShortCircuitValue")
        })
            bindings.Add($"__tsnet_text_or_bytes_{name}", new("Tsnet.Runtime", "", "StringOrByteView", method));
    }

    sealed partial class Body
    {
        Value StringOrByteViewArgument(int id) => MlirCapturePlan.IsMissingOwnedArrayArgument(id, C)
            ? Call("__tsnet_text_or_bytes_from_text", StringOrByteViewStorage, Pack(StringOperand(0)))
            : Expression(id);

        Value StringOrByteViewInitializer(Node node)
        {
            var text = Expression(node.left);
            if (text.Type != "!tsnet.string" || text.Addition != null)
                throw RejectTyped(node, "A short-circuited byte array needs a proven string operand");
            var prior = initialized;
            initialized = new(prior);
            try
            {
                return Merge(Truthy(text, node),
                    () => Call("__tsnet_text_or_bytes_from_view", StringOrByteViewStorage,
                        AsOptionalArrayView(Expression(node.right), ByteViewStorage, node)),
                    () => Call("__tsnet_text_or_bytes_from_text", StringOrByteViewStorage, Pack(text)), node);
            }
            finally { initialized = prior; }
        }

        Value CompareStringOrByteView(Value union, Value other, Node node)
        {
            if (other.Missing) other = Convert(other, "!tsnet.string", node);
            if (other.Type != "!tsnet.string" || other.Addition != null)
                throw RejectTyped(node, "This comparison needs a proven string or undefined");
            return Call("__tsnet_text_or_bytes_equals_text", "i1", union, Pack(other));
        }

        Value ShortCircuitStringOrByteView(Value value, Value condition, Node node)
        {
            var prior = initialized;
            initialized = new(prior);
            try
            {
                return Merge(condition, () => PrimitiveArgument(node.right),
                    () => Call("__tsnet_text_or_bytes_short_circuit", PrimitiveValueStorage, value), node);
            }
            finally { initialized = prior; }
        }

        Value ByteLengthNumberFallback(Value length, Value condition, Node node, int fallback)
        {
            var prior = initialized;
            initialized = new(prior);
            try
            {
                // The only truthy arm of a guarded byte length is a number.
                return Merge(condition, () => Call("__tsnet_primitive_as_number", "f64", length),
                    () => fallback == 0 ? Constant(0) : Expect(Expression(fallback), "f64", node), node);
            }
            finally { initialized = prior; }
        }

        Value ByteLengthNumberArgument(int id)
        {
            var node = N(id);
            var value = Expression(id);
            if (value.Type == "f64") return value;
            if (value.Type != PrimitiveValueStorage)
                throw RejectTyped(node, "The byte length argument needs a typed number or primitive");
            return ByteLengthNumberFallback(value, Truthy(value, node), node, fallback: 0);
        }
    }
}
