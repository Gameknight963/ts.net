using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        readonly Dictionary<int, Value> classArrayProjections = [];
        bool classArrayProjectionFallback;

        Value[] ClassLayoutOperands(int type, bool includeDefaults, out bool hasDefaults)
        {
            var plan = ClassFieldPlan.For(C);
            var members = plan.Members[type];
            var defaults = plan.DeferredInitializers(type, C, owner.captures.Parents);
            hasDefaults = defaults.Any(value => value != 0);
            var layout = new Value[includeDefaults || hasDefaults ? 11 : 6];
            layout[0] = Integer(members.Count);
            // Two bits per slot: physical field, false, true, or a string literal.
            int references = 0, defaultKinds = 0;
            for (int i = 0; i < 4; i++) {
                layout[i + 2] = i < members.Count ? Literal(get_field(members[i], C).name) : Text("");
                if (i < members.Count && get_type(get_field(members[i], C).type, C).kind != TypeKind.Number)
                    references |= 1 << i;
                if (layout.Length == 6) continue;
                int entry = i < members.Count ? defaults[i] : 0;
                Node literal = entry == 0 ? default : N(entry);
                int kind = literal.kind == NodeKind.String ? 3 :
                    literal.kind == NodeKind.Boolean ? (owner.Op(literal) == "true" ? 2 : 1) : 0;
                defaultKinds |= kind << (2 * i);
                layout[i + 7] = kind == 3 ? Literal(get_token(literal.token, C).text) : Text("");
            }
            layout[1] = Integer(references);
            if (layout.Length != 6) layout[6] = Integer(defaultKinds);
            return layout;
        }

        bool TryClassArrayProjectionLoop(int entry, Node loop)
        {
            if (classArrayProjectionFallback || protectedScope != null || loop.right == 0 || loop.fourth == 0 ||
                owner.captures.Scopes.ContainsKey(entry) || owner.captures.Scopes.ContainsKey(loop.fourth)) return false;
            var condition = N(loop.right);
            if (condition.kind != NodeKind.Binary || condition.right == 0) return false;
            var length = N(condition.right);
            if (!PlainProperty(length) || !is_text(length.name, text_length, C)) return false;
            var source = N(length.left);
            if (owner.captures.PlainClasses.Lists.ContainsKey(source.symbol)) return false;
            if (source.kind != NodeKind.Name || get_type(source.type, C).kind != TypeKind.Array ||
                !owner.captures.Bindings.TryGetValue(source.symbol, out var arrayBinding) ||
                arrayBinding.IsVar || arrayBinding.IsParameter)
                return false;
            bool LocalNumber(int symbol) => slots.TryGetValue(symbol, out var slot) &&
                !Captured(symbol) && owner.StorageType(slot) == "f64";
            int counter = CountedLoopCounter(entry, C, owner.captures.Parents, LocalNumber, _ => false, allowLength: true);
            if (counter == 0 || !AnalyzeRecordArrayLoop(entry, C, counter, LocalNumber, null, out var proof,
                methodLookup: owner.FindNumberFieldProjection) ||
                proof.AliasValue != 0) return false;
            var binding = N(il_loop_binding(entry, C));
            if (binding.constant || IsVar(binding) ||
                BitConverter.DoubleToInt64Bits(number(get_token(N(binding.left).token, C).text, C)) != 0) return false;
            var body = N(loop.fourth);
            var statement = body.kind == NodeKind.Block ? N(body.children) : body;
            var update = N(statement.left);
            var accumulator = N(update.left);
            if (!initialized.Contains(accumulator.symbol) || get_type(N(update.right).type, C).kind != TypeKind.Number)
                return false;
            var members = ClassFieldPlan.For(C).Members[proof.Owner];
            if (members.Count > 4 || members.Any(id => get_type(get_field(id, C).type, C).kind is not
                (TypeKind.Number or TypeKind.String or TypeKind.Boolean))) return false;

            var layout = ClassLayoutOperands(proof.Owner, includeDefaults: true, out _);
            int states = 0, strings = 0, booleans = 0;
            foreach (var (_, member) in proof.Reads) {
                int slot = members.IndexOf(member);
                states |= 3 << (slot * 2);
                var kind = get_type(get_field(member, C).type, C).kind;
                if (kind == TypeKind.String) strings |= 1 << slot;
                if (kind == TypeKind.Boolean) booleans |= 1 << slot;
            }

            // No source code runs in the projected loop, so the current
            // array binding can be shared even if it changes between calls.
            var array = Convert(Expression(length.left), "!tsnet.value", source);
            const string bufferType = "memref<?x!tsnet.value>";
            var buffer = Call("__tsnet_class_array_storage", bufferType, array);
            var validBuffer = Call("__tsnet_has_class_array_storage", "i1", buffer);
            var initial = Expression(update.left);
            var valid = Present(validBuffer, initial);
            bool checkMethod = proof.MethodGuard != null;
            string setup = Label(), test = Label(), inspect = Label(), visit = Label(), finish = Label(),
                fallback = Label(), done = Label();
            Line($"cf.cond_br {valid.Name}, ^{setup}, ^{fallback}");
            var before = new HashSet<int>(initialized);
            Mark(setup);
            var limit = Call("__tsnet_class_array_length", "i32", array);
            if (proof.MethodGuard is { } sumMethod && proof.Reads.Count == 1 &&
                proof.Reads[0].Entry == update.right && (strings | booleans) == 0)
            {
                var field = owner.numberFieldMethods[sumMethod.Function];
                int slot = members.IndexOf(proof.Reads[0].Member);
                var sumResult = Unpack(Call("__tsnet_sum_numeric_class_method", "!tsnet.number",
                    [buffer, limit, initial, Literal(sumMethod.Name), Literal(field), Integer(slot), .. layout]));
                string fast = Label();
                Line($"cf.cond_br {Defined(sumResult).Name}, ^{fast}, ^{fallback}");
                Mark(fast);
                Store(accumulator.symbol, sumResult with { Defined = null });
                Jump(done);
                EmitFallback();
                return true;
            }
            var zero = Integer(0);
            var one = Integer(1);
            var noLayout = checkMethod ? Undefined() : default;
            string extraType = checkMethod ? ", !tsnet.value" : "";
            string extraInitial = checkMethod ? $", {noLayout.Name}" : "";
            Jump($"{test}({zero.Name}, {initial.Name}{extraInitial} : i32, f64{extraType})");
            string index = "%v" + nextValue++, current = "%v" + nextValue++;
            string previousLayout = checkMethod ? "%v" + nextValue++ : null;
            string layoutParameter = checkMethod ? $", {previousLayout}: !tsnet.value" : "";
            Mark($"{test}({index}: i32, {current}: f64{layoutParameter})");
            var more = Instruction($"arith.cmpi slt, {index}, {limit.Name} : i32", "i1");
            Line($"cf.cond_br {more.Name}, ^{inspect}, ^{finish}");
            Mark(inspect);
            var offset = Instruction($"arith.index_cast {index} : i32 to index", "index");
            var row = Instruction($"memref.load {buffer.Name}[{offset.Name}] : {bufferType}", "!tsnet.value");
            Value layoutForNextRow = default;
            Value canProject;
            if (proof.MethodGuard is { } method && (strings | booleans) == 0) {
                var field = owner.numberFieldMethods[method.Function];
                layoutForNextRow = Call("__tsnet_check_numeric_class_method", "!tsnet.value",
                    [row, new(previousLayout, "!tsnet.value"), Literal(method.Name), Literal(field), Integer(states), .. layout]);
                canProject = Not(Call("__tsnet_is_undefined", "i1", layoutForNextRow));
            } else {
                canProject = Call("__tsnet_check_class_row", "i1",
                    [row, Integer(states), Integer(strings), Integer(booleans), .. layout]);
                if (proof.MethodGuard is { } mixedMethod) {
                    string methodCheck = Label();
                    Line($"cf.cond_br {canProject.Name}, ^{methodCheck}, ^{fallback}");
                    Mark(methodCheck);
                    var field = owner.numberFieldMethods[mixedMethod.Function];
                    layoutForNextRow = Call("__tsnet_class_projection_method", "!tsnet.value", row,
                        new(previousLayout, "!tsnet.value"), Literal(mixedMethod.Name), Literal(field));
                    canProject = Not(Call("__tsnet_is_undefined", "i1", layoutForNextRow));
                }
            }
            Line($"cf.cond_br {canProject.Name}, ^{visit}, ^{fallback}");
            Mark(visit);
            var projected = new Dictionary<int, Value>();
            foreach (var (read, member) in proof.Reads) {
                if (!projected.TryGetValue(member, out var field)) {
                    var (helper, type) = get_type(get_field(member, C).type, C).kind switch {
                        TypeKind.Number => ("__tsnet_project_class_number", "f64"),
                        TypeKind.String => ("__tsnet_project_class_string", "!tsnet.string"),
                        _ => ("__tsnet_project_class_boolean", "i1")
                    };
                    field = Call(helper, type, [row, Integer(members.IndexOf(member)), .. layout]);
                    projected.Add(member, field);
                }
                classArrayProjections.Add(read, field);
            }
            packedValues.Add(counter, FromInt32(new(index, "i32"), false));
            var addend = NumericValue(Expression(update.right), N(update.right));
            packedValues.Remove(counter);
            classArrayProjections.Clear();
            var next = Instruction($"arith.addi {index}, {one.Name} : i32", "i32");
            var sum = Instruction($"arith.addf {current}, {addend.Name} : f64", "f64");
            string extraNext = checkMethod ? $", {layoutForNextRow.Name}" : "";
            Jump($"{test}({next.Name}, {sum.Name}{extraNext} : i32, f64{extraType})");

            Mark(finish);
            Store(accumulator.symbol, new(current, "f64"));
            Jump(done);
            EmitFallback();
            return true;

            void EmitFallback()
            {
                Mark(fallback);
                initialized = before;
                classArrayProjectionFallback = true;
                try { Statement(entry); }
                finally { classArrayProjectionFallback = false; }
                Jump(done);
                Mark(done);
            }
        }
    }
}
