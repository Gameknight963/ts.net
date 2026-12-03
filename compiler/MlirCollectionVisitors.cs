using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    readonly Dictionary<int, CollectionAccumulator> collectionVisitors = [];

    void DeclareCollectionVisitors()
    {
        module.AppendLine("""
          func.func private @__tsnet_frame_probe_number(!tsnet.value, i32, i32) -> !tsnet.number
          func.func private @__tsnet_collection_guard(!tsnet.value, !tsnet.value) -> i1
          func.func private @__tsnet_collection_is_set(!tsnet.value) -> i1
          func.func private @__tsnet_collection_length(!tsnet.value) -> i32
          func.func private @__tsnet_collection_view(!tsnet.value) -> !tsnet.collection_view
          func.func private @__tsnet_collection_view_block(!tsnet.collection_view, i32) -> !tsnet.collection_block
          func.func private @__tsnet_collection_block_length(!tsnet.collection_block) -> i32
          func.func private @__tsnet_collection_foreach_from(!tsnet.value, !tsnet.value, i32) -> !tsnet.value
          func.func private @__tsnet_collection_number_pair(!tsnet.value, !tsnet.value, !tsnet.number, !tsnet.number) -> !tsnet.value
        """);
    }

    static string CollectionVisitor(int symbol, bool set) => $"__tsnet_visit_{symbol}_{(set ? "set" : "map")}";

    sealed partial class Body
    {
        Value CollectionNumberPair(Reference reference, Node call)
        {
            var target = ReferenceTarget(reference);
            int first = call.children, second = N(first).next;
            var key = Expression(first);
            var value = Expression(second);
            if (key.Type == "f64" && value.Type == "f64" && key.Addition == null && value.Addition == null)
                return ProducerResult(Call("__tsnet_collection_number_pair", "!tsnet.value", target,
                    reference.Receiver, Pack(key), Pack(value)), call);

            var arguments = Call("__tsnet_call_arguments_new", "!tsnet.value", Integer(2));
            Effect("__tsnet_call_arguments_store", arguments, Integer(0), Convert(key, "!tsnet.value", N(first)));
            Effect("__tsnet_call_arguments_store", arguments, Integer(1), Convert(value, "!tsnet.value", N(second)));
            return ProducerResult(Call("__tsnet_method_packed_arguments", "!tsnet.value", target, reference.Receiver, arguments), call);
        }

        bool TryCollectionForEach(int id, Node target, Node call, out Value result)
        {
            result = default;
            if (!il_collection_accumulator_site(id, C, out int callback)) return false;
            var closure = N(callback);
            if (!owner.collectionVisitors.ContainsKey(closure.symbol)) {
                if (AnalyzeCollectionAccumulator(N(closure.left), C) is not { } proof ||
                    !owner.numericCells.Contains(proof.Target) || !owner.captures.CellSlots.ContainsKey(proof.Target)) return false;
                owner.collectionVisitors.Add(closure.symbol, proof);
            }

            var reference = PropertyReference(target);
            var callable = ReferenceTarget(reference);
            var isBuiltin = Call("__tsnet_collection_guard", "i1", callable, reference.Receiver);
            result = Merge(isBuiltin, Visit, () => InvokeResult(callable, reference.Receiver, callback, call), call);
            return true;

            Value Visit()
            {
                var receiver = reference.Receiver;
                var length = Call("__tsnet_collection_length", "i32", receiver);
                var set = Call("__tsnet_collection_is_set", "i1", receiver);
                var frame = Environment();
                string setPath = Label(), mapPath = Label(), visited = Label();
                var next = new Value("%v" + nextValue++, "i32");
                Line($"cf.cond_br {set.Name}, ^{setPath}, ^{mapPath}");
                Mark(setPath);
                var setNext = Call(CollectionVisitor(closure.symbol, true), "i32", frame, receiver, length);
                Jump($"{visited}({setNext.Name} : i32)");
                Mark(mapPath);
                var mapNext = Call(CollectionVisitor(closure.symbol, false), "i32", frame, receiver, length);
                Jump($"{visited}({mapNext.Name} : i32)");
                Mark($"{visited}({next.Name}: i32)");
                var hasTail = Instruction($"arith.cmpi slt, {next.Name}, {length.Name} : i32", "i1");
                return Merge(hasTail, () => ProducerResult(Call("__tsnet_collection_foreach_from", "!tsnet.value",
                    receiver, Expression(callback), next), call), () => ProducerResult(Undefined(), call), call);
            }
        }

        internal void EmitCollectionVisitor(int symbol, CollectionAccumulator proof, bool set)
        {
            owner.module.AppendLine($"  func.func private @{CollectionVisitor(symbol, set)}(%frame: !tsnet.value, %receiver: !tsnet.value, %length: i32) -> i32 {{");
            var frame = new Value("%frame", "!tsnet.value");
            var receiver = new Value("%receiver", "!tsnet.value");
            var zero = Integer(0);
            var one = Integer(1);
            var binding = Integer(proof.Target);
            var slot = Integer(owner.captures.CellSlots[proof.Target]);
            string probe = Label(), prepare = Label(), block = Label(), entry = Label(), step = Label(), after = Label(), failed = Label(),
                finish = Label(), commit = Label(), done = Label(), none = Label();
            var empty = Instruction($"arith.cmpi eq, %length, {zero.Name} : i32", "i1");
            Line($"cf.cond_br {empty.Name}, ^{none}, ^{probe}");
            Mark(probe);
            var initial = Unpack(Call("__tsnet_frame_probe_number", "!tsnet.number", frame, binding, slot));
            Line($"cf.cond_br {Defined(initial).Name}, ^{prepare}, ^{none}");
            Mark(prepare);
            var view = Call("__tsnet_collection_view", "!tsnet.collection_view", receiver);
            Jump($"{block}({zero.Name}, {initial.Name} : i32, f64)");

            Mark($"{block}(%start: i32, %previous: f64)");
            var entries = Call("__tsnet_collection_view_block", "!tsnet.collection_block", view, new("%start", "i32"));
            var count = Call("__tsnet_collection_block_length", "i32", entries);
            Jump($"{entry}({zero.Name}, %previous : i32, f64)");
            Mark($"{entry}(%offset: i32, %sum: f64)");
            Operation($"%ok, %value, %key = \"tsnet.collection_read\"({entries.Name}, %offset) {{set = {(set ? "true" : "false")}}} : (!tsnet.collection_block, i32) -> (i1, f64, f64)");
            Line($"cf.cond_br %ok, ^{step}, ^{failed}");
            Mark(step);
            var sum = new Value("%sum", "f64");
            var rhs = proof.Update ? Constant(1) : VisitExpression(proof.Right);
            var updated = proof.Plain ? rhs : NumberArithmetic(proof.Opcode switch {
                0x58 => "add", 0x59 => "sub", 0x5a => "mul", _ => "div"
            }, sum, rhs);
            var offset = Instruction($"arith.addi %offset, {one.Name} : i32", "i32");
            var more = Instruction($"arith.cmpi ult, {offset.Name}, {count.Name} : i32", "i1");
            Line($"cf.cond_br {more.Name}, ^{entry}({offset.Name}, {updated.Name} : i32, f64), ^{after}");
            Mark(after);
            var next = Instruction($"arith.addi %start, {count.Name} : i32", "i32");
            var moreBlocks = Instruction($"arith.cmpi ult, {next.Name}, %length : i32", "i1");
            Line($"cf.cond_br {moreBlocks.Name}, ^{block}({next.Name}, {updated.Name} : i32, f64), ^{finish}({next.Name}, {updated.Name} : i32, f64)");
            Mark(failed);
            var resume = Instruction("arith.addi %start, %offset : i32", "i32");
            Jump($"{finish}({resume.Name}, %sum : i32, f64)");
            Mark($"{finish}(%processed: i32, %result: f64)");
            var any = Instruction($"arith.cmpi ne, %processed, {zero.Name} : i32", "i1");
            Line($"cf.cond_br {any.Name}, ^{commit}, ^{done}");
            Mark(commit);
            Effect("__tsnet_frame_write_number_slot", frame, binding, slot, Pack(new("%result", "f64")), Boolean(false));
            Jump(done);
            Mark(done); Line("func.return %processed : i32");
            Mark(none); Line($"func.return {zero.Name} : i32");
            owner.module.AppendLine("  }");

            Value NumberArithmetic(string op, Value left, Value right) =>
                Instruction($"arith.{op}f {left.Name}, {right.Name} : f64", "f64");
            Value VisitExpression(int id)
            {
                var node = N(id);
                if (node.kind == NodeKind.Name) return node.symbol == proof.Target ? sum
                    : new(node.symbol == proof.Parameters[0] ? "%value" : "%key", "f64");
                if (node.kind == NodeKind.Number) return Constant(number(get_token(node.token, C).text, C));
                var left = VisitExpression(node.left);
                string op = owner.Op(node);
                if (node.kind == NodeKind.Unary) return op == "-" ? Instruction($"arith.negf {left.Name} : f64", "f64") : left;
                return NumberArithmetic(op switch { "+" => "add", "-" => "sub", "*" => "mul", _ => "div" }, left, VisitExpression(node.right));
            }
        }
    }
}
