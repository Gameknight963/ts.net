namespace Tsnet.Compiler;

internal static partial class CompilerFunctions
{
    // The runtime only uses this body for a stable, fully packed numeric source.
    // Its current index is in bounds, so source[index] equals the value argument.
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
        if (parameters.Count != 3) return;
        Node body = get_node(function.left, c);
        int statement = body.kind == NodeKind.Block ? body.children : function.left;
        if (statement == 0) return;
        Node returned = get_node(statement, c);
        if (returned.kind != NodeKind.Return || returned.next != 0 || returned.left == 0) return;
        int remaining = 32;
        bool prove(int id) {
            if (--remaining < 0) return false;
            Node value = get_node(id, c);
            if (get_type(value.type, c).kind != TypeKind.Number) return false;
            if (scalar_class_literal(id, TypeKind.Number, c)) return true;
            if (value.kind == NodeKind.Name) return value.symbol == parameters[0] || value.symbol == parameters[1];
            if (value.kind == NodeKind.Index && value.third == 0 && value.fourth == 0 && value.children == 0) {
                Node source = get_node(value.left, c), index = get_node(value.right, c);
                return source.kind == NodeKind.Name && source.symbol == parameters[2] &&
                    index.kind == NodeKind.Name && index.symbol == parameters[1];
            }
            if (value.kind is not (NodeKind.Unary or NodeKind.Binary)) return false;
            int op = get_token(value.token, c).text;
            bool sign = is_text(op, text_plus, c) || is_text(op, text_minus, c);
            if (value.kind == NodeKind.Unary) return sign && value.left != 0 && value.right == 0 && prove(value.left);
            return value.kind == NodeKind.Binary && value.third == 0 && value.fourth == 0 && value.children == 0 &&
                (sign || is_text(op, text_star, c) || is_text(op, text_slash, c)) && value.left != 0 && value.right != 0 && prove(value.left) && prove(value.right);
        }
        if (!prove(returned.left)) return;
        b.begin(b.plan.method0(5, type, 0xc6, -2, "SupportsPackedArrayNumberResult"));
        b.emit(0x20, 1); b.op(0x2a);
        b.begin(b.plan.method2(5, type, 0xc6, -3, -3, -3, "InvokePackedArrayNumberResult"));
        void emit(int id) {
            Node value = get_node(id, c);
            if (scalar_class_literal(id, TypeKind.Number, c)) {il_number(id, c, b);return;}
            if (value.kind == NodeKind.Name) {b.emit(0xfe09, value.symbol == parameters[0] ? 1 : 2);return;}
            if (value.kind == NodeKind.Index) {b.emit(0xfe09, 1);return;}
            emit(value.left);
            int op = get_token(value.token, c).text;
            if (value.kind == NodeKind.Unary) {if (is_text(op, text_minus, c)) b.op(0x65);return;}
            emit(value.right);
            b.op(is_text(op, text_plus, c) ? 0x58 : is_text(op, text_minus, c) ? 0x59 : is_text(op, text_star, c) ? 0x5a : 0x5b);
        }
        emit(returned.left); b.op(0x2a);
    }
}
