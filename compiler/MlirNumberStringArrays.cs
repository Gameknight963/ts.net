using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string NumberStringArrayStorage = "!tsnet.number_string_array";
    internal readonly HashSet<int> NumberStringArrayLiterals = [];

    static bool IsNumberStringArrayLiteral(int id, Compiler c) =>
        get_node(id, c) is { kind: NodeKind.Array } literal &&
        MlirPlainClasses.CallbackNodes(c, literal.children).All(item =>
        {
            var value = get_node(item, c);
            return value.kind == NodeKind.Undefined ||
                value.kind != NodeKind.Spread && value.type != 0 &&
                get_type(value.type, c).kind is TypeKind.Number or TypeKind.String;
        });
}

internal sealed partial class MlirFrontend
{
    const string NumberStringArrayStorage = MlirCapturePlan.NumberStringArrayStorage;

    void DeclareNumberStringArrays()
    {
        if (!NoDynamic) return;
        module.AppendLine("""
          func.func private @__tsnet_new_number_string_array(f64) -> !tsnet.number_string_array
          func.func private @__tsnet_number_string_array_length(!tsnet.number_string_array) -> f64
          func.func private @__tsnet_number_string_write_number(!tsnet.number_string_array, !tsnet.number, !tsnet.number)
          func.func private @__tsnet_number_string_write_string(!tsnet.number_string_array, !tsnet.number, !tsnet.optional_string)
          func.func private @__tsnet_number_string_push_number(!tsnet.number_string_array, !tsnet.number) -> f64
          func.func private @__tsnet_number_string_push_string(!tsnet.number_string_array, !tsnet.optional_string) -> f64
          func.func private @__tsnet_number_string_discard_pop(!tsnet.number_string_array)
          func.func private @__tsnet_number_string_update(!tsnet.number_string_array, !tsnet.number, i1, i1) -> f64
          func.func private @__tsnet_number_string_typeof(!tsnet.number_string_array, !tsnet.number) -> !tsnet.string
        """);
    }

    static void BindNumberStringArrays(Dictionary<string, MlirExternalBinding> bindings)
    {
        foreach (var (name, method) in new (string, string)[]
        {
            ("new_number_string_array", "Create"), ("number_string_array_length", "Length"),
            ("number_string_write_number", "WriteNumber"), ("number_string_write_string", "WriteString"),
            ("number_string_push_number", "PushNumber"), ("number_string_push_string", "PushString"),
            ("number_string_discard_pop", "DiscardPop"), ("number_string_update", "Update"), ("number_string_typeof", "TypeOf")
        })
            bindings.Add($"__tsnet_{name}", new("Tsnet.Runtime", "", "TypedNumberStringArray", method));
    }

    sealed partial class Body
    {
        bool TryNumberStringArrayOperation(int id, Node node, bool discardResult, out Value result)
        {
            result = default;
            if (owner.captures.NumberStringArrayLiterals.Count == 0) return false;
            if (owner.captures.NumberStringArrayLiterals.Contains(id))
            {
                var items = MlirPlainClasses.CallbackNodes(C, node.children).ToArray();
                result = Call("__tsnet_new_number_string_array", NumberStringArrayStorage, Constant(items.Length));
                for (int index = 0; index < items.Length; index++)
                {
                    int item = items[index];
                    if (N(item).kind == NodeKind.Undefined && owner.Op(N(item)) == "hole") continue;
                    StoreNumberStringElement(result, Pack(Constant(index)), NumberStringElement(item, node));
                }
                return true;
            }

            if (node is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0 } &&
                NumberStringArrayName(node.left) && owner.Text(node.name) == "length")
            {
                result = Call("__tsnet_number_string_array_length", "f64", Expression(node.left));
                return true;
            }
            if (node is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } &&
                N(node.left) is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0 } method &&
                NumberStringArrayName(method.left))
            {
                if (owner.Text(method.name) == "push" &&
                    N(node.children) is { kind: not NodeKind.Spread, next: 0 })
                {
                    var array = Expression(method.left);
                    if (node.children == 0)
                        result = Call("__tsnet_number_string_array_length", "f64", array);
                    else
                    {
                        var value = NumberStringElement(node.children, node);
                        string runtimeName = value.Type == "f64" ? "__tsnet_number_string_push_number" : "__tsnet_number_string_push_string";
                        result = Call(runtimeName, "f64", array, Pack(value));
                    }
                    return true;
                }
                if (owner.Text(method.name) == "pop" && node.children == 0 && discardResult)
                {
                    Effect("__tsnet_number_string_discard_pop", Expression(method.left));
                    result = new("", "void");
                    return true;
                }
                return false;
            }
            if (node.kind is not (NodeKind.Assign or NodeKind.Update or NodeKind.TypeOf)) return false;
            var target = N(node.left);
            if (target.kind == NodeKind.Assert) target = N(target.left);
            if (target is not { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0 } ||
                !NumberStringArrayName(target.left)) return false;
            if (node.kind == NodeKind.Assign && owner.Op(node) != "=") return false;

            var receiver = Expression(target.left);
            var indexValue = N(target.right);
            if (indexValue.kind != NodeKind.Undefined &&
                (indexValue.type == 0 || get_type(indexValue.type, C).kind != TypeKind.Number))
                throw RejectTyped(indexValue, "Mixed array indices require a numeric value");
            var key = Pack(OptionalNumberOperand(target.right, target));
            if (node.kind == NodeKind.TypeOf)
                result = Call("__tsnet_number_string_typeof", "!tsnet.string", receiver, key);
            else if (node.kind == NodeKind.Update)
                result = Call("__tsnet_number_string_update", "f64", receiver, key,
                    Boolean(owner.Op(node) == "++"), Boolean(node.constant));
            else
            {
                result = NumberStringElement(node.right, node);
                StoreNumberStringElement(receiver, key, result);
            }
            return true;
        }

        bool NumberStringArrayName(int id) =>
            N(id) is { kind: NodeKind.Name } name &&
            owner.captures.TypedArrayBindings.GetValueOrDefault(name.symbol) == NumberStringArrayStorage;

        Value NumberStringElement(int id, Node source)
        {
            var value = N(id).kind == NodeKind.Undefined ? OptionalNumberOperand(id, source) : Expression(id);
            if (value.Type is not ("f64" or "!tsnet.string") || value.Addition != null)
                throw RejectTyped(source, "Mixed array elements require a number or string");
            return value;
        }

        void StoreNumberStringElement(Value array, Value key, Value value) =>
            Effect(value.Type == "f64" ? "__tsnet_number_string_write_number" : "__tsnet_number_string_write_string",
                array, key, Pack(value));
    }
}
