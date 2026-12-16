using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        // Each caller guards 0 < limit before entering this loop.
        void PositiveCountLoop(int symbol, Value limit, Action<Value> body)
        {
            var zero = Integer(0);
            var one = Integer(1);
            string run = Label(), done = Label();
            string index = "%v" + nextValue++;
            Jump($"{run}({zero.Name} : i32)");
            Mark($"{run}({index}: i32)");
            var offset = Instruction($"arith.index_cast {index} : i32 to index", "index");
            packedValues.Add(symbol, FromInt32(new(index, "i32"), false));
            body(offset);
            packedValues.Remove(symbol);
            var next = Instruction($"arith.addi {index}, {one.Name} : i32", "i32");
            var test = Instruction($"arith.cmpi slt, {next.Name}, {limit.Name} : i32", "i1");
            Line($"cf.cond_br {test.Name}, ^{run}({next.Name} : i32), ^{done}");
            Mark(done);
        }

        bool TryPackedSegment(int entry, out int following)
        {
            following = 0;
            if (protectedScope != null) return false;
            bool typed = owner.NoDynamic;
            var candidate = N(entry);
            if (typed && (candidate.kind != NodeKind.Variable || candidate.left == 0 || candidate.next == 0))
                return false;
            int first = typed ? candidate.next : entry;
            if (!owner.packedArrays.TryGetValue(first, out var plan)) return false;
            if (!typed && owner.captures.PlainClasses.Constructions.ContainsKey(plan.Construction)) return false;
            Node construction = N(plan.Construction);
            bool literalRecord = construction.kind == NodeKind.Object;
            if (typed && (plan.Declaration != entry ||
                !owner.captures.PlainClasses.ListLiterals.ContainsKey(candidate.left) ||
                !owner.captures.PlainClasses.ListPushes.Contains(plan.Push) ||
                (literalRecord
                    ? !owner.captures.PlainClasses.RecordLiterals.ContainsKey(plan.Construction)
                    : construction.kind != NodeKind.Construct)))
                return false;
            Node condition = N(N(first).right);
            if (condition.right == 0) return false;
            var upper = N(condition.right);
            int? count = null;
            if (upper.kind == NodeKind.Number) {
                double value = number(get_token(upper.token, C).text, C);
                if (!(value > 0 && value <= 1048576)) return false;
                count = (int)Math.Ceiling(value);
            } else if (typed || upper.kind != NodeKind.Name) return false;
            var traversals = new HashSet<int>(plan.Traversals.Keys);
            var segment = new List<int> { first };
            for (int id = N(first).next; traversals.Count != 0; id = N(id).next) {
                if (id == 0 || (!traversals.Remove(id) && N(id).kind != NodeKind.Variable)) return false;
                segment.Add(id);
            }
            foreach (int loop in plan.Traversals.Keys.Append(first)) {
                if (owner.captures.Scopes.ContainsKey(loop) || owner.captures.Scopes.ContainsKey(N(loop).fourth)) return false;
                int initializer = N(il_loop_binding(loop, C)).left;
                if (BitConverter.DoubleToInt64Bits(number(get_token(N(initializer).token, C).text, C)) != 0) return false;
            }

            string fallback = null, done = null;
            HashSet<int> before = null;
            Value limit = default;
            if (!typed)
            {
                fallback = Label();
                done = Label();
                string fast = Label(), classCheck = literalRecord ? fast : Label();
                var array = Read(N(plan.Declaration));
                limit = NumericValue(Expression(condition.right), upper);
                var allowed = Call("__tsnet_can_pack_push", "i1", array, limit);
                Line($"cf.cond_br {allowed.Name}, ^{classCheck}, ^{fallback}");
                if (!literalRecord)
                {
                    Mark(classCheck);
                    var target = Convert(Expression(construction.left), "!tsnet.value", construction);
                    var classAllowed = Call("__tsnet_can_pack_class", "i1", target);
                    Line($"cf.cond_br {classAllowed.Name}, ^{fast}, ^{fallback}");
                }
                before = new(initialized);
                Mark(fast);
            }
            var bound = count is int length ? Integer(length) : Call("__tsnet_packed_loop_limit", "i32", limit);
            var columns = new Dictionary<int, (Value Array, string Element)>();
            var rowNumbers = new HashSet<int>();
            var rowParameters = plan.Arguments.Where(argument => {
                var value = N(argument.Argument);
                return value.kind == NodeKind.Name && value.symbol == plan.Counter;
            }).Select(argument => argument.Symbol).ToHashSet();
            foreach (int member in plan.Members) {
                string element = get_type(get_field(member, C).type, C).kind switch {
                    TypeKind.Number => "f64", TypeKind.Boolean => "i1", _ => "!tsnet.string"
                };
                int valueId = plan.FinalValues[member];
                var fieldValue = N(valueId);
                if (element == "f64" && fieldValue.kind == NodeKind.Name && rowParameters.Contains(fieldValue.symbol)) {
                    rowNumbers.Add(member);
                    continue;
                }
                if (scalar_class_literal(valueId, get_type(get_field(member, C).type, C).kind, C)) {
                    columns.Add(member, (Convert(Expression(valueId), element, N(valueId)), element));
                    continue;
                }
                string type = $"memref<{(count?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?")}x{element}>";
                string size = count != null ? "" : Instruction($"arith.index_cast {bound.Name} : i32 to index", "index").Name;
                columns.Add(member, (Instruction($"memref.alloc({size}) : {type}", type), element));
            }
            // No constructor or argument expression can have effects in this
            // plan. With no materialized columns, the rows exist only as values
            // in the traversal loops.
            if (columns.Values.Any(column => column.Array.Type != column.Element)) PositiveCountLoop(plan.Counter, bound, index => {
                var arguments = plan.Arguments.Select(argument => (argument.Symbol, Value: Expression(argument.Argument))).ToArray();
                foreach (var (symbol, value) in arguments) packedValues.Add(symbol, value);
                foreach (var (member, (column, element)) in columns) {
                    if (column.Type == element) continue;
                    int valueId = plan.FinalValues[member];
                    var value = Convert(Expression(valueId), element, N(valueId));
                    Operation($"memref.store {value.Name}, {column.Name}[{index.Name}] : {column.Type}");
                }
                foreach (var (symbol, _) in arguments) packedValues.Remove(symbol);
            });
            foreach (int id in segment.Skip(1)) {
                if (!plan.Traversals.TryGetValue(id, out var traversal)) { Statement(id); continue; }
                PositiveCountLoop(traversal.Counter, bound, index => {
                    foreach (var (entry, member) in traversal.Reads) {
                        if (rowNumbers.Contains(member)) {
                            packedReads.Add(entry, (packedValues[traversal.Counter], index, "f64"));
                            continue;
                        }
                        var (column, element) = columns[member];
                        packedReads.Add(entry, (column, index, element));
                    }
                    int body = N(id).fourth;
                    Statement(traversal.AliasValue == 0 ? body : N(N(body).children).next);
                    packedReads.Clear();
                });
            }
            if (!typed)
            {
                Jump(done);
                var fastInitialized = initialized;
                initialized = before;
                Mark(fallback);
                foreach (int id in segment) Statement(id);
                Jump(done);
                initialized.IntersectWith(fastInitialized);
                Mark(done);
            }
            following = N(segment[^1]).next;
            return true;
        }
    }
}
