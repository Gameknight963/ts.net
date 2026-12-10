using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string PrimitiveValueStorage = "!tsnet.primitive_value";
    internal readonly Dictionary<int, (TypeKind Type, bool MayBeUndefined)> PrimitiveReads = [];
    internal readonly HashSet<int> PrimitiveMissingComparisons = [];
}

internal sealed partial class MlirPlainClasses
{
    internal sealed record PrimitiveUse(Dictionary<int, TypeKind> Reads, HashSet<int> MissingComparisons,
        bool MayBeUndefined = false, HashSet<int> Inspectors = null);

    internal static PrimitiveUse PrimitiveCallbackReads(int symbol, IEnumerable<int> references,
        Compiler c, MlirCapturePlan captures, int[] incoming, IReadOnlyDictionary<int, int> inspectorInputs = null,
        bool numberOrString = false)
    {
        Node N(int id) => get_node(id, c);
        var result = new Dictionary<int, TypeKind>();
        var comparisons = new HashSet<int>();
        HashSet<int> inspectors = null;
        foreach (int read in references)
        {
            if (incoming[read] != 1) return null;
            int parentId = captures.Parents.at(read);
            var parent = N(parentId);
            if (captures.PlainClasses.PrimitiveRecordInputs.Contains(read)) continue;
            if (parent.kind == NodeKind.TypeOf && parent.left == read) continue;
            if (IsCertifiedArrayTest(parent, c) && parent.children == read) continue;
            if (IsTruthRead(read, c, captures.Parents, incoming)) continue;
            if (inspectorInputs?.TryGetValue(read, out int inspector) == true)
            {
                (inspectors ??= []).Add(inspector);
                continue;
            }
            if (incoming[parentId] == 1 && IsPrimitiveMissingComparison(parent, read, c))
            {
                comparisons.Add(parentId);
                continue;
            }
            if (!ReadOnlyUse(read, c, captures.Parents) ||
                TypeOfGuardedRead(read, symbol, c, captures.Parents, incoming, numberOrString) is not {} type) return null;
            result.Add(read, type);
        }
        return new(result, comparisons, MayBeUndefined: numberOrString, Inspectors: inspectors);
    }

    static bool IsPrimitiveMissingComparison(Node expression, int value, Compiler c) =>
        expression is { kind: NodeKind.Binary, third: 0, fourth: 0, children: 0 } &&
        (expression.left == value || expression.right == value) &&
        (is_text(get_token(expression.token, c).text, "===", c) ||
         is_text(get_token(expression.token, c).text, "!==", c)) &&
        MlirCapturePlan.IsMissingOwnedArrayValue(expression.left == value ? expression.right : expression.left, c);

    internal static bool IsCertifiedArrayTest(Node call, Compiler c) =>
        call is { kind: NodeKind.Call, left: not 0, children: not 0, right: 0, third: 0, fourth: 0 } &&
        get_node(call.left, c) is { kind: NodeKind.Property, array_is_array_proof: true } &&
        get_node(call.children, c) is { kind: not NodeKind.Spread, next: 0 };

    static TypeKind? TypeOfGuardedRead(int read, int symbol, Compiler c, Vector<int> parents, int[] incoming,
        bool numberOrString = false)
    {
        Node N(int id) => get_node(id, c);
        for (int child = read, ancestor = parents.at(read); ancestor != 0; child = ancestor, ancestor = parents.at(ancestor))
        {
            if (incoming[child] != 1 || incoming[ancestor] != 1) return null;
            var branch = N(ancestor);
            if (branch.kind == NodeKind.Function) break;
            if (branch.kind is not (NodeKind.If or NodeKind.Conditional) ||
                child != branch.right && child != branch.third || branch.left == 0 || incoming[branch.left] != 1) continue;
            var test = N(branch.left);
            if (test is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                incoming[test.left] != 1 || incoming[test.right] != 1) continue;
            int op = get_token(test.token, c).text;
            bool matches = child == branch.right ? is_text(op, "===", c) : is_text(op, "!==", c);
            if (!matches && (!numberOrString ||
                !(child == branch.right ? is_text(op, "!==", c) : is_text(op, "===", c)))) continue;
            var left = N(test.left);
            var right = N(test.right);
            if (right.kind == NodeKind.TypeOf) (left, right) = (right, left);
            if (left is not { kind: NodeKind.TypeOf, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                right is not { kind: NodeKind.String, left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                incoming[left.left] != 1 ||
                N(left.left) is not { kind: NodeKind.Name } name || name.symbol != symbol) continue;
            int tag = get_token(right.token, c).text;
            if (is_text(tag, "number", c)) return matches ? TypeKind.Number : TypeKind.String;
            if (is_text(tag, "string", c)) return matches ? TypeKind.String : TypeKind.Number;
            if (matches && is_text(tag, "boolean", c)) return TypeKind.Boolean;
        }
        return null;
    }
}

internal sealed partial class MlirFrontend
{
    const string PrimitiveValueStorage = MlirCapturePlan.PrimitiveValueStorage;

    void DeclarePrimitiveValues()
    {
        if (!captures.ClosedScalarParameters.ContainsValue(PrimitiveValueStorage) &&
            captures.NumberStringIterations.Count == 0) return;
        module.AppendLine("""
          func.func private @__tsnet_primitive_undefined() -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_null() -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_number(!tsnet.number) -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_string(!tsnet.optional_string) -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_boolean(!tsnet.optional_boolean) -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_typeof(!tsnet.primitive_value) -> !tsnet.string
          func.func private @__tsnet_primitive_as_number(!tsnet.primitive_value) -> f64
          func.func private @__tsnet_primitive_as_string(!tsnet.primitive_value) -> !tsnet.string
          func.func private @__tsnet_primitive_as_boolean(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_is_null(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_is_undefined(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_truthy(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_strict_equal(!tsnet.primitive_value, !tsnet.primitive_value) -> i1
        """);
    }

    static void BindPrimitiveValues(Dictionary<string, MlirExternalBinding> bindings)
    {
        foreach (var (name, method) in new (string, string)[]
        {
            ("undefined", "Undefined"), ("null", "Null"), ("number", "Number"), ("string", "String"),
            ("boolean", "Boolean"), ("typeof", "TypeOf"),
            ("as_number", "AsNumber"), ("as_string", "AsString"), ("as_boolean", "AsBoolean"),
            ("is_null", "IsNull"), ("is_undefined", "IsUndefined"), ("truthy", "IsTruthy"),
            ("strict_equal", "StrictEquals")
        })
            bindings.Add($"__tsnet_primitive_{name}", new("Tsnet.Runtime", "", "PrimitiveValue", method));
    }

    sealed partial class Body
    {
        bool IsPrimitiveParameter(int symbol) =>
            owner.captures.ClosedScalarParameters.GetValueOrDefault(symbol) == PrimitiveValueStorage;

        bool IsPrimitiveArrayTest(Node call) => owner.NoDynamic &&
            MlirPlainClasses.IsCertifiedArrayTest(call, C) &&
            N(call.children) is { kind: NodeKind.Name } argument &&
            (IsPrimitiveParameter(argument.symbol) || owner.captures.NumberStringIterationBindings.Contains(argument.symbol));

        bool IsProjectedPrimitiveString(int id) =>
            owner.captures.PrimitiveReads.TryGetValue(id, out var read) && read.Type == TypeKind.String;

        Value PrimitiveArgument(int id)
        {
            var node = N(id);
            if (id == 0 || node.kind == NodeKind.Undefined)
            {
                if (node.left != 0) DiscardExpression(node.left);
                return Call("__tsnet_primitive_undefined", PrimitiveValueStorage);
            }
            if (node.kind == NodeKind.Null)
                return Call("__tsnet_primitive_null", PrimitiveValueStorage);
            return PackPrimitive(Expression(id), node);
        }

        Value PackPrimitive(Value value, Node node)
        {
            if (value.Type == PrimitiveValueStorage) return value;
            string tag = value.Type switch
            {
                "f64" => "number",
                "!tsnet.string" => "string",
                "i1" => "boolean",
                _ => null
            };
            if (tag == null || value.Addition != null)
                throw RejectTyped(node, "Expected a proven primitive value");
            return Call($"__tsnet_primitive_{tag}", PrimitiveValueStorage, Pack(value));
        }

        Value ReadPrimitive(Value value, (TypeKind Type, bool MayBeUndefined) read)
        {
            var scalar = read.Type switch
            {
                TypeKind.Number => Call("__tsnet_primitive_as_number", "f64", value),
                TypeKind.String => Call("__tsnet_primitive_as_string", "!tsnet.string", value),
                _ => Call("__tsnet_primitive_as_boolean", "i1", value)
            };
            return read.MayBeUndefined
                ? scalar with { Defined = Not(Call("__tsnet_primitive_is_undefined", "i1", value)).Name }
                : scalar;
        }

        Value CompareMissingPrimitive(Node node)
        {
            bool literalOnLeft = MlirCapturePlan.IsMissingOwnedArrayValue(node.left, C);
            var literal = N(literalOnLeft ? node.left : node.right);
            var primitive = Expression(literalOnLeft ? node.right : node.left);
            var equal = Call(literal.kind == NodeKind.Null ? "__tsnet_primitive_is_null" : "__tsnet_primitive_is_undefined",
                "i1", primitive);
            return owner.Op(node) == "!==" ? Not(equal) : equal;
        }
    }
}
