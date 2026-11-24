namespace Tsnet.Compiler;
using static Tsnet.Compiler.CompilerFunctions;

internal sealed class PrivateClassArrayPlan(int declaration, int creation, int push, int construction, int counter,
    List<int> members, Dictionary<int, RecordArrayLoopPlan> traversals)
{
    internal readonly int Declaration = declaration, Creation = creation, Push = push, Construction = construction, Counter = counter;
    internal readonly List<int> Members = members;
    internal readonly Dictionary<int, RecordArrayLoopPlan> Traversals = traversals;
    internal int[] Columns = [];
    internal int Method, Owner;
}

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, PrivateClassArrayPlan> private_class_arrays = [];
    internal readonly Dictionary<int, PrivateClassArrayPlan> private_class_creation = [], private_class_traversals = [];
    internal readonly Dictionary<int, (int Column, int Counter, TypeKind Kind)> private_class_reads = [];
    internal PrivateClassArrayPlan private_class_push;
}

internal static partial class CompilerFunctions
{
    internal static void il_prove_private_class_arrays(Compiler c, IlBackend b)
    {
        var definitions = zero_ids(c.symbol_store.count() + 1);
        var declarations = zero_ids(c.symbol_store.count() + 1);
        var parameters = zero_ids(c.symbol_store.count() + 1);
        var statements = new Dictionary<int, (int Block, int Position)>();
        var references = new Dictionary<int, List<int>>();
        for (int i = 1; i <= c.node_store.count(); i++) {
            Node n = get_node(i, c);
            // Direct eval can refer to bindings absent from the checked IR.
            if (n.kind == NodeKind.Name && is_text(n.name, "eval", c)) return;
            if (n.kind == NodeKind.Name && n.symbol != 0) {
                if (!references.TryGetValue(n.symbol, out var names)) references[n.symbol] = names = [];
                names.Add(i);
            }
            if (n.kind is NodeKind.Variable or NodeKind.Binding && n.symbol != 0) {
                definitions.at_mut(n.symbol) = i; declarations.at_mut(n.symbol)++;
            }
            if (n.kind == NodeKind.Function)
                for (int p = n.children; p != 0; p = get_node(p, c).next)
                    if (get_node(p, c).symbol != 0) parameters.at_mut(get_node(p, c).symbol) = 1;
            if (n.kind == NodeKind.Block) {
                int position = 0;
                for (int child = n.children; child != 0; child = get_node(child, c).next)
                    statements[child] = (i, position++);
            }
        }
        for (int declaration = 1; declaration <= c.node_store.count(); declaration++) {
            Node variable = get_node(declaration, c);
            if (variable.kind != NodeKind.Variable || variable.symbol == 0 || variable.left == 0 ||
                declarations.at(variable.symbol) != 1 || parameters.at(variable.symbol) != 0 ||
                b.written_symbols.at(variable.symbol) != 0 || b.global_fields.at(variable.symbol) != 0 ||
                b.capture_fields.at(variable.symbol) != 0 || get_type(variable.type, c).kind != TypeKind.Array ||
                get_type(get_type(variable.type, c).element, c).kind != TypeKind.Shape ||
                !references.TryGetValue(variable.symbol, out var names)) continue;
            Node literal = get_node(variable.left, c);
            int function = scalar_owner(declaration, b.node_parents, c);
            if (literal.kind != NodeKind.Array || literal.children != 0 || function == 0 ||
                get_node(function, c).right != 0 || get_node(function, c).internal_continuation ||
                !statements.TryGetValue(declaration, out var location) || get_node(function, c).left != location.Block) continue;
            // Every reference must belong to one recognized construction or read loop.
            var uses = new HashSet<int>();
            bool valid = true;
            foreach (int i in names) {
                int root = i;
                while (root != 0 && b.node_parents.at(root) != location.Block) root = b.node_parents.at(root);
                if (root == 0 || scalar_owner(i, b.node_parents, c) != function ||
                    !statements.TryGetValue(root, out var use) || use.Position <= location.Position ||
                    get_node(root, c).kind != NodeKind.For) { valid = false; break; }
                uses.Add(root);
            }
            if (!valid || uses.Count < 2) continue;
            int creation = uses.MinBy(loop => statements[loop].Position);
            int counter = il_counted_loop(creation, c, b);
            if (counter == 0 || b.capture_fields.at(counter) != 0 || b.global_fields.at(counter) != 0) continue;
            Node initial = get_node(get_node(il_loop_binding(creation, c), c).left, c);
            if (number(get_token(initial.token, c).text, c) != 0) continue;
            Node loop = get_node(creation, c), body = get_node(loop.fourth, c);
            int statement = body.kind == NodeKind.Block ? body.children : loop.fourth;
            if (statement == 0) continue;
            Node expression = get_node(statement, c);
            if (expression.kind != NodeKind.Expression || expression.next != 0 || expression.left == 0) continue;
            int push = expression.left;
            Node call = get_node(push, c), method = get_node(call.left, c);
            if (call.kind != NodeKind.Call || call.children == 0 || method.kind != NodeKind.Property ||
                method.fourth != 0 || !is_text(method.name, text_push, c)) continue;
            Node receiver = get_node(method.left, c), construction = get_node(call.children, c);
            if (receiver.kind != NodeKind.Name || receiver.symbol != variable.symbol ||
                construction.kind != NodeKind.Construct || construction.next != 0 ||
                construction.type != get_type(variable.type, c).element || !il_numeric_class_eligible(construction.type, c, b)) continue;
            var initializers = scalar_class_fields(call.children, definitions, declarations, parameters, c, b, heapConstruction: true);
            if (initializers == null) continue;
            // Definedness follows actual values, never just a TypeScript annotation.
            bool Defined(int entry, HashSet<int> names, ref int remaining) {
                if (entry == 0 || --remaining < 0) return false;
                Node n = get_node(entry, c);
                TypeKind kind = get_type(n.type, c).kind;
                if (scalar_class_literal(entry, kind, c)) return true;
                if (n.kind == NodeKind.Name) return names.Contains(n.symbol);
                if (kind != TypeKind.Number || n.kind is not (NodeKind.Binary or NodeKind.Unary)) return false;
                int op = get_token(n.token, c).text;
                bool sign = is_text(op, text_plus, c) || is_text(op, text_minus, c);
                return Defined(n.left, names, ref remaining) && (n.kind == NodeKind.Unary ? sign :
                    (sign || is_text(op, text_star, c) || is_text(op, text_slash, c)) && Defined(n.right, names, ref remaining));
            }
            var parameterNames = new HashSet<int>();
            if (b.scalar_constructor_arguments.TryGetValue(call.children, out var arguments)) {
                foreach (var argument in arguments) {
                    int remaining = 32;
                    if (!Defined(argument.Argument, [counter], ref remaining)) { valid = false; break; }
                    parameterNames.Add(argument.Symbol);
                }
            }
            if (!valid) continue;
            var finalValues = initializers.ToDictionary(value => field(construction.type, value.Name, c), value => value.Value);
            if (b.scalar_constructor_assignments.TryGetValue(call.children, out var assignments))
                foreach (var assignment in assignments) finalValues[field(construction.type, assignment.Name, c)] = assignment.Value;
            var members = b.numeric_class_members[construction.type];
            foreach (int member in members) {
                int remaining = 32;
                if (!finalValues.TryGetValue(member, out int value) || !Defined(value, parameterNames, ref remaining)) {valid = false; break;}
            }
            if (!valid) continue;
            var traversals = new Dictionary<int, RecordArrayLoopPlan>();
            var allowedNames = new HashSet<int> { method.left };
            foreach (int readLoop in uses.Where(use => use != creation)) {
                if (!il_analyze_record_array_loop(readLoop, c, b, out var read) || read.Source != variable.symbol ||
                    read.Owner != construction.type || read.AliasValue != 0 || read.MethodGuard != null ||
                    read.WriteReceiver != 0) {valid = false; break;}
                traversals.Add(readLoop, read);
                Node condition = get_node(get_node(readLoop, c).right, c);
                allowedNames.Add(get_node(condition.right, c).left);
                foreach (var item in read.Reads) {
                    Node property = get_node(item.Entry, c), index = get_node(property.left, c);
                    // Assertions and aliases retain the original representation initially.
                    if (index.kind != NodeKind.Index) {valid = false; break;}
                    allowedNames.Add(index.left);
                }
            }
            if (!valid) continue;
            if (!allowedNames.SetEquals(names)) continue;
            b.scalar_class_initializers[call.children] = initializers;
            var plan = new PrivateClassArrayPlan(declaration, creation, push, call.children, counter, [.. members], traversals);
            b.private_class_arrays[variable.symbol] = plan;
            b.private_class_creation[creation] = plan;
            foreach (int read in traversals.Keys) b.private_class_traversals[read] = plan;
        }
    }

    internal static void il_private_class_array_initialize(int entry, Compiler c, IlBackend b)
    {
        if (!b.private_class_arrays.TryGetValue(get_node(entry, c).symbol, out var plan) || plan.Declaration != entry) return;
        plan.Method = b.method; plan.Owner = b.local(-5);
        plan.Columns = plan.Members.Select(member => b.local(get_type(get_field(member, c).type, c).kind switch {
            TypeKind.Number => -12, TypeKind.Boolean => -14, _ => -15
        })).ToArray();
        foreach (int slot in plan.Columns) {b.op(0x14); b.emit(0xfe0e, slot);}
        b.op(0x14); b.emit(0xfe0e, plan.Owner);
    }

    internal static bool il_private_class_array_creation(int entry, int result, int counter, int bound, Compiler c, IlBackend b)
    {
        if (counter == 0 || !b.private_class_creation.TryGetValue(entry, out var plan) || plan.Method != b.method ||
            b.private_class_push != null) return false;
        int fallback = b.label(), done = b.label(), count = b.local(-6);
        b.load(get_node(plan.Declaration, c).symbol); b.emit(0xfe0c, bound);
        b.call(RuntimeMember.CanGuardPrivateArrayPush); b.emit(0x39, fallback);
        Node construction = get_node(plan.Construction, c);
        il_boxed(construction.left, c, b); b.emit(0xfe0e, plan.Owner);
        b.emit(0xfe0c, plan.Owner);
        b.emit(0x28, b.plan.specialize(b.RuntimeToken(RuntimeMember.CanPackClassArray), b.classes.at(construction.type)));
        b.emit(0x39, fallback);
        b.emit(0xfe0c, bound); b.call(RuntimeMember.LoopLimit); b.emit(0xfe0e, count);
        for (int i = 0; i < plan.Members.Count; i++) {
            TypeKind kind = get_type(get_field(plan.Members[i], c).type, c).kind;
            b.emit(0xfe0c, count); b.emit(0x8d, b.RuntimeToken(kind switch {
                TypeKind.Number => RuntimeMember.DoubleType, TypeKind.Boolean => RuntimeMember.BooleanType, _ => RuntimeMember.StringType
            })); b.emit(0xfe0e, plan.Columns[i]);
        }
        b.private_class_push = plan;
        il_loop_code(entry, result, counter, bound, c, b);
        b.private_class_push = null;
        b.emit(0x38, done); b.mark(fallback);
        il_loop_code(entry, result, counter, bound, c, b); b.mark(done);
        return true;
    }

    internal static bool il_private_class_array_push(int entry, Compiler c, IlBackend b)
    {
        if (b.private_class_push is not { } plan || plan.Push != entry) return false;
        var fields = plan.Members.Select(member => new ScalarField {
            name = get_field(member, c).name, type = get_field(member, c).type,
            slot = b.local(b.type(get_field(member, c).type, c))
        }).ToList();
        il_scalar_class_initialize(plan.Construction, fields, c, b);
        for (int i = 0; i < fields.Count; i++) {
            TypeKind kind = get_type(fields[i].type, c).kind;
            b.emit(0xfe0c, plan.Columns[i]); b.load_storage(plan.Counter); b.emit(0xfe0c, fields[i].slot);
            if (kind == TypeKind.Number) b.call(RuntimeMember.NumberValue);
            else if (kind == TypeKind.Boolean) b.call(RuntimeMember.BooleanValue);
            else b.emit(0x74, b.RuntimeToken(RuntimeMember.StringType));
            b.op(kind switch {TypeKind.Number => 0xa1, TypeKind.Boolean => 0x9c, _ => 0xa2});
        }
        b.load_storage(plan.Counter); b.emit(0x20, 1); b.op(0x58); b.op(0x6c); b.call(RuntimeMember.WrapNumber);
        return true;
    }

    internal static bool il_private_class_array_loop(int entry, int result, Compiler c, IlBackend b)
    {
        if (!b.private_class_traversals.TryGetValue(entry, out var plan) || plan.Method != b.method ||
            b.private_class_reads.Count != 0) return false;
        var read = plan.Traversals[entry];
        int fallback = b.label(), done = b.label(), bound = b.local(-3);
        b.emit(0xfe0c, plan.Columns[0]); b.emit(0x39, fallback);
        b.emit(0xfe0c, plan.Columns[0]); b.op(0x8e); b.op(0x6c); b.emit(0xfe0e, bound);
        int saved = b.raw_slot(read.Counter), nonnegative = b.nonnegative_ints.at(read.Counter);
        b.raw_slots.at_mut(read.Counter) = -6; b.nonnegative_ints.at_mut(read.Counter) = 1;
        foreach (var item in read.Reads) b.private_class_reads[item.Entry] =
            (plan.Columns[plan.Members.IndexOf(item.Member)], read.Counter, get_type(get_field(item.Member, c).type, c).kind);
        il_loop_code(entry, result, read.Counter, bound, c, b);
        b.private_class_reads.Clear();
        b.raw_slots.at_mut(read.Counter) = saved; b.nonnegative_ints.at_mut(read.Counter) = nonnegative;
        b.emit(0xfe0c, plan.Owner); b.call(RuntimeMember.KeepAlive);
        b.emit(0x38, done); b.mark(fallback);
        if (!il_record_array_loop(entry, result, c, b)) il_loop_body(entry, result, 0, -1, c, b);
        b.mark(done); return true;
    }

    internal static bool il_private_class_array_field(int entry, IlBackend b)
    {
        if (!b.private_class_reads.TryGetValue(entry, out var read)) return false;
        b.emit(0xfe0c, read.Column); b.load_storage(read.Counter);
        b.op(read.Kind switch {TypeKind.Number => 0x99, TypeKind.Boolean => 0x91, _ => 0x9a});
        if (read.Kind == TypeKind.Boolean) b.call(RuntimeMember.WrapBoolean);
        return true;
    }
}
