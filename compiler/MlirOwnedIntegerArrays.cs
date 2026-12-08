using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string Uint16ArrayStorage = "!tsnet.uint16_array";
    internal const string Int32ArrayStorage = "!tsnet.int32_array";
    internal readonly Dictionary<int, string> OwnedIntegerConstructions = [];

    internal static bool OwnedIntegerStorage(string storage) =>
        storage is Uint8ArrayStorage or Uint16ArrayStorage or Int32ArrayStorage;

    internal string OwnedArrayValueStorage(int id, Compiler c)
    {
        var node = get_node(id, c);
        string storage = node.kind == NodeKind.Name ? TypedArrayBindings.GetValueOrDefault(node.symbol) :
            Uint8ArrayLiterals.ContainsKey(id) ? Uint8ArrayStorage : OwnedIntegerConstructions.GetValueOrDefault(id);
        return OwnedIntegerStorage(storage) ? storage : null;
    }

    internal bool OwnedArrayUse(int read, string storage, Compiler c, bool allowRecordField = false)
    {
        int id = Parents.at(read);
        if (id == 0) return false;
        var use = get_node(id, c);
        if (use.left != read) return false;
        if (allowRecordField && use.kind == NodeKind.Property &&
            get_node(Parents.at(id), c).kind == NodeKind.Object) return true;
        if (use.kind == NodeKind.Expression) return true;
        if (use.third != 0 || use.fourth != 0 || use.children != 0) return false;
        if (use.kind == NodeKind.Property && use.right == 0 && is_text(use.name, "length", c))
            return MlirPlainClasses.ReadOnlyUse(id, c, Parents);
        return use.kind == NodeKind.Index && use.right != 0 &&
            (storage != Uint8ArrayStorage || MlirPlainClasses.ReadOnlyUse(id, c, Parents));
    }

    void PlanOwnedIntegerArrays(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var constructors = new Dictionary<int, string>();
        foreach (int id in ids)
        {
            var node = N(id);
            if (node is not { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0 } ||
                N(node.left).kind != NodeKind.BuiltinNamespace) continue;
            int target = get_token(N(node.left).token, c).text;
            string storage = is_text(target, "Uint16Array", c) ? Uint16ArrayStorage :
                is_text(target, "Int32Array", c) ? Int32ArrayStorage : null;
            if (storage == null) continue;
            var length = N(node.children);
            if (node.children == 0 || length.next == 0 && length.kind != NodeKind.Spread &&
                (length.kind == NodeKind.Undefined || length.type != 0 && get_type(length.type, c).kind == TypeKind.Number))
                constructors.Add(id, storage);
        }
        if (constructors.Count == 0) return;

        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var byteLiterals = new Dictionary<int, string>();
        foreach (int id in ids)
            if (TryEncodeByteLiteral(id, c, out string hex)) byteLiterals.Add(id, hex);

        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var calls = MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming)
            .SelectMany(group => group.Calls.Select((call, index) => (call, index, group)))
            .ToDictionary(site => site.call);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var values = new Dictionary<int, string>();
        var bindings = new Dictionary<int, string>();
        var required = new Dictionary<int, string>();
        var pending = new Queue<int>();
        foreach (var (id, storage) in constructors) Queue(id, storage);
        foreach (int id in byteLiterals.Keys) Queue(id, Uint8ArrayStorage);

        while (pending.TryDequeue(out int id))
        {
            if (incoming[id] != 1) return;
            string storage = values[id];
            int parent = Parents.at(id);
            var use = N(parent);
            if (use is { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } &&
                use.left == id && Declarations.TryGetValue(parent, out var declaration) &&
                !declaration.IsVar && !declaration.IsParameter)
            {
                if (!Bind(use.symbol, storage)) return;
            }
            else if (use.kind == NodeKind.Call && use.left != id && calls.TryGetValue(parent, out var site))
            {
                int position = Array.IndexOf(site.group.Arguments[site.index], id);
                if (position < 0) return;
                int parameter = site.group.Function.children;
                for (int index = 0; index < position; index++) parameter = N(parameter).next;
                if (!Bind(N(parameter).symbol, storage)) return;
                foreach (var arguments in site.group.Arguments)
                    if (!Require(arguments[position], storage)) return;
            }
            else if (!OwnedArrayUse(id, storage, c, allowRecordField: true)) return;
        }
        if (required.Any(entry => values.GetValueOrDefault(entry.Key) != entry.Value)) return;
        foreach (var (symbol, storage) in bindings) TypedArrayBindings.Add(symbol, storage);
        foreach (var (id, storage) in constructors) OwnedIntegerConstructions.Add(id, storage);
        foreach (var (id, bytes) in byteLiterals) Uint8ArrayLiterals.TryAdd(id, bytes);

        bool Queue(int id, string storage)
        {
            if (!values.TryAdd(id, storage)) return values[id] == storage;
            pending.Enqueue(id);
            return true;
        }

        bool Require(int id, string storage) => required.TryAdd(id, storage) || required[id] == storage;

        bool Bind(int symbol, string storage)
        {
            if (declarations[symbol].Count() != 1 || TypedArrayBindings.ContainsKey(symbol)) return false;
            var (id, binding) = declarations[symbol].Single();
            if (binding.Scope == 0 ? !module.Contains(id) : Captured.Contains(symbol)) return false;
            if (!bindings.TryAdd(symbol, storage)) return bindings[symbol] == storage;
            return names[symbol].All(read => Queue(read, storage));
        }
    }
}

internal sealed partial class MlirFrontend
{
    static readonly (string Type, string Family, string RuntimeName)[] OwnedArrayFamilies =
    [
        (MlirCapturePlan.Uint16ArrayStorage, "uint16", "Uint16"),
        (MlirCapturePlan.Int32ArrayStorage, "int32", "Int32")
    ];

    static string IntegerArrayFamily(string storage) => storage switch
    {
        MlirCapturePlan.Uint16ArrayStorage => "uint16",
        MlirCapturePlan.Int32ArrayStorage => "int32",
        _ => "uint32"
    };

    void DeclareOwnedArrayHelpers()
    {
        if (captures.Uint8ArrayLiterals.Count != 0)
            module.AppendLine("  func.func private @__tsnet_uint8_array_length(!tsnet.uint8_array) -> f64");
        foreach (var (type, family, _) in OwnedArrayFamilies)
        {
            if (!captures.OwnedIntegerConstructions.ContainsValue(type)) continue;
            module.AppendLine($"  func.func private @__tsnet_new_{family}_array(f64) -> {type}");
            module.AppendLine($"  func.func private @__tsnet_{family}_array_length({type}) -> f64");
            module.AppendLine($"  func.func private @__tsnet_read_{family}_array({type}, f64) -> !tsnet.number");
            module.AppendLine($"  func.func private @__tsnet_write_{family}_array({type}, f64, f64)");
        }
    }

    static void BindOwnedArrayHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_uint8_array_length", new("Tsnet.Runtime", "", "Js", "MlirUint8ArrayLength"));
        foreach (var (_, family, runtimeName) in OwnedArrayFamilies)
        {
            bindings.Add($"__tsnet_new_{family}_array", new("Tsnet.Runtime", "", "Js", $"MlirNew{runtimeName}Array"));
            bindings.Add($"__tsnet_{family}_array_length", new("Tsnet.Runtime", "", "Js", $"Mlir{runtimeName}ArrayLength"));
            bindings.Add($"__tsnet_read_{family}_array", new("Tsnet.Runtime", "", "Js", $"MlirRead{runtimeName}Array"));
            bindings.Add($"__tsnet_write_{family}_array", new("Tsnet.Runtime", "", "Js", $"MlirWrite{runtimeName}Array"));
        }
    }

    sealed partial class Body
    {
        Value ConstructOwnedIntegerArray(Node node, string storage)
        {
            var argument = N(node.children);
            Value length;
            if (argument.kind == NodeKind.Undefined)
            {
                if (argument.left != 0) Expression(argument.left);
                length = Constant(0);
            }
            else length = node.children == 0 ? Constant(0) : NumericValue(Convert(Expression(node.children), "f64", node), node);
            return Call($"__tsnet_new_{IntegerArrayFamily(storage)}_array", storage, length);
        }
    }
}
