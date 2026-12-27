namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        int MissingComparisonLiteral(Node comparison)
        {
            string op = owner.Op(comparison);
            if (op is "==" or "!=")
            {
                if (N(comparison.left).kind == NodeKind.Null) return comparison.left;
                if (N(comparison.right).kind == NodeKind.Null) return comparison.right;
            }
            if (owner.NoDynamic && op is "===" or "!==" or "==" or "!=")
            {
                if (N(comparison.left) is { kind: NodeKind.Undefined, left: 0 }) return comparison.left;
                if (N(comparison.right) is { kind: NodeKind.Undefined, left: 0 }) return comparison.right;
                if (N(comparison.left).kind == NodeKind.Null &&
                    (owner.captures.IsNumberStringIndexedRead(N(comparison.right), C) ||
                     owner.captures.IsPackedPrimitive(comparison.right, C))) return comparison.left;
                if (N(comparison.right).kind == NodeKind.Null &&
                    (owner.captures.IsNumberStringIndexedRead(N(comparison.left), C) ||
                     owner.captures.IsPackedPrimitive(comparison.left, C))) return comparison.right;
            }
            return 0;
        }

        Value CompareWithMissingLiteral(Node comparison, int literal, Value operand)
        {
            string op = owner.Op(comparison);
            if (operand.Type == StringOrByteViewStorage && N(literal).kind == NodeKind.Undefined)
            {
                var equal = CompareStringOrByteView(operand, new("", "void", Missing: true), comparison);
                return op is "===" or "==" ? equal : Not(equal);
            }
            if (operand is { Type: "void", Missing: true })
                return Boolean(op is "==" or "===");
            if (Tsnet.Mlir.MlirClrType.ImportIndex(operand.Type) > 0 && N(literal).kind == NodeKind.Undefined)
            {
                if (op is "===" or "!==") return Boolean(op == "!==");
                Value hasValue = Truthy(operand, comparison);
                return op == "==" ? Not(hasValue) : hasValue;
            }
            bool looseStringNull = owner.NoDynamic && operand.Type == "!tsnet.string" && op is "==" or "!=";
            if (looseStringNull && operand.NullableString)
            {
                Value present = NonNullString(operand);
                return op == "==" ? Not(present) : present;
            }
            if (looseStringNull || (N(literal).kind == NodeKind.Undefined ? Paired(operand.Type) : operand.Type is "f64" or "i1"))
                return op is "==" or "===" ? Not(Defined(operand)) : Defined(operand);
            var missing = operand.Type == PrimitiveValueStorage
                ? PrimitiveArgument(literal) : ExpressionCore(literal);
            return comparison.left == literal
                ? BinaryValues(comparison, missing, operand) : BinaryValues(comparison, operand, missing);
        }

        Value OptionalNumberOperand(int id, Node source, bool exact = false)
        {
            if (id != 0)
            {
                var node = N(id);
                if (node.kind != NodeKind.Undefined)
                {
                    var value = Expression(id);
                    if (exact && (value.Type != "f64" || value.Addition != null))
                        throw RejectTyped(source, "This operation requires a typed numeric argument");
                    return Convert(value, "f64", source);
                }
                if (node.left != 0) DiscardExpression(node.left);
            }
            return Constant(0) with { Defined = Boolean(false).Name };
        }
    }
}
