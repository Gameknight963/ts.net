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
                text = text with { Defined = null };
                var typed = TryWriteClassStringSlots(element, property, array, key, text);
                Value WriteThroughRuntime() => Call("__tsnet_try_write_class_strings", "i1", array, key, text);
                success = typed is { } guarded
                    ? Merge(guarded, () => Boolean(true), WriteThroughRuntime, update)
                    : WriteThroughRuntime();
            } else {
                var initial = Expression(update.left);
                var packed = Pack(initial);
                Value ReadThroughRuntime() => Unpack(Call("__tsnet_try_sum_class_string_lengths", "!tsnet.number", array, key, packed));
                var layout = ClassStringSlotLayout(element, property, out int slot);
                if (layout != null) {
                    var projected = Unpack(Call("__tsnet_sum_class_string_slots", "!tsnet.number",
                        [array, packed, key, Integer(slot), .. layout]));
                    sum = Merge(Defined(projected), () => projected, ReadThroughRuntime, update);
                } else sum = ReadThroughRuntime();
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

        Value[] ClassStringSlotLayout(Node element, Node property, out int slot)
        {
            slot = -1;
            var plan = ClassFieldPlan.For(C);
            if (!plan.Members.TryGetValue(element.type, out var members) || members.Count > 4 ||
                members.Any(id => get_type(get_field(id, C).type, C).kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean)))
                return null;
            slot = members.FindIndex(id => same(get_field(id, C).name, property.name, C));
            if (slot < 0 || get_type(get_field(members[slot], C).type, C).kind != TypeKind.String ||
                plan.DeferredInitializers(element.type, C, owner.captures.Parents)[slot] != 0) return null;

            return ClassLayoutOperands(element.type, includeDefaults: true, out _);
        }

        Value? TryWriteClassStringSlots(Node element, Node property, Value array, Value key, Value text)
        {
            var layout = ClassStringSlotLayout(element, property, out int slot);
            if (layout == null) return null;
            const string bufferType = "memref<?x!tsnet.value>";
            var storage = Call("__tsnet_class_array_storage", bufferType, array);
            var valid = Call("__tsnet_has_class_array_storage", "i1", storage);
            var pass = Boolean(true);
            var miss = Boolean(false);
            string setup = Label(), test = Label(), visit = Label(), done = Label();
            Line($"cf.cond_br {valid.Name}, ^{setup}, ^{done}({miss.Name} : i1)");
            Mark(setup);
            var length = Call("__tsnet_class_array_length", "i32", array);
            var zero = Integer(0);
            var one = Integer(1);
            var field = Integer(slot);
            var empty = Undefined();
            Jump($"{test}({zero.Name}, {empty.Name} : i32, !tsnet.value)");
            string index = "%v" + nextValue++, previous = "%v" + nextValue++;
            Mark($"{test}({index}: i32, {previous}: !tsnet.value)");
            var more = Instruction($"arith.cmpi slt, {index}, {length.Name} : i32", "i1");
            Line($"cf.cond_br {more.Name}, ^{visit}, ^{done}({pass.Name} : i1)");
            Mark(visit);
            var offset = Instruction($"arith.index_cast {index} : i32 to index", "index");
            var row = Instruction($"memref.load {storage.Name}[{offset.Name}] : {bufferType}", "!tsnet.value");
            var header = Call("__tsnet_write_class_string_slot", "!tsnet.value",
                [row, new(previous, "!tsnet.value"), text, key, field, .. layout]);
            var failed = Call("__tsnet_is_undefined", "i1", header);
            var next = Instruction($"arith.addi {index}, {one.Name} : i32", "i32");
            Line($"cf.cond_br {failed.Name}, ^{done}({miss.Name} : i1), ^{test}({next.Name}, {header.Name} : i32, !tsnet.value)");
            string result = "%v" + nextValue++;
            Mark($"{done}({result}: i1)");
            return new(result, "i1");
        }

        static bool PlainProperty(Node node) =>
            node.kind == NodeKind.Property && node.left != 0 && node.right == 0 &&
            node.third == 0 && node.fourth == 0 && node.children == 0;
    }
}
