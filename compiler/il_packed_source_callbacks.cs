namespace Tsnet.Compiler;

internal static partial class CompilerFunctions
{
    // Alias the current slot, or read a bounded mask from a fully packed source.
    // Buffer reads require both the storage guard and the computed minimum length.
    static void il_packed_source_callback(int symbol, int type, Compiler c, IlBackend b)
    {
        Node function = get_node(get_symbol(symbol, c).function, c);
        if (function.left == 0 || function.right != 0 || function.fourth != 0 || function.internal_continuation ||
            get_type(function.type, c).kind != TypeKind.Number) return;
        var parameters = new List<int>();
        for (int id = function.children; id != 0; id = get_node(id, c).next) {
            Node parameter = get_node(id, c);
            if (parameters.Count == 3 || parameter.kind != NodeKind.Variable || parameter.symbol == 0 || parameter.constant ||
                parameter.left != 0 || parameter.right != 0 || parameter.third != 0 || parameter.fourth != 0 || parameter.children != 0) return;
            Type argument = get_type(parameter.type, c);
            if (parameters.Count < 2 ? argument.kind != TypeKind.Number : argument.kind != TypeKind.Array || get_type(argument.element, c).kind != TypeKind.Number) return;
            parameters.Add(parameter.symbol);
        }
        if (parameters.Count == 0) return;
        Node body = get_node(function.left, c);
        int statement = body.kind == NodeKind.Block ? body.children : function.left;
        if (statement == 0) return;
        Node returned = get_node(statement, c);
        if (returned.kind != NodeKind.Return || returned.next != 0 || returned.left == 0) return;
        int requiredLength = 0;
        bool integerLiteral(int id, out int numberValue) {
            numberValue = 0;
            Node literal = get_node(id, c);
            if (literal.kind != NodeKind.Number) return false;
            double numberValue64 = number(get_token(literal.token, c).text, c);
            if (!double.IsFinite(numberValue64) || numberValue64 < int.MinValue || numberValue64 > int.MaxValue || numberValue64 != Math.Truncate(numberValue64)) return false;
            numberValue = (int)numberValue64; return true;
        }
        bool linearIndex(int id) {
            Node index = get_node(id, c);
            if (index.kind == NodeKind.Name) return index.symbol == parameters[1];
            return index.kind == NodeKind.Binary && index.third == 0 && index.fourth == 0 && index.children == 0 &&
                (is_text(get_token(index.token, c).text, text_plus, c) || is_text(get_token(index.token, c).text, text_minus, c)) &&
                get_node(index.left, c).kind == NodeKind.Name && get_node(index.left, c).symbol == parameters[1] && integerLiteral(index.right, out _);
        }
        bool maskedIndex(int id, out int linear, out int mask) {
            linear = mask = 0;
            Node index = get_node(id, c);
            if (index.kind != NodeKind.Binary || index.third != 0 || index.fourth != 0 || index.children != 0 ||
                !is_text(get_token(index.token, c).text, "&", c)) return false;
            if (integerLiteral(index.right, out mask)) linear = index.left;
            else if (integerLiteral(index.left, out mask)) linear = index.right;
            return mask >= 0 && mask < int.MaxValue && linear != 0 && linearIndex(linear);
        }
        int remaining = 32;
        bool prove(int id) {
            if (--remaining < 0) return false;
            Node value = get_node(id, c);
            if (get_type(value.type, c).kind != TypeKind.Number) return false;
            if (scalar_class_literal(id, TypeKind.Number, c)) return true;
            if (value.kind == NodeKind.Name) return value.symbol == parameters[0] || parameters.Count > 1 && value.symbol == parameters[1];
            if (value.kind == NodeKind.Index && value.third == 0 && value.fourth == 0 && value.children == 0) {
                Node source = get_node(value.left, c), index = get_node(value.right, c);
                if (parameters.Count != 3 || source.kind != NodeKind.Name || source.symbol != parameters[2]) return false;
                if (index.kind == NodeKind.Name && index.symbol == parameters[1]) return true;
                if (!maskedIndex(value.right, out _, out int mask)) return false;
                requiredLength = Math.Max(requiredLength, mask + 1); return true;
            }
            if (value.kind is not (NodeKind.Unary or NodeKind.Binary)) return false;
            int op = get_token(value.token, c).text;
            bool sign = is_text(op, text_plus, c) || is_text(op, text_minus, c);
            if (value.kind == NodeKind.Unary) return sign && value.left != 0 && value.right == 0 && prove(value.left);
            return value.kind == NodeKind.Binary && value.third == 0 && value.fourth == 0 && value.children == 0 &&
                (sign || is_text(op, text_star, c) || is_text(op, text_slash, c)) && value.left != 0 && value.right != 0 && prove(value.left) && prove(value.right);
        }
        if (!prove(returned.left)) return;
        bool readsBuffer = requiredLength != 0;
        b.begin(b.plan.method0(5, type, 0xc6, readsBuffer ? -6 : -2, readsBuffer ? "PackedArrayReadLength" : "SupportsPackedArrayNumberResult"));
        b.emit(0x20, readsBuffer ? requiredLength : 1); b.op(0x2a);
        if (readsBuffer) {
            Vector<int> arguments = new(); arguments.push(-3);arguments.push(-6);arguments.push(-12);
            b.begin(b.plan.method(5, type, 0xc6, -3, arguments.view(), "InvokePackedArrayRead"));
        } else b.begin(b.plan.method2(5, type, 0xc6, -3, -3, -3, "InvokePackedArrayNumberResult"));
        void emit(int id) {
            Node value = get_node(id, c);
            if (scalar_class_literal(id, TypeKind.Number, c)) {il_number(id, c, b);return;}
            if (value.kind == NodeKind.Name) {
                b.emit(0xfe09, value.symbol == parameters[0] ? 1 : 2);
                if (readsBuffer && value.symbol == parameters[1]) b.op(0x6c);
                return;
            }
            if (value.kind == NodeKind.Index) {
                Node index = get_node(value.right, c);
                if (index.kind == NodeKind.Name) {b.emit(0xfe09, 1);return;}
                maskedIndex(value.right, out int linear, out int mask);
                b.emit(0xfe09, 3); b.emit(0xfe09, 2);
                Node offset = get_node(linear, c);
                // Map supplies an Int32 index. Wrapped add/subtract matches ToInt32 before '&'.
                if (offset.kind == NodeKind.Binary) {
                    integerLiteral(offset.right, out int amount); b.emit(0x20, amount);
                    b.op(is_text(get_token(offset.token, c).text, text_plus, c) ? 0x58 : 0x59);
                }
                b.emit(0x20, mask); b.op(0x5f); b.op(0x99); return;
            }
            emit(value.left);
            int op = get_token(value.token, c).text;
            if (value.kind == NodeKind.Unary) {if (is_text(op, text_minus, c)) b.op(0x65);return;}
            emit(value.right);
            b.op(is_text(op, text_plus, c) ? 0x58 : is_text(op, text_minus, c) ? 0x59 : is_text(op, text_star, c) ? 0x5a : 0x5b);
        }
        emit(returned.left); b.op(0x2a);
    }
}
