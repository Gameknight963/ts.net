namespace Tsnet.Compiler;
using static Tsnet.Compiler.CompilerFunctions;

internal sealed record RecordArrayLoopPlan(int Source, int Counter, int Owner, int AliasValue,
    List<(int Entry, int Member)> Reads, (int Name, int Function)? MethodGuard, int WriteReceiver = 0, int Write = 0);

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, (int Buffer, int Counter, int Owner, int Member, int Element)> record_array_fields = [];
    internal readonly Dictionary<int, (int Element, int Token, TypeKind Kind)> record_array_writes = [];
    internal readonly Dictionary<(int Type, int Low, int High, bool Cache, int Method, int Function), int> class_array_element_guards = [];
    internal int class_array_storage_ref, class_array_fields_ref, class_array_layout_ref, class_array_layout_match_ref;
    internal int class_array_field_layout_ref, class_array_empty_field_layout_ref;
    internal (int Loop, int Buffer, int Counter, int Element, int Guard, int Failure, int Layout, int SecondLayout, int Misses)? record_array_iteration;
}

internal static partial class CompilerFunctions
{
    internal static bool il_record_array_field(int entry, Compiler c, IlBackend b)
    {
        if (il_private_class_array_field(entry, b)) return true;
        if (!b.record_array_fields.TryGetValue(entry, out var read)) return false;
        if (read.Element >= 0) b.emit(0xfe0c, read.Element);
        else {
            b.emit(0xfe0c, read.Buffer); b.load_storage(read.Counter); b.op(0x9a);
            b.emit(0x74, b.classes.at(read.Owner));
        }
        if (read.Member == 0) return true; // The guarded element binding itself.
        if (il_numeric_class_eligible(read.Owner, c, b))
            il_load_class_field(read.Owner, b.numeric_class_members[read.Owner].IndexOf(read.Member), c, b);
        else b.emit(0x7b, b.field_token(read.Member));
        if (get_type(get_node(entry, c).type, c).kind == TypeKind.Boolean && il_numeric_class_eligible(read.Owner, c, b))
            b.call(RuntimeMember.WrapBoolean);
        else if (get_type(get_node(entry, c).type, c).kind != TypeKind.Number &&
            !(il_numeric_class_eligible(read.Owner, c, b) && get_type(get_field(read.Member, c).type, c).kind == TypeKind.String))
            b.from_object(get_node(entry, c).type, c);
        return true;
    }

    internal static void il_record_array_iteration(int entry, IlBackend b)
    {
        if (b.record_array_iteration is not { } probe || probe.Loop != entry) return;
        b.emit(0xfe0c, probe.Buffer); b.load_storage(probe.Counter); b.op(0x9a);
        if (probe.Layout >= 0) b.emit(0xfe0d, probe.Layout);
        if (probe.SecondLayout >= 0) { b.emit(0xfe0d, probe.SecondLayout); b.emit(0xfe0d, probe.Misses); }
        // A single cached layout identifies a field-only guard. Return its
        // success separately so the checked receiver need not merge with null.
        if (probe.Layout >= 0 && probe.SecondLayout < 0) {
            b.emit(0xfe0d, probe.Element); b.emit(0x28, probe.Guard);
            b.emit(0x39, probe.Failure); return;
        }
        b.emit(0x28, probe.Guard); b.emit(0xfe0e, probe.Element);
        b.emit(0xfe0c, probe.Element); b.emit(0x39, probe.Failure);
    }

    internal static void il_release_method_array_throw_roots(IlBackend b)
    {
        if (b.record_array_iteration is not {SecondLayout: >= 0} probe) return;
        // StringLength(null) throws next. Release the optimization's references
        // before a source catch/finally runs, keeping the operand on the stack.
        int present = b.label(); b.op(0x25); b.emit(0x3a, present);
        foreach (int slot in new[] {probe.Layout, probe.SecondLayout, probe.Element}) {
            b.op(0x14); b.emit(0xfe0e, slot);
        }
        b.mark(present);
    }

    static int il_class_array_element_guard(int type, int lowMask, int highMask, bool cache,
        (int Name, int Function)? methodGuard, Compiler c, IlBackend b)
    {
        var key = (type, lowMask, highMask, cache, methodGuard?.Name ?? 0, methodGuard?.Function ?? 0);
        if (b.class_array_element_guards.TryGetValue(key, out int method)) return method;
        int klass = b.classes.at(type);
        if (b.class_array_fields_ref == 0)
            b.class_array_fields_ref = b.plan.method2(6, b.RuntimeToken(RuntimeMember.NumericClassInstanceType), 1, -2, -6, -6, "HasDefinedClassFields");
        if (cache && b.class_array_layout_ref == 0) {
            b.class_array_layout_ref = b.plan.method0(6, b.RuntimeToken(RuntimeMember.TsObjectType), 1, -5, "ClassLayoutToken");
            b.class_array_layout_match_ref = b.plan.method1(6, b.RuntimeToken(RuntimeMember.TsObjectType), 1, -2, -5, "MatchesClassLayout");
        }
        if (cache && methodGuard == null && b.class_array_field_layout_ref == 0) {
            b.class_array_field_layout_ref = b.plan.method0(6, b.RuntimeToken(RuntimeMember.TsObjectType), 1, -5, "ClassFieldLayoutToken");
            b.class_array_empty_field_layout_ref = b.plan.method0(6, b.RuntimeToken(RuntimeMember.TsObjectType), 0, -5, "EmptyClassFieldLayoutToken");
        }
        string name = "Try_element_" + b.class_array_element_guards.Count;
        bool methodCache = cache && methodGuard != null;
        bool fieldCache = cache && !methodCache;
        method = methodCache ? b.plan.method(5, klass, 0x16, klass,
            new[] {-5, b.plan.by_reference(-5), b.plan.by_reference(-5), b.plan.by_reference(-6)}, name) :
            fieldCache ? b.plan.method(5, klass, 0x16, -2,
                new[] {-5, b.plan.by_reference(-5), b.plan.by_reference(klass)}, name) :
            b.plan.method1(5, klass, 0x16, klass, -5, name);
        if (fieldCache) b.plan.parameter_attributes(method, 3, (int)System.Reflection.ParameterAttributes.Out);
        if (cache) b.plan.method_implementation_attributes(method, (int)System.Reflection.MethodImplAttributes.AggressiveInlining);
        b.class_array_element_guards.Add(key, method);
        // Emit this small helper independently of the caller's locals and labels.
        b.plan.local(method, klass);
        void Emit(int op, int value = 0) => b.plan.instruction(method, op, value);
        Emit(0xfe09, 0); Emit(0x75, klass); Emit(0xfe0e, 0);
        Emit(0xfe0c, 0); Emit(0x39, 1);
        // Only immutable shared layouts enter the cache. Private state always
        // takes the original field-mask check. Field-only callers initialize
        // a non-null marker; a cleared cache is used only while exiting.
        if (cache) {
            if (methodCache) { Emit(0xfe09, 1); Emit(0x50); Emit(0x39, 2); }
            Emit(0xfe0c, 0); Emit(0xfe09, 1); Emit(0x50);
            Emit(0x28, b.class_array_layout_match_ref); Emit(0x3a, 3);
            Emit(-1, 2);
        }
        if (methodCache) {
            Emit(0xfe09, 2); Emit(0x50); Emit(0x39, 4);
            Emit(0xfe0c, 0); Emit(0xfe09, 2); Emit(0x50);
            Emit(0x28, b.class_array_layout_match_ref); Emit(0x3a, 3);
            Emit(-1, 4);
            // Keep the former method-array guard's two-layout cache and bound
            // on misses. Highly polymorphic arrays resume ordinary calls.
            Emit(0xfe09, 3); Emit(0x4a); Emit(0x20, 8); Emit(0xfe01); Emit(0x3a, 1);
            Emit(0xfe09, 3); Emit(0xfe09, 3); Emit(0x4a); Emit(0x20, 1); Emit(0x58); Emit(0x54);
        }
        Emit(0xfe0c, 0); Emit(0x20, lowMask); Emit(0x20, highMask);
        Emit(0x28, b.class_array_fields_ref); Emit(0x39, 1);
        if (methodGuard is { } sourceMethod) {
            // A shared header also identifies its class factory/prototype. The
            // loop is source-free, so this method proof lasts until it exits.
            int ownerMethod = b.plan.method0(6, b.RuntimeToken(RuntimeMember.NumericClassInstanceType), 1, -5, "ClassMethodOwner");
            Emit(0xfe0c, 0); Emit(0x28, ownerMethod); Emit(0x39, 1);
            Emit(0xfe0c, 0);
            var text = new Vector<byte>();
            for (int i = 0; i < text_size(sourceMethod.Name, c); i++) text.push(text_byte(sourceMethod.Name, i, c));
            b.plan.raw_string(method, text.view());
            Emit(0x28, b.RuntimeToken(RuntimeMember.GetClassMethodData));
            Emit(0x75, b.function_class_types[sourceMethod.Function]); Emit(0x39, 1);
        }
        if (cache) {
            if (methodCache) { Emit(0xfe09, 2); Emit(0xfe09, 1); Emit(0x50); Emit(0x51); }
            Emit(0xfe09, 1); Emit(0xfe0c, 0);
            Emit(0x28, methodCache ? b.class_array_layout_ref : b.class_array_field_layout_ref); Emit(0x51);
            Emit(-1, 3);
        }
        if (fieldCache) { Emit(0xfe09, 2); Emit(0xfe0c, 0); Emit(0x51); Emit(0x20, 1); }
        else Emit(0xfe0c, 0);
        Emit(0x2a);
        // Release the cached owner before the caller resumes source code.
        Emit(-1, 1);
        if (cache) { Emit(0xfe09, 1); Emit(0x14); Emit(0x51); }
        if (methodCache) { Emit(0xfe09, 2); Emit(0x14); Emit(0x51); }
        if (fieldCache) { Emit(0xfe09, 2); Emit(0x14); Emit(0x51); Emit(0x20, 0); }
        else Emit(0x14);
        Emit(0x2a);
        return method;
    }

    internal static bool il_analyze_record_array_loop(int entry, Compiler c, IlBackend b, out RecordArrayLoopPlan plan)
    {
        plan = null;
        if (b.loop_versions != 0 || b.record_array_fields.Count != 0) return false;
        bool Local(int symbol) => b.global_fields.at(symbol) == 0 && b.capture_fields.at(symbol) == 0;
        return AnalyzeRecordArrayLoop(entry, c, il_counted_loop(entry, c, b, true), Local, b, out plan);
    }

    // Packed reads only need source layout facts. The direct backend can also
    // supply its emitted layout to recognize method calls and field writes.
    internal static bool AnalyzeRecordArrayLoop(int entry, Compiler c, int counter,
        Func<int, bool> isLocal, IlBackend b, out RecordArrayLoopPlan plan, bool literalRecord = false,
        Func<int, int, (int Function, int Field)?> methodLookup = null)
    {
        plan = null;
        Node loop = get_node(entry, c);
        if (loop.kind != NodeKind.For || loop.right == 0 || loop.fourth == 0) return false;
        Node condition = get_node(loop.right, c);
        if (condition.kind != NodeKind.Binary || condition.right == 0) return false;
        Node length = get_node(condition.right, c);
        if (length.kind != NodeKind.Property || length.fourth != 0 || !is_text(length.name, text_length, c)) return false;
        Node source = get_node(length.left, c);
        if (source.kind != NodeKind.Name || source.symbol == 0 || counter == 0 || source.symbol == counter ||
            !isLocal(counter)) return false;
        Node body = get_node(loop.fourth, c);
        int statement = body.kind == NodeKind.Block ? body.children : loop.fourth;
        if (statement == 0) return false;
        int alias = 0, aliasValue = 0;
        Node expression = get_node(statement, c);
        if (expression.kind == NodeKind.Variable) {
            if (b == null && !literalRecord) return false;
            if (expression.symbol == 0 || expression.left == 0 || expression.right != 0 || expression.third != 0 ||
                expression.children != 0 || expression.next == 0 || expression.symbol == source.symbol ||
                expression.symbol == counter || (!literalRecord && !isLocal(expression.symbol)) ||
                expression.type != get_node(expression.left, c).type) return false;
            alias = expression.symbol; aliasValue = expression.left;
            expression = get_node(expression.next, c);
        }
        if (expression.kind != NodeKind.Expression || expression.left == 0 || expression.next != 0) return false;
        Node assignment = get_node(expression.left, c);
        if (assignment.kind != NodeKind.Assign) return false;
        bool write = is_text(get_token(assignment.token, c).text, text_assign, c);
        if (write && b == null) return false;
        if (!write && !is_text(get_token(assignment.token, c).text, text_add_assign, c)) return false;
        Node total = get_node(assignment.left, c);
        if (!write && (total.kind != NodeKind.Name || total.symbol == counter || total.symbol == source.symbol || total.symbol == alias ||
            get_type(total.type, c).kind != TypeKind.Number || !isLocal(total.symbol))) return false;
        if (write && (total.kind != NodeKind.Property || total.fourth != 0 ||
            get_type(total.type, c).kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean) ||
            get_type(total.type, c).kind != get_type(get_node(assignment.right, c).type, c).kind)) return false;
        if (aliasValue != 0) {
            Node index = get_node(aliasValue, c);
            int shape = index.type;
            if (index.kind == NodeKind.Assert && index.left != 0) {
                Node operand = get_node(index.left, c);
                if (operand.type != shape && get_type(operand.type, c).kind is not (TypeKind.Any or TypeKind.Unknown)) return false;
                index = operand;
            }
            if (index.kind != NodeKind.Index || index.fourth != 0) return false;
            Node array = get_node(index.left, c), key = get_node(index.right, c);
            if (array.kind != NodeKind.Name || array.symbol != source.symbol ||
                key.kind != NodeKind.Name || key.symbol != counter) return false;
        }
        int owner = 0;
        (int Name, int Function)? methodGuard = null;
        var reads = new List<(int Entry, int Member)>();
        bool Pure(int item)
        {
            Node node = get_node(item, c);
            TypeKind kind = get_type(node.type, c).kind;
            if (kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean)) return false;
            if (node.kind is NodeKind.Number or NodeKind.String or NodeKind.Boolean) return true;
            if (node.kind == NodeKind.Name) return kind == TypeKind.Number && node.symbol == counter;
            if (node.kind == NodeKind.Call && node.children == 0 && node.left != 0 && kind == TypeKind.Number) {
                Node method = get_node(node.left, c);
                if (method.kind != NodeKind.Property || method.fourth != 0 || method.left == 0 || method.right != 0) return false;
                int shape = get_node(method.left, c).type;
                (int Function, int Field)? resolved = b != null
                    ? il_class_field_method(shape, method.name, c, b, out var direct) ? direct : null
                    : methodLookup?.Invoke(shape, method.name);
                if (resolved is not { } body ||
                    methodGuard is { } previous && (previous.Name != method.name || previous.Function != body.Function)) return false;
                methodGuard = (method.name, body.Function);
                node = method; node.name = body.Field; node.type = get_node(item, c).type;
            }
            if (node.kind == NodeKind.Conditional)
                return get_type(get_node(node.left, c).type, c).kind == TypeKind.Boolean &&
                    Pure(node.left) && Pure(node.right) && Pure(node.third);
            if (node.kind == NodeKind.Property && node.fourth == 0)
            {
                // String length cannot invoke user code. The emitted checked
                // read still rejects invalid dynamically assigned values.
                if (kind == TypeKind.Number && is_text(node.name, text_length, c) &&
                    get_type(get_node(node.left, c).type, c).kind == TypeKind.String)
                    return Pure(node.left);
                Node index = get_node(node.left, c);
                int shape = index.type;
                if (index.kind == NodeKind.Name && index.symbol == alias) index = get_node(aliasValue, c);
                // A single assertion is redundant when the exact-layout probe
                // succeeds. Keep its target type and leave fallback checks intact.
                if (index.kind == NodeKind.Assert && index.left != 0) {
                    Node operand = get_node(index.left, c);
                    // An element already typed differently may have its own
                    // checked conversion, which the target-layout probe cannot prove.
                    if (operand.type != shape && get_type(operand.type, c).kind is not (TypeKind.Any or TypeKind.Unknown)) return false;
                    index = operand;
                }
                if (index.kind != NodeKind.Index || index.fourth != 0) return false;
                Node array = get_node(index.left, c), key = get_node(index.right, c);
                if (array.kind != NodeKind.Name || array.symbol != source.symbol || key.kind != NodeKind.Name || key.symbol != counter) return false;
                int member = field(shape, node.name, c);
                if (get_type(shape, c).kind != TypeKind.Shape || b != null && b.classes.at(shape) == 0 || member == 0 ||
                    get_field(member, c).optional || (owner != 0 && owner != shape)) return false;
                if (b == null) {
                    if (get_type(get_field(member, c).type, c).kind != kind) return false;
                    if (!literalRecord) {
                        var fields = ClassFieldPlan.For(c);
                        if (!fields.Eligible.Contains(shape) || !fields.Members[shape].Contains(member)) return false;
                    }
                } else if (il_numeric_class_eligible(shape, c, b)) {
                    if (!b.numeric_class_members[shape].Contains(member) || get_type(get_field(member, c).type, c).kind != kind) return false;
                }
                else if (get_type(shape, c).name != 0 || b.spread_types.at(shape) != 0 || b.field_token(member) == 0 ||
                    il_dynamic_index_field(member, c) || kind != TypeKind.Number || b.field_storage(member, c) != -3) return false;
                owner = shape; reads.Add((item, member)); return true;
            }
            if (kind != TypeKind.Number || node.kind is not (NodeKind.Binary or NodeKind.Unary)) return false;
            int op = get_token(node.token, c).text;
            bool sign = is_text(op, text_plus, c) || is_text(op, text_minus, c);
            if (get_type(get_node(node.left, c).type, c).kind != TypeKind.Number) return false;
            if (node.kind == NodeKind.Unary) return sign && Pure(node.left);
            return node.kind == NodeKind.Binary && (sign || is_text(op, text_star, c) || is_text(op, text_slash, c)) &&
                get_type(get_node(node.right, c).type, c).kind == TypeKind.Number && Pure(node.left) && Pure(node.right);
        }
        // The same own-data-field proof used for reads also rules out setters.
        if (write) {
            if (!Pure(assignment.left) || !il_numeric_class_eligible(owner, c, b) ||
                get_node(total.left, c).type != owner) return false;
            int index = b.numeric_class_members[owner].IndexOf(reads[^1].Member);
            if (b.class_field_storage[owner][index].Token == 0) return false;
        }
        if (!Pure(assignment.right) || reads.Count == 0 || write && methodGuard != null ||
            aliasValue != 0 && get_node(aliasValue, c).type != owner) return false;
        plan = new(source.symbol, counter, owner, aliasValue, reads, methodGuard,
            write ? total.left : 0, write ? expression.left : 0);
        return true;
    }

    internal static bool il_record_array_loop(int entry, int result, Compiler c, IlBackend b)
    {
        if (!il_analyze_record_array_loop(entry, c, b, out var plan)) return false;
        int counter = plan.Counter, owner = plan.Owner, aliasValue = plan.AliasValue;
        var reads = plan.Reads;
        var methodGuard = plan.MethodGuard;
        int buffer = b.local(-7), bound = b.local(-3), fallback = b.label(), done = b.label();
        bool fused = il_numeric_class_eligible(owner, c, b);
        int element = -1, resume = 0, layout = -1, secondLayout = -1, misses = -1, elementGuard = 0;
        // Array-level guards invoke no user code. The class path checks each
        // element immediately before using it; records retain their full probe.
        b.load(plan.Source);
        if (fused || methodGuard != null) {
            int lowMask = 0, highMask = 0;
            foreach (var read in reads) {
                int index = b.numeric_class_members[owner].IndexOf(read.Member);
                if (index < 16) lowMask |= 3 << (index * 2);
                else highMask |= 3 << ((index - 16) * 2);
            }
            if (fused) {
                // Keep the deoptimization path of a column traversal small.
                // Its ordinary field guard does not need another cache/local.
                bool cache = !b.private_class_traversals.ContainsKey(entry);
                elementGuard = il_class_array_element_guard(owner, lowMask, highMask, cache, methodGuard, c, b);
                element = b.local(b.classes.at(owner)); resume = b.label();
                if (cache) {
                    layout = b.local(-5);
                    if (methodGuard == null) b.emit(0x28, b.class_array_empty_field_layout_ref);
                    else b.op(0x14);
                    b.emit(0xfe0e, layout);
                }
                if (cache && methodGuard != null) {
                    secondLayout = b.local(-5); b.op(0x14); b.emit(0xfe0e, secondLayout);
                    misses = b.local(-6); b.emit(0x20, 0); b.emit(0xfe0e, misses);
                }
                b.record_array_iteration = (entry, buffer, counter, element, elementGuard, resume, layout, secondLayout, misses);
            }
            if (b.class_array_storage_ref == 0)
                b.class_array_storage_ref = b.plan.method1(6, b.RuntimeToken(RuntimeMember.JsType), 0, -7, -5, "TryClassArrayStorage");
            b.emit(0x28, b.class_array_storage_ref);
        }
        else b.emit(0x28, b.plan.specialize(b.RuntimeToken(RuntimeMember.TryPlainRecordArray), b.classes.at(owner)));
        b.emit(0xfe0e, buffer); b.emit(0xfe0c, buffer); b.emit(0x39, fallback);
        b.load(plan.Source); b.call(RuntimeMember.ArrayLength); b.emit(0xfe0e, bound);
        int workerPosition = -1, workerResume = 0;
        var worker = il_class_array_sum_worker(entry, plan, elementGuard, c, b, out int accumulator);
        if (worker != null) {
            int inline = b.label(), count = b.local(-6), subtotal = b.local(-3);
            workerPosition = b.local(-6); workerResume = b.label();
            // Keep short traversals inline; the call pays off over longer runs.
            b.emit(0xfe0c, bound); b.plan.number(b.method, worker.Initial + 63d); b.op(0xfe02); b.emit(0x39, inline);
            b.emit(0xfe0c, bound); b.call(RuntimeMember.LoopLimit); b.emit(0xfe0e, count);
            // Only the scratch is address-exposed. The short inline loop keeps
            // its source accumulator in ordinary scalar storage.
            b.emit(0xfe0c, accumulator); b.emit(0xfe0e, subtotal);
            b.emit(0xfe0c, buffer); b.emit(0x20, worker.Initial); b.emit(0xfe0c, count); b.emit(0xfe0d, subtotal);
            b.emit(0x28, worker.Method); b.emit(0xfe0e, workerPosition);
            b.emit(0xfe0c, subtotal); b.emit(0xfe0e, accumulator);
            b.emit(0xfe0c, workerPosition); b.emit(0xfe0c, count); b.op(0xfe04); b.emit(0x3a, workerResume);
            b.emit(0x38, done); b.mark(inline);
        }
        int saved = b.raw_slot(counter), nonnegative = b.nonnegative_ints.at(counter);
        b.raw_slots.at_mut(counter) = -6; b.nonnegative_ints.at_mut(counter) = 1; b.loop_versions++;
        foreach (var read in reads) b.record_array_fields[read.Entry] = (buffer, counter, owner, read.Member, element);
        if (aliasValue != 0) b.record_array_fields[aliasValue] = (buffer, counter, owner, 0, element);
        if (plan.WriteReceiver != 0) b.record_array_fields[plan.WriteReceiver] = (buffer, counter, owner, 0, element);
        if (plan.Write != 0) {
            int member = reads[0].Member, index = b.numeric_class_members[owner].IndexOf(member);
            // Pure RHS values are defined: literals, counters, guarded state-3
            // fields and primitive operations. Null strings remain defined.
            // The own writable target therefore stays in state 3 after storing.
            b.record_array_writes[plan.Write] = (element, b.class_field_token(owner, index), get_type(get_field(member, c).type, c).kind);
        }
        il_loop_code(entry, result, counter, bound, c, b);
        if (layout >= 0) { b.op(0x14); b.emit(0xfe0e, layout); }
        if (secondLayout >= 0) { b.op(0x14); b.emit(0xfe0e, secondLayout); }
        if (methodGuard != null) { b.op(0x14); b.emit(0xfe0e, element); }
        foreach (var read in reads) b.record_array_fields.Remove(read.Entry);
        if (aliasValue != 0) b.record_array_fields.Remove(aliasValue);
        if (plan.WriteReceiver != 0) b.record_array_fields.Remove(plan.WriteReceiver);
        if (plan.Write != 0) b.record_array_writes.Remove(plan.Write);
        b.record_array_iteration = null;
        b.raw_slots.at_mut(counter) = saved; b.nonnegative_ints.at_mut(counter) = nonnegative;
        b.emit(0x38, done);
        if (fused) {
            int fastCounter = b.slots.at(counter), ordinaryCounter = b.local(saved), ordinary = b.label();
            // Validated iterations cannot invoke user code. Keep their effects
            // and resume at the first failed item, before its RHS or store.
            b.mark(resume); b.emit(0xfe0c, fastCounter); b.op(0x6c); b.emit(0xfe0e, ordinaryCounter);
            b.emit(0x38, ordinary);
            if (workerResume != 0) {
                b.mark(workerResume); b.emit(0xfe0c, workerPosition); b.op(0x6c); b.emit(0xfe0e, ordinaryCounter);
                b.emit(0x38, ordinary);
            }
            // An array-level failure has not executed the initializer yet.
            b.mark(fallback);
            Node initial = get_node(get_node(il_loop_binding(entry, c), c).left, c);
            b.plan.number(b.method, number(get_token(initial.token, c).text, c)); b.emit(0xfe0e, ordinaryCounter);
            b.mark(ordinary); b.slots.at_mut(counter) = ordinaryCounter;
            il_loop_code(entry, result, 0, -1, c, b, initialize: false);
        }
        else {b.mark(fallback); il_loop_body(entry, result, 0, -1, c, b);}
        b.mark(done);
        b.loop_versions--; return true;
    }
}
