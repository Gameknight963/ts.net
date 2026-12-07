using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string Uint32ArrayStorage = "!tsnet.uint32_array";
    internal readonly HashSet<int> Uint32Arrays = [];
    internal readonly Dictionary<int, int> Uint32Constructions = [];

    void PlanTypedArrays(Compiler compiler)
    {
        var aliases = new Dictionary<int, List<int>>();
        var typed = new Queue<int>();
        foreach (var group in Declarations.Values.GroupBy(binding => binding.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var binding = group.Single();
            var declaration = binding.Source;
            if (binding.IsVar || binding.IsParameter || declaration.kind != NodeKind.Variable ||
                !declaration.constant || declaration.left == 0 || declaration.fourth != 0 ||
                binding.Scope != 0 && Captured.Contains(declaration.symbol))
                continue;

            var initializer = get_node(declaration.left, compiler);
            if (initializer.kind == NodeKind.Name)
            {
                if (!aliases.TryGetValue(initializer.symbol, out var destinations))
                    aliases.Add(initializer.symbol, destinations = []);
                destinations.Add(declaration.symbol);
                continue;
            }
            if (initializer.kind != NodeKind.Construct || initializer.left == 0) continue;
            var constructor = get_node(initializer.left, compiler);
            if (constructor.kind != NodeKind.BuiltinNamespace ||
                !is_text(get_token(constructor.token, compiler).text, "Uint32Array", compiler))
                continue;

            int length = 0;
            if (initializer.children != 0)
            {
                var size = get_node(initializer.children, compiler);
                if (size.kind != NodeKind.Number || size.next != 0) continue;
                double value = number(get_token(size.token, compiler).text, compiler);
                if (!double.IsFinite(value) || value < 0 || value > int.MaxValue || Math.Truncate(value) != value) continue;
                length = (int)value;
            }
            Uint32Constructions.TryAdd(declaration.left, length);
            if (Uint32Arrays.Add(declaration.symbol)) typed.Enqueue(declaration.symbol);
        }
        while (typed.TryDequeue(out int symbol))
            if (aliases.TryGetValue(symbol, out var destinations))
                foreach (int destination in destinations)
                    if (Uint32Arrays.Add(destination)) typed.Enqueue(destination);
    }
}

internal sealed partial class MlirFrontend
{
    const string Uint32ArrayStorage = MlirCapturePlan.Uint32ArrayStorage;

    sealed partial class Body
    {
        Reference TypedArrayReference(Value array, Node node)
        {
            if (node.kind == NodeKind.Index)
            {
                var key = Expression(node.right);
                if (key.Type != "f64") throw Error(node, "Dynamic code is disabled. A Uint32Array index requires a number");
                return new(array, key, true);
            }
            if (node.kind == NodeKind.Property && node.right == 0 && node.fourth == 0 && owner.Text(node.name) == "length")
                return new(array, default, false);
            throw Error(node, "Dynamic code is disabled. This Uint32Array property requires the compatibility path");
        }

        Value TypedArrayRead(Reference reference, Node node) =>
            reference.Numeric
                ? Unpack(Call("__tsnet_read_uint32_array", "!tsnet.number", reference.Receiver, NumericValue(reference.Key, node)))
                : Call("__tsnet_uint32_array_length", "f64", reference.Receiver);

        void TypedArrayWrite(Reference reference, Value value, Node node)
        {
            if (!reference.Numeric) throw Error(node, "Cannot assign to Uint32Array.length");
            var key = reference.Key;
            if (key.Defined != null)
                key = Instruction($"\"tsnet.proven_number\"({key.Name}, {key.Defined}) : (f64, i1) -> f64", "f64");
            var number = NumericValue(Convert(value, "f64", node), node);
            Effect("__tsnet_write_uint32_array", reference.Receiver, key, number);
        }
    }
}
