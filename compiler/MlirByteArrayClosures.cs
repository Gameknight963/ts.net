using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string Uint8ArrayStorage = "!tsnet.uint8_array";
    internal readonly HashSet<int> Uint8ArrayParameters = [];
    internal readonly Dictionary<int, string> Uint8ArrayLiterals = [];

    static int ClosureFactoryReturn(Node function, Compiler c, Dictionary<int, int> constants = null)
    {
        if (function.left == 0 || function.right != 0 || function.fourth != 0 ||
            function.internal_continuation) return 0;
        var body = get_node(function.left, c);
        if (body.kind != NodeKind.Block) return body.kind == NodeKind.Return ? body.left : 0;

        bool ConstantDeclaration(Node node)
        {
            if (node.kind != NodeKind.Variable || !node.constant || node.symbol == 0 ||
                node.left == 0 || node.right != 0 || node.third != 0 || node.fourth != 0 || node.children != 0 ||
                !scalar_class_literal(node.left, TypeKind.Number, c)) return false;
            return constants == null || constants.TryAdd(node.symbol, node.left);
        }

        for (int id = body.children; id != 0;)
        {
            var statement = get_node(id, c);
            if (statement.kind == NodeKind.Return) return statement.next == 0 ? statement.left : 0;
            if (statement is { kind: NodeKind.Block, name: 0 })
            {
                for (int child = statement.children; child != 0;)
                {
                    var declaration = get_node(child, c);
                    if (!ConstantDeclaration(declaration)) return 0;
                    child = declaration.next;
                }
            }
            else if (!ConstantDeclaration(statement)) return 0;
            id = statement.next;
        }
        return 0;
    }

    static bool ByteCaptureExpression(int expression, int capture, int argument,
        Dictionary<int, int> constants, Compiler c, out int captureRead)
    {
        int budget = 64, read = 0;
        bool Numeric(int id)
        {
            if (id == 0 || --budget < 0) return false;
            var node = get_node(id, c);
            if (node.type == 0 || get_type(node.type, c).kind != TypeKind.Number) return false;
            if (scalar_class_literal(id, TypeKind.Number, c)) return true;
            if (node.kind == NodeKind.Name) return node.symbol == argument || constants.ContainsKey(node.symbol);
            if (node.third != 0 || node.fourth != 0 || node.children != 0) return false;
            if (node.kind == NodeKind.Index && node.left != 0 &&
                get_node(node.left, c) is { kind: NodeKind.Name } receiver && receiver.symbol == capture)
            {
                read = node.left;
                return Numeric(node.right);
            }
            int op = get_token(node.token, c).text;
            bool Op(TextBytes text) => is_text(op, text, c);
            if (node.kind == NodeKind.Unary)
                return node.right == 0 && (Op(text_plus) || Op(text_minus) || Op(text_bit_not)) && Numeric(node.left);
            return node.kind == NodeKind.Binary &&
                (Op(text_plus) || Op(text_minus) || Op(text_star) || Op(text_slash) ||
                 Op(text_bit_and) || Op(text_bit_or) || Op(text_bit_xor) ||
                 Op(text_shift_left) || Op(text_shift_right) || Op(text_shift_unsigned)) &&
                Numeric(node.left) && Numeric(node.right);
        }
        bool valid = Numeric(expression);
        captureRead = read;
        return valid && read != 0;
    }

    static bool TryEncodeByteLiteral(int id, Compiler c, out string hex)
    {
        hex = null;
        if (id == 0 || get_node(id, c) is not { kind: NodeKind.Construct, left: not 0, children: not 0,
                right: 0, third: 0, fourth: 0 } construct ||
            get_node(construct.left, c) is not { kind: NodeKind.BuiltinNamespace } target ||
            !is_text(get_token(target.token, c).text, "Uint8Array", c)) return false;
        return TryEncodeByteLiteral(construct, c, out hex);
    }

    static bool TryEncodeByteLiteral(Node construct, Compiler c, out string hex)
    {
        hex = null;
        if (construct.children == 0 || get_node(construct.children, c) is not { kind: NodeKind.Array, next: 0 } array)
            return false;
        var bytes = new List<byte>();
        for (int item = array.children; item != 0; item = get_node(item, c).next)
        {
            if (!scalar_class_literal(item, TypeKind.Number, c)) return false;
            var literal = get_node(item, c);
            bool negative = literal.kind == NodeKind.Unary && is_text(get_token(literal.token, c).text, text_minus, c);
            if (literal.kind == NodeKind.Unary) literal = get_node(literal.left, c);
            double value = number(get_token(literal.token, c).text, c);
            double modulo = double.IsFinite(value) ? Math.Truncate(negative ? -value : value) % 256 : 0;
            bytes.Add((byte)(modulo < 0 ? modulo + 256 : modulo));
        }
        hex = Convert.ToHexString(bytes.ToArray());
        return true;
    }
}
