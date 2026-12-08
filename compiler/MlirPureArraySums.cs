using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool pureArraySumFallback;

        bool TryPureArraySum(int entry, Node loop)
        {
            if (pureArraySumFallback || protectedScope != null || loop.kind != NodeKind.For || loop.right == 0 || loop.fourth == 0 ||
                owner.captures.Scopes.ContainsKey(entry) || owner.captures.Scopes.ContainsKey(loop.fourth)) return false;
            var test = N(loop.right);
            if (test.kind != NodeKind.Binary || test.right == 0) return false;
            var length = N(test.right);
            if (length.kind != NodeKind.Property || length.left == 0 || length.right != 0 || length.third != 0 || length.fourth != 0 ||
                length.children != 0 || !is_text(length.name, text_length, C)) return false;
            var source = N(length.left);
            if (owner.captures.PlainClasses.Lists.ContainsKey(source.symbol) || owner.captures.ClosureLists.Contains(source.symbol)) return false;
            if (source.kind != NodeKind.Name || get_type(source.type, C).kind != TypeKind.Array ||
                !owner.captures.Bindings.TryGetValue(source.symbol, out var arrayBinding) || !arrayBinding.Storage.constant) return false;

            var body = N(loop.fourth);
            var statement = body.kind == NodeKind.Block && body.children != 0 ? N(body.children) : body;
            if (statement.kind != NodeKind.Expression || statement.next != 0 || statement.left == 0) return false;
            var update = N(statement.left);
            if (update.kind != NodeKind.Assign || update.left == 0 || update.right == 0 || update.third != 0 ||
                update.fourth != 0 || update.children != 0 || !is_text(get_token(update.token, C).text, text_add_assign, C)) return false;
            var total = N(update.left);
            bool LocalNumber(int symbol) => slots.TryGetValue(symbol, out var slot) && !Captured(symbol) && owner.StorageType(slot) == "f64";
            if (total.kind != NodeKind.Name || !LocalNumber(total.symbol) || !initialized.Contains(total.symbol)) return false;
            var element = N(update.right);
            bool invoke = element.kind == NodeKind.Call;
            if (invoke) {
                if (element.left == 0 || element.right != 0 || element.third != 0 || element.fourth != 0 || element.children != 0 ||
                    get_type(element.type, C).kind != TypeKind.Number) return false;
                element = N(element.left);
            } else if (get_type(element.type, C).kind != TypeKind.Number) return false;
            if (element.kind != NodeKind.Index || element.left == 0 || element.right == 0 || element.third != 0 || element.fourth != 0 ||
                element.children != 0 || N(element.left).kind != NodeKind.Name || N(element.left).symbol != source.symbol) return false;
            int counter = CountedLoopCounter(entry, C, owner.captures.Parents, LocalNumber, _ => false, allowLength: true);
            var index = N(element.right);
            if (counter == 0 || counter == total.symbol || index.kind != NodeKind.Name || index.symbol != counter) return false;
            var binding = N(il_loop_binding(entry, C));
            if (binding.constant || IsVar(binding) || BitConverter.DoubleToInt64Bits(number(get_token(N(binding.left).token, C).text, C)) != 0)
                return false;

            if (invoke && owner.captures.StoredClosureLists.Contains(source.symbol) &&
                owner.captures.ClosureListCalls.Contains(update.right))
            {
                var typedArray = Expression(length.left);
                var sumBefore = Pack(Expression(update.left));
                var sumAfter = Unpack(Call("__tsnet_sum_stored_closures", "!tsnet.number", typedArray, sumBefore));
                Store(total.symbol, sumAfter);
                return true;
            }
            var array = Convert(Expression(length.left), "!tsnet.value", source);
            var initial = NumericValue(Expression(update.left), total);
            var sum = Unpack(Call("__tsnet_try_sum_pure_array", "!tsnet.number", array, initial, Boolean(invoke)));
            string fast = Label(), fallback = Label(), done = Label();
            Line($"cf.cond_br {Defined(sum).Name}, ^{fast}, ^{fallback}");
            var before = new HashSet<int>(initialized);
            Mark(fast);
            Store(total.symbol, sum with { Defined = null });
            Jump(done);

            Mark(fallback);
            initialized = before;
            pureArraySumFallback = true;
            try { Statement(entry); }
            finally { pureArraySumFallback = false; }
            Jump(done);
            Mark(done);
            return true;
        }
    }
}
