namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value TypedCollectionVisit(Node call, CollectionAccumulator proof)
        {
            if (!initialized.Contains(proof.Target) && !switchBindings.ContainsKey(proof.Target))
                throw RejectTyped(call, "Collection callback may read a binding before initialization");
            var collection = Expression(N(call.left).left);
            bool isMap = collection.Type == NumericMapStorage;
            string prefix = TypedCollectionPrefix(collection.Type);
            var count = Call(prefix + "slots", "i32", collection);
            var buffer = isMap ? Call(prefix + "dense", "memref<?xf64>", collection) : default;
            var dense = isMap ? Call("__tsnet_has_packed_number_buffer", "i1", buffer) :
                Call(prefix + "is_dense", "i1", collection);
            var zero = Integer(0);
            var one = Integer(1);
            string densePath = Label(), sparsePath = Label(), end = Label();
            Line($"cf.cond_br {dense.Name}, ^{densePath}, ^{sparsePath}");
            Mark(densePath);
            EmitLoop(packed: true);
            Mark(sparsePath);
            EmitLoop(packed: false);
            Mark(end);
            return new("", "void");

            void EmitLoop(bool packed)
            {
                bool readsKey = proof.Parameters.Count >= (isMap ? 2 : 1);
                var firstKey = packed && readsKey ? Call(prefix + "first_key", "f64", collection) : default;
                string loop = Label(), read = Label(), step = Label();
                var slot = new Value("%v" + nextValue++, "i32");
                Jump($"{loop}({zero.Name} : i32)");
                Mark($"{loop}({slot.Name}: i32)");
                var more = Instruction($"arith.cmpi ult, {slot.Name}, {count.Name} : i32", "i1");
                Line($"cf.cond_br {more.Name}, ^{read}, ^{end}");
                Mark(read);
                if (!packed)
                {
                    string visit = Label();
                    var live = Call(prefix + "live", "i1", collection, slot);
                    Line($"cf.cond_br {live.Name}, ^{visit}, ^{step}");
                    Mark(visit);
                }
                var current = Read(Binding(proof.Target));
                var value = isMap && proof.Parameters.Count >= 1 ? ReadValue() : default;
                var key = readsKey ? ReadKey() : default;
                if (!isMap) value = key;
                var right = proof.Update ? Constant(1) : VisitExpression(proof.Right, current, value, key);
                var result = proof.Plain ? right : Arithmetic(proof.Opcode switch {
                    0x58 => "add", 0x59 => "sub", 0x5a => "mul", _ => "div"
                }, current, right);
                Store(proof.Target, result);
                Jump(step);
                Mark(step);
                var next = Instruction($"arith.addi {slot.Name}, {one.Name} : i32", "i32");
                Jump($"{loop}({next.Name} : i32)");

                Value ReadValue()
                {
                    if (!packed) return Unpack(Call(prefix + "value", "!tsnet.number", collection, slot));
                    var offset = Instruction($"arith.index_cast {slot.Name} : i32 to index", "index");
                    return Instruction($"memref.load {buffer.Name}[{offset.Name}] : memref<?xf64>", "f64");
                }
                Value ReadKey()
                {
                    if (!packed) return Unpack(Call(prefix + "key", "!tsnet.number", collection, slot));
                    var offset = Instruction($"arith.sitofp {slot.Name} : i32 to f64", "f64");
                    return Arithmetic("add", firstKey, offset);
                }
            }

            Value Arithmetic(string op, Value lhs, Value rhs)
            {
                var left = NumericValue(lhs, call);
                var right = NumericValue(rhs, call);
                return Instruction($"arith.{op}f {left.Name}, {right.Name} : f64", "f64");
            }
            Value VisitExpression(int id, Value current, Value value, Value key)
            {
                var node = N(id);
                if (node.kind == NodeKind.Name)
                    return node.symbol == proof.Target ? current : node.symbol == proof.Parameters[0] ? value : key;
                if (node.kind == NodeKind.Number) return Expression(id);
                var left = VisitExpression(node.left, current, value, key);
                string op = owner.Op(node);
                if (node.kind == NodeKind.Unary)
                {
                    left = NumericValue(left, node);
                    return op == "-" ? Instruction($"arith.negf {left.Name} : f64", "f64") : left;
                }
                return Arithmetic(op switch { "+" => "add", "-" => "sub", "*" => "mul", _ => "div" },
                    left, VisitExpression(node.right, current, value, key));
            }
        }
    }
}
