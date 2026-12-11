using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> StringOrByteViewLocals = [];
    internal readonly HashSet<int> StringOrByteViewInitializers = [];
}

internal sealed partial class MlirFrontend
{
    const string StringOrByteViewStorage = "!tsnet.string_or_byte_view";

    void DeclareStringOrByteViews()
    {
        if (captures.StringOrByteViewInitializers.Count == 0) return;
        module.AppendLine("""
          func.func private @__tsnet_text_or_bytes_from_text(!tsnet.optional_string) -> !tsnet.string_or_byte_view
          func.func private @__tsnet_text_or_bytes_from_view(!tsnet.byte_view) -> !tsnet.string_or_byte_view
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
            ("from_text", "FromString"), ("from_view", "FromBytes"),
            ("truthy", "IsTruthy"), ("typeof", "TypeOf"), ("equals_text", "EqualsString"),
            ("length", "Length"), ("short_circuit", "ShortCircuitValue")
        })
            bindings.Add($"__tsnet_text_or_bytes_{name}", new("Tsnet.Runtime", "", "StringOrByteView", method));
    }

    sealed partial class Body
    {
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
    }
}
