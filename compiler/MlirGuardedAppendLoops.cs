using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool guardedAppendFallback;

        bool TryGuardedAppendLoop(int entry, Node loop)
        {
            if (guardedAppendFallback || protectedScope != null || loop.kind != NodeKind.For || loop.right == 0 || loop.fourth == 0 ||
                owner.captures.Scopes.ContainsKey(entry) || owner.captures.Scopes.ContainsKey(loop.fourth)) return false;
            var body = N(loop.fourth);
            var statement = body.kind == NodeKind.Block && body.children != 0 ? N(body.children) : body;
            if (statement.kind != NodeKind.Expression || statement.next != 0 || statement.left == 0) return false;
            var call = N(statement.left);
            if (call.kind != NodeKind.Call || call.left == 0 || call.right != 0 || call.third != 0 || call.fourth != 0 ||
                !SingleArgument(call.children)) return false;
            var target = N(call.left);
            if (target.kind != NodeKind.Property || target.left == 0 || target.right != 0 || target.third != 0 || target.fourth != 0 ||
                target.children != 0 || !is_text(target.name, text_push, C)) return false;
            var source = N(target.left);
            if (source.kind != NodeKind.Name || get_type(source.type, C).kind != TypeKind.Array ||
                !owner.captures.Bindings.TryGetValue(source.symbol, out var receiver) || receiver.IsVar || receiver.IsParameter)
                return false;

            bool LocalNumber(int symbol) => slots.TryGetValue(symbol, out var slot) && !Captured(symbol) && owner.StorageType(slot) == "f64";
            int counter = owner.captures.SnapshotLoopCounters.GetValueOrDefault(entry);
            // The body proof rejects any writes to the bound or execution of source code.
            if (counter == 0) counter = CountedLoopCounter(entry, C, owner.captures.Parents, LocalNumber, _ => false, false);
            if (counter == 0 || !LocalNumber(counter)) return false;
            bool stringArguments = TryStringArguments(call.children, out int projectedIndex, out var stringInput);
            if (!stringArguments && (!initialized.Contains(source.symbol) || !receiver.Storage.constant || !PureArgument(call.children)))
                return false;
            var binding = N(il_loop_binding(entry, C));
            if (binding.constant || IsVar(binding) || BitConverter.DoubleToInt64Bits(number(get_token(N(binding.left).token, C).text, C)) != 0)
                return false;
            int bound = N(loop.right).right;
            var upper = N(bound);
            if (upper.kind == NodeKind.Name && (!LocalNumber(upper.symbol) || !initialized.Contains(upper.symbol))) return false;
            string fast = Label(), fallback = Label(), done = Label();
            Value limit = default;
            if (stringArguments) {
                limit = NumericValue(Expression(bound), upper);
                var zero = Constant(0);
                var positive = Instruction($"arith.cmpf ogt, {limit.Name}, {zero.Name} : f64", "i1");
                string nonempty = Label();
                // A zero-trip loop does not read the destination binding.
                Line($"cf.cond_br {positive.Name}, ^{nonempty}, ^{fallback}");
                Mark(nonempty);
            }
            var array = Convert(Expression(target.left), "!tsnet.value", source);
            if (!stringArguments) limit = NumericValue(Expression(bound), upper);
            const string storage = "memref<?x!tsnet.value>";
            var buffer = stringArguments ? Call("__tsnet_guard_push_string_args", storage, array, stringInput, limit) : default;
            var guarded = stringArguments ? Call("__tsnet_has_class_array_storage", "i1", buffer) :
                Call("__tsnet_guard_array_append", "i1", array, limit);
            Line($"cf.cond_br {guarded.Name}, ^{fast}, ^{fallback}");
            var before = new HashSet<int>(initialized);
            Mark(fast);
            var count = Call("__tsnet_packed_loop_limit", "i32", limit);
            PositiveCountLoop(counter, count, index => {
                if (stringArguments)
                    packedReads.Add(projectedIndex, (buffer, index, "!tsnet.value"));
                var value = Convert(Expression(call.children), "!tsnet.value", N(call.children));
                if (stringArguments) packedReads.Remove(projectedIndex);
                Call("__tsnet_array_append_guarded", "f64", array, value);
            });
            Jump(done);

            Mark(fallback);
            initialized = before;
            guardedAppendFallback = true;
            try { Statement(entry); }
            finally { guardedAppendFallback = false; }
            Jump(done);
            Mark(done);
            return true;

            bool TryStringArguments(int id, out int access, out Value input)
            {
                access = 0; input = default;
                if (!owner.directClassFields.TryGetValue(id, out var construction) || construction.ParameterKind != TypeKind.String)
                    return false;
                access = N(id).children;
                var read = N(access);
                if (read.kind != NodeKind.Index || read.left == 0 || read.right == 0 || read.third != 0 ||
                    read.fourth != 0 || read.children != 0 || get_type(read.type, C).kind != TypeKind.String) return false;
                var from = N(read.left);
                var index = N(read.right);
                // The cache retains only the immutable binding. The guard
                // inspects its current array contents and rejects cache misses.
                return from.kind == NodeKind.Name && get_type(from.type, C).kind == TypeKind.Array &&
                    index.kind == NodeKind.Name && index.symbol == counter && cachedConsts.TryGetValue(from.symbol, out input);
            }

            bool PureArgument(int id)
            {
                var value = N(id);
                if (value.kind is NodeKind.String or NodeKind.Boolean or NodeKind.Null) return true;
                if (value.kind == NodeKind.FunctionValue && value.left != 0) {
                    var fn = N(value.left);
                    return fn.right == 0 && fn.third == 0 && fn.fourth == 0 && !fn.internal_continuation;
                }
                // The shared constructor proof excludes effects in both the
                // positional initializer and the ordinary constructor fallback.
                if (owner.directClassFields.TryGetValue(id, out var construction))
                    return construction.ParameterKind == TypeKind.Void ||
                        construction.ParameterKind == TypeKind.Number && PureNumber(value.children);
                return PureNumber(id);
            }
            bool PureNumber(int id)
            {
                int budget = 64;
                return scalar_numeric_expression(id, leaf => N(leaf).kind == NodeKind.Name && N(leaf).symbol == counter, C, ref budget);
            }
        }
    }
}
