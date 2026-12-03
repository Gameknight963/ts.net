namespace Tsnet.Compiler;
using static Tsnet.Compiler.CompilerFunctions;

internal class PrivateClassArrayPlan(int declaration, int creation, int push, int construction, int counter,
    List<int> members, Dictionary<int, RecordArrayLoopPlan> traversals)
{
    internal readonly int Declaration = declaration, Creation = creation, Push = push, Construction = construction, Counter = counter;
    internal readonly List<int> Members = members;
    internal readonly Dictionary<int, RecordArrayLoopPlan> Traversals = traversals;
    internal Dictionary<int, int> FinalValues;
    internal List<(int Argument, int Type, int Symbol)> Arguments;
}

internal sealed class IlPrivateClassArray(PrivateClassArrayPlan proof)
    : PrivateClassArrayPlan(proof.Declaration, proof.Creation, proof.Push, proof.Construction,
        proof.Counter, proof.Members, proof.Traversals)
{
    internal int[] Columns = [];
    internal int Method, Owner;
}

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, IlPrivateClassArray> private_class_arrays = [];
    internal readonly Dictionary<int, IlPrivateClassArray> private_class_creation = [], private_class_traversals = [];
    internal readonly Dictionary<int, (int Column, int Counter, TypeKind Kind)> private_class_reads = [];
    internal IlPrivateClassArray private_class_push;
}

internal static partial class CompilerFunctions
{
    internal static void il_prove_private_class_arrays(Compiler c, IlBackend b)
    {
        foreach (var proof in FindPrivateClassArrays(c, b)) {
            var plan = new IlPrivateClassArray(proof);
            int symbol = get_node(plan.Declaration, c).symbol;
            b.private_class_arrays[symbol] = plan;
            b.private_class_creation[plan.Creation] = plan;
            foreach (int read in plan.Traversals.Keys) b.private_class_traversals[read] = plan;
        }
    }

    internal static IEnumerable<PrivateClassArrayPlan> FindPrivateClassArrays(Compiler c, IlBackend b,
        Func<int, bool> isMlirLocal = null)
    {
        bool Candidate(Node variable) => variable.kind == NodeKind.Variable && variable.symbol != 0 && variable.left != 0 &&
            get_type(variable.type, c).kind == TypeKind.Array &&
            get_type(get_type(variable.type, c).element, c).kind == TypeKind.Shape &&
            get_node(variable.left, c) is { kind: NodeKind.Array, children: 0 };
        if (b == null && !Enumerable.Range(1, c.node_store.count()).Any(id => Candidate(get_node(id, c)))) yield break;
        var parents = b?.node_parents ?? il_node_parents(c);
        var written = new HashSet<int>();
        bool IsWritten(int symbol) => b != null ? b.written_symbols.at(symbol) != 0 : written.Contains(symbol);
        bool Local(int symbol) => b != null ? b.global_fields.at(symbol) == 0 && b.capture_fields.at(symbol) == 0 : isMlirLocal(symbol);
        int Counter(int loop, bool length) => b != null ? il_counted_loop(loop, c, b, length) :
            CountedLoopCounter(loop, c, parents, Local, IsWritten, length);
        var definitions = zero_ids(c.symbol_store.count() + 1);
        var declarations = zero_ids(c.symbol_store.count() + 1);
        var parameters = zero_ids(c.symbol_store.count() + 1);
        var statements = new Dictionary<int, (int Block, int Position)>();
        var references = new Dictionary<int, List<int>>();
        for (int i = 1; i <= c.node_store.count(); i++) {
            Node n = get_node(i, c);
            // Direct eval can refer to bindings absent from the checked IR.
            if (n.kind == NodeKind.Name && is_text(n.name, "eval", c)) yield break;
            if (n.kind == NodeKind.Name && n.symbol != 0) {
                if (!references.TryGetValue(n.symbol, out var names)) references[n.symbol] = names = [];
                names.Add(i);
            }
            if (n.kind is NodeKind.Variable or NodeKind.Binding && n.symbol != 0) {
                definitions.at_mut(n.symbol) = i; declarations.at_mut(n.symbol)++;
            }
            if (b == null && n.kind == NodeKind.Name && n.symbol != 0)
                for (int child = i, parent = parents.at(i); parent != 0; child = parent, parent = parents.at(parent)) {
                    var context = get_node(parent, c);
                    if (context.kind == NodeKind.Function) break;
                    if (context.kind == NodeKind.Destructure ||
                        ((context.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForIn or NodeKind.ForOf) && child == context.left)) {
                        written.Add(n.symbol);
                        break;
                    }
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
            if (!Candidate(variable) ||
                declarations.at(variable.symbol) != 1 || parameters.at(variable.symbol) != 0 ||
                IsWritten(variable.symbol) || !Local(variable.symbol) ||
                !references.TryGetValue(variable.symbol, out var names)) continue;
            int function = scalar_owner(declaration, parents, c);
            if (function == 0 ||
                get_node(function, c).right != 0 || get_node(function, c).internal_continuation ||
                !statements.TryGetValue(declaration, out var location) || get_node(function, c).left != location.Block) continue;
            // Every reference must belong to one recognized construction or read loop.
            var uses = new HashSet<int>();
            bool valid = true;
            foreach (int i in names) {
                int root = i;
                while (root != 0 && parents.at(root) != location.Block) root = parents.at(root);
                if (root == 0 || scalar_owner(i, parents, c) != function ||
                    !statements.TryGetValue(root, out var use) || use.Position <= location.Position ||
                    get_node(root, c).kind != NodeKind.For) { valid = false; break; }
                uses.Add(root);
            }
            if (!valid || uses.Count < 2) continue;
            int creation = uses.MinBy(loop => statements[loop].Position);
            int counter = Counter(creation, false);
            if (counter == 0 || !Local(counter)) continue;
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
            if (receiver.kind != NodeKind.Name || receiver.symbol != variable.symbol || construction.next != 0) continue;
            bool literalRecord = b == null && construction.kind == NodeKind.Object;
            int elementType = get_type(variable.type, c).element;
            List<(int Argument, int Type, int Symbol)> arguments = null;
            List<(int Name, int Value)> initializers = null;
            Dictionary<int, int> finalValues = [];
            List<int> members;
            if (literalRecord) {
                if (!TryLiteralRecord(construction, elementType, c, out members, finalValues)) continue;
            } else {
                if (construction.kind != NodeKind.Construct || construction.type != elementType ||
                    !(b != null ? il_numeric_class_eligible(elementType, c, b) : ClassFieldPlan.For(c).Eligible.Contains(elementType))) continue;
                int definition = KnownClassDefinition(call.children, definitions, declarations, parameters, c, IsWritten, false);
                if (definition == 0) continue;
                initializers = ScalarClassInitializers(call.children, definition, c, true, out int count);
                if (initializers == null) continue;
                List<(int Name, int Value)> assignments;
                var owned = initializers.Select(value => value.Name).ToList();
                int constructor = get_node(definition, c).right;
                if (b != null) {
                    if (!scalar_constructor(call.children, constructor, owned, count, c, b, allowEmptyConstructor: true)) continue;
                    b.scalar_constructor_arguments.TryGetValue(call.children, out arguments);
                    b.scalar_constructor_assignments.TryGetValue(call.children, out assignments);
                } else {
                    if (!TryPlanScalarConstructor(call.children, constructor, owned, count, c, null, true, 0, out var proof)) continue;
                    arguments = proof?.Arguments;
                    assignments = proof?.Assignments;
                }
                foreach (var (name, value) in initializers) finalValues.Add(field(elementType, name, c), value);
                if (assignments != null)
                    foreach (var (name, value) in assignments) finalValues[field(elementType, name, c)] = value;
                members = ClassFieldPlan.For(c).Members[elementType];
            }
            // Definedness follows actual values, never just a TypeScript annotation.
            bool Defined(int entry, HashSet<int> names, ref int remaining) {
                if (entry == 0 || --remaining < 0) return false;
                Node n = get_node(entry, c);
                TypeKind kind = get_type(n.type, c).kind;
                if (scalar_class_literal(entry, kind, c)) return true;
                if (n.kind == NodeKind.Name) return names.Contains(n.symbol);
                if (literalRecord && n.kind == NodeKind.Conditional && n.left != 0 && n.right != 0 && n.third != 0 &&
                    kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String && n.fourth == 0 && n.children == 0) {
                    TypeKind testKind = get_type(get_node(n.left, c).type, c).kind;
                    return testKind is TypeKind.Number or TypeKind.Boolean &&
                        get_type(get_node(n.right, c).type, c).kind == kind && get_type(get_node(n.third, c).type, c).kind == kind &&
                        Defined(n.left, names, ref remaining) && Defined(n.right, names, ref remaining) && Defined(n.third, names, ref remaining);
                }
                if (kind != TypeKind.Number || n.kind is not (NodeKind.Binary or NodeKind.Unary)) return false;
                if (literalRecord && (n.left == 0 || n.third != 0 || n.fourth != 0 || n.children != 0 ||
                    get_type(get_node(n.left, c).type, c).kind != TypeKind.Number || (n.kind == NodeKind.Unary ? n.right != 0 :
                    n.right == 0 || get_type(get_node(n.right, c).type, c).kind != TypeKind.Number))) return false;
                int op = get_token(n.token, c).text;
                bool sign = is_text(op, text_plus, c) || is_text(op, text_minus, c);
                bool bitwise = literalRecord && n.kind == NodeKind.Binary &&
                    (is_text(op, "&", c) || is_text(op, "|", c) || is_text(op, "^", c) ||
                     is_text(op, "<<", c) || is_text(op, ">>", c) || is_text(op, ">>>", c));
                return Defined(n.left, names, ref remaining) && (n.kind == NodeKind.Unary ? sign :
                    (sign || bitwise || is_text(op, text_star, c) || is_text(op, text_slash, c)) && Defined(n.right, names, ref remaining));
            }
            var parameterNames = literalRecord ? new HashSet<int> { counter } : new HashSet<int>();
            if (arguments != null) {
                foreach (var argument in arguments) {
                    int remaining = 32;
                    if (!Defined(argument.Argument, [counter], ref remaining)) { valid = false; break; }
                    parameterNames.Add(argument.Symbol);
                }
            }
            if (!valid) continue;
            foreach (int member in members) {
                int remaining = 32;
                if (!finalValues.TryGetValue(member, out int value) || !Defined(value, parameterNames, ref remaining)) {valid = false; break;}
            }
            if (!valid) continue;
            var traversals = new Dictionary<int, RecordArrayLoopPlan>();
            var allowedNames = new HashSet<int> { method.left };
            foreach (int readLoop in uses.Where(use => use != creation)) {
                bool planned = b != null ? il_analyze_record_array_loop(readLoop, c, b, out var read) :
                    AnalyzeRecordArrayLoop(readLoop, c, Counter(readLoop, true), Local, null, out read, literalRecord);
                if (!planned || read.Source != variable.symbol ||
                    read.Owner != elementType || !literalRecord && read.AliasValue != 0 || read.MethodGuard != null ||
                    read.WriteReceiver != 0) {valid = false; break;}
                traversals.Add(readLoop, read);
                Node condition = get_node(get_node(readLoop, c).right, c);
                allowedNames.Add(get_node(condition.right, c).left);
                int alias = 0;
                var aliasReads = new HashSet<int>();
                if (read.AliasValue != 0) {
                    var index = get_node(read.AliasValue, c);
                    if (index.kind != NodeKind.Index) { valid = false; break; }
                    var traversalBody = get_node(get_node(readLoop, c).fourth, c);
                    if (traversalBody.kind != NodeKind.Block || traversalBody.children == 0) { valid = false; break; }
                    var declarationNode = get_node(traversalBody.children, c);
                    alias = declarationNode.symbol;
                    if (!declarationNode.constant || alias == 0 || declarations.at(alias) != 1 || IsWritten(alias)) { valid = false; break; }
                    allowedNames.Add(index.left);
                }
                foreach (var item in read.Reads) {
                    Node property = get_node(item.Entry, c), index = get_node(property.left, c);
                    if (alias != 0 && index.kind == NodeKind.Name && index.symbol == alias) {
                        aliasReads.Add(property.left);
                        continue;
                    }
                    if (index.kind != NodeKind.Index) {valid = false; break;}
                    allowedNames.Add(index.left);
                }
                if (alias != 0 && (!references.TryGetValue(alias, out var aliasUses) || !aliasReads.SetEquals(aliasUses))) valid = false;
            }
            if (!valid) continue;
            if (!allowedNames.SetEquals(names)) continue;
            if (b != null) b.scalar_class_initializers[call.children] = initializers;
            yield return new PrivateClassArrayPlan(declaration, creation, push, call.children, counter, [.. members], traversals) {
                FinalValues = finalValues, Arguments = arguments ?? []
            };
        }
    }

    static bool TryLiteralRecord(Node literal, int type, Compiler c, out List<int> members, Dictionary<int, int> values)
    {
        members = [];
        if (literal.constant || literal.left != 0 || literal.third != 0 || literal.fourth != 0 ||
            !is_text(get_token(literal.token, c).text, "{", c)) return false;
        for (int id = literal.children; id != 0; id = get_node(id, c).next) {
            var property = get_node(id, c);
            if (property.kind != NodeKind.Property || property.constant || property.name == 0 || property.left == 0 ||
                property.right != 0 || property.third != 0 || property.fourth != 0 || property.children != 0 ||
                is_text(property.name, "__proto__", c) || members.Count == 8) return false;
            int member = field(type, property.name, c);
            if (member == 0) return false;
            var shape = get_field(member, c);
            TypeKind kind = get_type(shape.type, c).kind;
            if (shape.optional || kind is not (TypeKind.Number or TypeKind.Boolean or TypeKind.String) ||
                get_type(get_node(property.left, c).type, c).kind != kind || !values.TryAdd(member, property.left)) return false;
            members.Add(member);
        }
        for (int member = get_type(type, c).fields; member != 0; member = get_field(member, c).next)
            if (!values.ContainsKey(member)) return false;
        return members.Count != 0;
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
