using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool classArrayStringFallback;

        bool TryClassArrayStringLoop(int entry, Node loop)
        {
            if (classArrayStringFallback || protectedScope != null || loop.kind != NodeKind.For ||
                loop.right == 0 || loop.fourth == 0 || owner.captures.Scopes.ContainsKey(entry) ||
                owner.captures.Scopes.ContainsKey(loop.fourth)) return false;
            var test = N(loop.right);
            if (test.kind != NodeKind.Binary || test.right == 0) return false;
            var length = N(test.right);
            if (!PlainProperty(length) || !is_text(length.name, text_length, C)) return false;
            var source = N(length.left);
            if (source.kind != NodeKind.Name || get_type(source.type, C).kind != TypeKind.Array ||
                !owner.captures.Bindings.TryGetValue(source.symbol, out var arrayBinding) || !arrayBinding.Storage.constant)
                return false;

            var body = N(loop.fourth);
            var statement = body.kind == NodeKind.Block && body.children != 0 ? N(body.children) : body;
            if (statement.kind != NodeKind.Expression || statement.next != 0 || statement.left == 0) return false;
            var update = N(statement.left);
            if (update.kind != NodeKind.Assign || update.left == 0 || update.right == 0 ||
                update.third != 0 || update.fourth != 0 || update.children != 0) return false;
            var op = get_token(update.token, C).text;
            bool write = is_text(op, text_assign, C);
            var target = N(update.left);
            var value = N(update.right);
            bool LocalNumber(int symbol) =>
                slots.TryGetValue(symbol, out var slot) && !Captured(symbol) && owner.StorageType(slot) == "f64";
            Node property;
            if (write) {
                if (value.kind != NodeKind.String) return false;
                property = target;
            } else {
                if (!is_text(op, text_add_assign, C) || target.kind != NodeKind.Name ||
                    !LocalNumber(target.symbol) || !initialized.Contains(target.symbol) ||
                    !PlainProperty(value) || !is_text(value.name, text_length, C)) return false;
                property = N(value.left);
            }
            if (!PlainProperty(property) || get_type(property.type, C).kind != TypeKind.String) return false;
            var element = N(property.left);
            if (element.kind != NodeKind.Index || element.left == 0 || element.right == 0 ||
                element.third != 0 || element.fourth != 0 || element.children != 0 ||
                N(element.left).kind != NodeKind.Name || N(element.left).symbol != source.symbol) return false;
            int counter = CountedLoopCounter(entry, C, owner.captures.Parents, LocalNumber, _ => false, allowLength: true);
            var index = N(element.right);
            if (counter == 0 || index.kind != NodeKind.Name || index.symbol != counter ||
                (!write && counter == target.symbol)) return false;
            var binding = N(il_loop_binding(entry, C));
            if (binding.constant || IsVar(binding) ||
                BitConverter.DoubleToInt64Bits(number(get_token(N(binding.left).token, C).text, C)) != 0)
                return false;

            var array = Convert(Expression(length.left), "!tsnet.value", source);
            var key = Literal(property.name);
            Value sum = default;
            Value success;
            if (write) {
                var text = Convert(Expression(update.right), "!tsnet.string", value);
                success = Call("__tsnet_try_write_class_strings", "i1", array, key, text with { Defined = null });
            } else {
                var initial = Expression(update.left);
                sum = Unpack(Call("__tsnet_try_sum_class_string_lengths", "!tsnet.number", array, key, Pack(initial)));
                success = Defined(sum);
            }
            string fast = Label(), fallback = Label(), done = Label();
            Line($"cf.cond_br {success.Name}, ^{fast}, ^{fallback}");
            var before = new HashSet<int>(initialized);
            Mark(fast);
            if (!write) Store(target.symbol, sum with { Defined = null });
            Jump(done);

            Mark(fallback);
            initialized = before;
            classArrayStringFallback = true;
            try { Statement(entry); }
            finally { classArrayStringFallback = false; }
            Jump(done);
            Mark(done);
            return true;
        }

        static bool PlainProperty(Node node) =>
            node.kind == NodeKind.Property && node.left != 0 && node.right == 0 &&
            node.third == 0 && node.fourth == 0 && node.children == 0;
    }
}
