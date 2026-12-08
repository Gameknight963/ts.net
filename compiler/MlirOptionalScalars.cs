namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        int LooseNullOperand(Node comparison)
        {
            if (N(comparison.left).kind == NodeKind.Null && owner.Op(comparison) is "==" or "!=")
                return comparison.right;
            if (N(comparison.right).kind == NodeKind.Null && owner.Op(comparison) is "==" or "!=")
                return comparison.left;
            return 0;
        }

        Value CompareWithNull(Node comparison, Value operand)
        {
            if (operand.Type is "f64" or "i1")
                return owner.Op(comparison) == "==" ? Not(Defined(operand)) : Defined(operand);
            var nullValue = ExpressionCore(N(comparison.left).kind == NodeKind.Null ? comparison.left : comparison.right);
            return N(comparison.left).kind == NodeKind.Null
                ? BinaryValues(comparison, nullValue, operand) : BinaryValues(comparison, operand, nullValue);
        }

        Value OptionalNumberOperand(int id, Node source)
        {
            if (id != 0)
            {
                var node = N(id);
                if (node.kind != NodeKind.Undefined) return Convert(Expression(id), "f64", source);
                if (node.left != 0) Expression(node.left);
            }
            return Constant(0) with { Defined = Boolean(false).Name };
        }
    }
}
