namespace Tsnet.Compiler;

internal sealed record ClassArraySumWorker(int Method, int Counter, int Owner, int Right, int Guard,
    int Initial, List<(int Entry, int Member)> Reads);

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, ClassArraySumWorker> class_array_sums = [];
}

internal static partial class CompilerFunctions
{
    static ClassArraySumWorker il_class_array_sum_worker(int entry, RecordArrayLoopPlan plan, int guard,
        Compiler c, IlBackend b, out int accumulator)
    {
        accumulator = -1;
        if (plan.MethodGuard == null || plan.Write != 0 || b.private_class_traversals.ContainsKey(entry) ||
            plan.Reads.Any(read => get_type(get_field(read.Member, c).type, c).kind is not (TypeKind.Number or TypeKind.Boolean))) return null;
        Node loop = get_node(entry, c), body = get_node(loop.fourth, c);
        int statement = body.kind == NodeKind.Block ? body.children : loop.fourth;
        if (get_node(statement, c).kind == NodeKind.Variable) statement = get_node(statement, c).next;
        Node assignment = get_node(get_node(statement, c).left, c), total = get_node(assignment.left, c);
        if (total.kind != NodeKind.Name || b.raw_slot(total.symbol) != -3 || b.slots.at(total.symbol) < 0 ||
            b.global_cache.at(total.symbol) != 0) return null;
        var reads = plan.Reads.Select(read => read.Entry).ToHashSet();
        bool Nonthrowing(int item)
        {
            Node n = get_node(item, c);
            if (get_type(n.type, c).kind is not (TypeKind.Number or TypeKind.Boolean)) return false;
            if (reads.Contains(item) || n.kind is NodeKind.Number or NodeKind.Boolean) return true;
            if (n.kind == NodeKind.Name) return n.symbol == plan.Counter;
            if (n.kind == NodeKind.Conditional) return Nonthrowing(n.left) && Nonthrowing(n.right) && Nonthrowing(n.third);
            if (n.kind is not (NodeKind.Binary or NodeKind.Unary)) return false;
            int op = get_token(n.token, c).text;
            bool sign = is_text(op, text_plus, c) || is_text(op, text_minus, c);
            if (n.kind == NodeKind.Unary) return sign && Nonthrowing(n.left);
            return (sign || is_text(op, text_star, c) || is_text(op, text_slash, c)) && Nonthrowing(n.left) && Nonthrowing(n.right);
        }
        // The prefix is committed on return, so even literal string operations
        // remain in the original loop rather than throwing inside this worker.
        if (!Nonthrowing(assignment.right)) return null;
        accumulator = b.slots.at(total.symbol);
        if (b.class_array_sums.TryGetValue(entry, out var existing)) return existing;
        Node initial = get_node(get_node(il_loop_binding(entry, c), c).left, c);
        int start = (int)number(get_token(initial.token, c).text, c);
        int method = b.plan.method(5, b.classes.at(plan.Owner), 0x16, -6,
            [-7, -6, -6, b.plan.by_reference(-3)], "Sum_class_array_" + b.class_array_sums.Count);
        // These isolated numeric loops benefit from full optimization on their
        // first call; OSR versions can otherwise keep the sum on the stack.
        b.plan.method_implementation_attributes(method, (int)(System.Reflection.MethodImplAttributes.NoInlining |
            System.Reflection.MethodImplAttributes.AggressiveOptimization));
        var worker = new ClassArraySumWorker(method, plan.Counter, plan.Owner, assignment.right, guard, start, plan.Reads);
        b.class_array_sums.Add(entry, worker);
        return worker;
    }

    static void il_class_array_sum_bodies(Compiler c, IlBackend b)
    {
        if (b.class_array_sums.Count == 0) return;
        if (b.record_array_fields.Count != 0 || b.record_array_writes.Count != 0 || b.record_array_iteration != null ||
            b.loop_getter_values.Count != 0 || b.loop_getter_bodies.Count != 0 || b.loop_getter_choices.Count != 0 || b.private_class_reads.Count != 0)
            throw new InvalidOperationException("Array traversal mappings must be inactive before emitting sum workers");
        foreach (var worker in b.class_array_sums.Values) {
            int oldSlot = b.slots.at(worker.Counter), oldRaw = b.raw_slots.at(worker.Counter), oldNonnegative = b.nonnegative_ints.at(worker.Counter);
            b.begin(worker.Method);
            int counter = b.local(-6), sum = b.local(-3), element = b.local(b.classes.at(worker.Owner));
            int first = b.local(-5), second = b.local(-5), misses = b.local(-6);
            b.slots.at_mut(worker.Counter) = counter; b.raw_slots.at_mut(worker.Counter) = -6; b.nonnegative_ints.at_mut(worker.Counter) = 1;
            foreach (var read in worker.Reads) b.record_array_fields[read.Entry] = (-1, worker.Counter, worker.Owner, read.Member, element);
            try {
                int finish = b.label(), check = b.label(), add = b.label(), slow = b.label();
                b.emit(0xfe09, 1); b.emit(0xfe0e, counter);
                b.emit(0xfe09, 3); b.op(0x4f); b.emit(0xfe0e, sum);
                b.op(0x14); b.emit(0xfe0e, first); b.op(0x14); b.emit(0xfe0e, second);
                b.emit(0x20, 0); b.emit(0xfe0e, misses);
                void InRange() {b.emit(0xfe0c, counter); b.emit(0xfe09, 2); b.op(0xfe04); b.emit(0x39, finish);}
                void Validate(bool fromBuffer)
                {
                    if (fromBuffer) {b.emit(0xfe09, 0); b.emit(0xfe0c, counter); b.op(0x9a);}
                    else b.emit(0xfe0c, element);
                    b.emit(0xfe0d, first); b.emit(0xfe0d, second); b.emit(0xfe0d, misses);
                    b.emit(0x28, worker.Guard); b.emit(0xfe0e, element);
                    b.emit(0xfe0c, element); b.emit(0x39, finish);
                    b.emit(0xfe0c, first); b.emit(0x39, finish);
                }
                void Add()
                {
                    b.emit(0xfe0c, sum); il_number(worker.Right, c, b); b.op(0x58); b.emit(0xfe0e, sum);
                    b.emit(0xfe0c, counter); b.emit(0x20, 1); b.op(0x58); b.emit(0xfe0e, counter);
                }
                // Validate the first item separately. Every following iteration
                // starts with a non-null first layout or exits through finish.
                InRange(); Validate(true); Add();
                b.mark(check); InRange();
                b.emit(0xfe09, 0); b.emit(0xfe0c, counter); b.op(0x9a); b.emit(0x75, b.classes.at(worker.Owner)); b.emit(0xfe0e, element);
                b.emit(0xfe0c, element); b.emit(0x39, finish);
                b.emit(0xfe0c, element); b.emit(0xfe0c, first); b.emit(0x28, b.class_array_layout_match_ref); b.emit(0x3a, add);
                b.emit(0xfe0c, second); b.emit(0x39, slow);
                b.emit(0xfe0c, element); b.emit(0xfe0c, second); b.emit(0x28, b.class_array_layout_match_ref); b.emit(0x3a, add);
                b.mark(slow); Validate(false);
                b.mark(add); Add(); b.emit(0x38, check);
                b.mark(finish);
                foreach (int slot in new[] {first, second, element}) {b.op(0x14); b.emit(0xfe0e, slot);}
                b.emit(0xfe09, 3); b.emit(0xfe0c, sum); b.op(0x57);
                b.emit(0xfe0c, counter); b.op(0x2a);
            } finally {
                foreach (var read in worker.Reads) b.record_array_fields.Remove(read.Entry);
                b.slots.at_mut(worker.Counter) = oldSlot; b.raw_slots.at_mut(worker.Counter) = oldRaw; b.nonnegative_ints.at_mut(worker.Counter) = oldNonnegative;
            }
        }
    }
}
