namespace Tsnet.Compiler;

internal sealed record ScalarFunctionLoopPlan(int Binding, int Construction, int Tail, int Accumulator,
    List<int> Members, Dictionary<int, int> Reads, CompilerFunctions.ScalarConstructorPlan Constructor);

internal static partial class CompilerFunctions
{
    // Both constructor expressions and consumers must stay in primitive numeric
    // evaluation. The caller establishes what each name/property can denote.
    internal static bool scalar_numeric_expression(int entry, Func<int, bool> leaf, Compiler c, ref int remaining)
    {
        if (entry == 0 || --remaining < 0) return false;
        Node n = get_node(entry, c);
        if (n.type == 0 || get_type(n.type, c).kind != TypeKind.Number) return false;
        if (scalar_class_literal(entry, TypeKind.Number, c) || leaf(entry)) return true;
        if (n.third != 0 || n.fourth != 0 || n.children != 0 || n.kind is not (NodeKind.Unary or NodeKind.Binary)) return false;
        int op = get_token(n.token, c).text;
        bool sign = is_text(op, text_plus, c) || is_text(op, text_minus, c);
        return scalar_numeric_expression(n.left, leaf, c, ref remaining) &&
            (n.kind == NodeKind.Unary ? sign && n.right == 0 :
                (sign || is_text(op, text_star, c) || is_text(op, text_slash, c)) &&
                scalar_numeric_expression(n.right, leaf, c, ref remaining));
    }

    internal static bool il_scalar_function_constructor_loop(int entry, int result, int counter, int bound, Compiler c, IlBackend b)
    {
        if (counter == 0 || bound < 0 || b.scalar_binding_constructions.Count != 0) return false;
        bool Local(int symbol) => b.capture_fields.at(symbol) == 0 && b.global_fields.at(symbol) == 0;
        if (!AnalyzeScalarFunctionLoop(entry, counter, c, b.node_parents, Local, b, out var plan)) return false;
        int first = plan.Binding, constructionEntry = plan.Construction, symbol = get_node(first, c).symbol;
        int fallback = b.label(), done = b.label();
        b.emit(0xfe0c, bound); b.plan.number(b.method, 0); b.op(0xfe02); b.emit(0x39, fallback);
        foreach (int member in plan.Members) {
            il_text(get_field(member, c).name, c, b); b.call(RuntimeMember.CanInitializeFreshFunctionField); b.emit(0x39, fallback);
        }
        b.scalar_roots.at_mut(symbol) = symbol;
        b.scalar_binding_constructions[first] = constructionEntry;
        bool hadInitializers = b.scalar_class_initializers.TryGetValue(constructionEntry, out var previousInitializers);
        b.scalar_class_initializers[constructionEntry] = [];
        il_loop_code(entry, result, counter, bound, c, b);
        if (hadInitializers) b.scalar_class_initializers[constructionEntry] = previousInitializers;
        else b.scalar_class_initializers.Remove(constructionEntry);
        b.scalar_binding_constructions.Remove(first);
        b.scalar_roots.at_mut(symbol) = 0;
        b.emit(0x38, done); b.mark(fallback);
        il_loop_code(entry, result, counter, bound, c, b); b.mark(done);
        return true;
    }

    internal static bool AnalyzeScalarFunctionLoop(int entry, int counter, Compiler c, Vector<int> parents,
        Func<int, bool> isLocal, IlBackend b, out ScalarFunctionLoopPlan plan)
    {
        plan = null;
        Node loop = get_node(entry, c);
        if (loop.kind != NodeKind.For || loop.fourth == 0) return false;
        Node body = get_node(loop.fourth, c);
        int first = body.kind == NodeKind.Block ? body.children : loop.fourth;
        if (first == 0) return false;
        Node binding = get_node(first, c);
        if (binding.kind != NodeKind.Variable || binding.left == 0 || binding.next == 0 || binding.symbol == 0 ||
            binding.right != 0 || binding.third != 0 || binding.fourth != 0 || binding.children != 0 ||
            !isLocal(binding.symbol) || b != null &&
            (b.written_symbols.at(binding.symbol) != 0 || b.scalar_roots.at(binding.symbol) != 0)) return false;
        Node assertion = get_node(binding.left, c);
        if (assertion.kind != NodeKind.Assert || assertion.left == 0 || assertion.type != binding.type ||
            assertion.right != 0 || assertion.third != 0 || assertion.fourth != 0 || assertion.children != 0) return false;
        int constructionEntry = assertion.left;
        Node construction = get_node(constructionEntry, c);
        if (construction.kind != NodeKind.Construct || construction.left == 0 || construction.type == 0 ||
            get_type(construction.type, c).kind != TypeKind.Any) return false;
        var shape = get_type(binding.type, c);
        if (shape.kind != TypeKind.Shape || shape.name != 0 || shape.element != 0 || shape.fields == 0 ||
            b != null && b.spread_types.at(binding.type) != 0) return false;
        var members = new List<int>();
        for (int member = shape.fields; member != 0; member = get_field(member, c).next) {
            Field f = get_field(member, c);
            if (f.optional || get_type(f.type, c).kind != TypeKind.Number || members.Count == 8) return false;
            members.Add(member);
        }
        Node reference = get_node(construction.left, c);
        if (reference.kind != NodeKind.Name || reference.symbol == 0 || !isLocal(reference.symbol) ||
            b != null && b.written_symbols.at(reference.symbol) != 0) return false;
        int owner = scalar_owner(entry, parents, c), block = parents.at(entry);
        if (owner == 0 || get_node(owner, c).left != block || get_node(block, c).kind != NodeKind.Block) return false;
        int definition = 0;
        for (int statement = get_node(block, c).children; statement != 0 && statement != entry; statement = get_node(statement, c).next) {
            Node n = get_node(statement, c);
            if (n.kind == NodeKind.Variable && n.symbol == reference.symbol) definition = statement;
        }
        if (definition == 0) return false;
        Node declaration = get_node(definition, c);
        if (declaration.left == 0) return false;
        Node value = get_node(declaration.left, c);
        if (value.kind != NodeKind.FunctionValue) return false;
        int functionEntry = scalar_field_function(declaration.left, c);
        if (functionEntry == 0) return false;
        Node function = get_node(functionEntry, c);
        if (function.third == 0 || function.left == 0) return false;
        Node prototype = get_node(function.third, c);
        // Ordinary functions have lazy prototype metadata. Arrows have none.
        if (function.third == 0 || prototype.kind != NodeKind.Undefined || prototype.left != 0 ||
            prototype.right != 0 || prototype.third != 0 || prototype.fourth != 0 || prototype.children != 0 ||
            function.fourth == 0 || function.children != function.fourth) return false;
        // A typed receiver can require a separate checked conversion. Ordinary
        // this:any constructors have no such assertion to erase with the object.
        if (get_type(get_node(function.fourth, c).type, c).kind != TypeKind.Any) return false;
        if (b == null && (get_node(function.fourth, c).constant || get_node(function.fourth, c).name != 0)) return false;
        var parameterNames = new HashSet<int>();
        for (int parameter = get_node(function.fourth, c).next; parameter != 0; parameter = get_node(parameter, c).next) {
            Node p = get_node(parameter, c);
            if (get_type(p.type, c).kind != TypeKind.Number) return false;
            parameterNames.Add(p.symbol);
        }
        var written = new HashSet<int>();
        Node constructorBody = get_node(function.left, c);
        if (constructorBody.kind != NodeKind.Block) return false;
        for (int statement = constructorBody.children; statement != 0; statement = get_node(statement, c).next) {
            Node expression = get_node(statement, c);
            if (expression.kind != NodeKind.Expression || expression.left == 0) return false;
            Node assignment = get_node(expression.left, c);
            if (assignment.kind != NodeKind.Assign || assignment.left == 0 || !is_text(get_token(assignment.token, c).text, text_assign, c)) return false;
            Node property = get_node(assignment.left, c);
            if (property.kind != NodeKind.Property || property.right != 0 || property.third != 0 || property.fourth != 0 || property.children != 0) return false;
            int member = field(binding.type, property.name, c), remaining = 32;
            if (member == 0 || !scalar_numeric_expression(assignment.right,
                item => get_node(item, c).kind == NodeKind.Name && parameterNames.Contains(get_node(item, c).symbol), c, ref remaining)) return false;
            written.Add(member);
        }
        if (!written.SetEquals(members)) return false;
        bool NumericInput(int item) {
            Node n = get_node(item, c);
            return n.kind == NodeKind.Name && n.symbol != 0 && n.symbol != binding.symbol && n.symbol != reference.symbol &&
                isLocal(n.symbol) && scalar_owner(item, parents, c) == owner;
        }
        for (int argument = construction.children; argument != 0; argument = get_node(argument, c).next) {
            int remaining = 32;
            if (!scalar_numeric_expression(argument, NumericInput, c, ref remaining)) return false;
        }
        Node tail = get_node(binding.next, c);
        if (tail.kind != NodeKind.Expression || tail.next != 0 || tail.left == 0) return false;
        Node addition = get_node(tail.left, c);
        if (addition.kind != NodeKind.Assign || addition.left == 0 || !is_text(get_token(addition.token, c).text, text_add_assign, c)) return false;
        Node total = get_node(addition.left, c);
        if (total.kind != NodeKind.Name || total.symbol == 0 || total.symbol == binding.symbol || total.symbol == counter ||
            get_type(total.type, c).kind != TypeKind.Number || !isLocal(total.symbol)) return false;
        var reads = new HashSet<int>();
        var readMembers = new Dictionary<int, int>();
        bool FieldRead(int item) {
            Node n = get_node(item, c);
            if (n.kind == NodeKind.Name) return n.symbol == counter;
            if (n.kind != NodeKind.Property || n.right != 0 || n.third != 0 || n.fourth != 0 || n.children != 0 || n.left == 0) return false;
            Node receiver = get_node(n.left, c);
            int member = field(binding.type, n.name, c);
            if (receiver.kind != NodeKind.Name || receiver.symbol != binding.symbol || member == 0) return false;
            readMembers[item] = member;
            reads.Add(n.left); return true;
        }
        int budget = 64;
        if (!scalar_numeric_expression(addition.right, FieldRead, c, ref budget) || reads.Count == 0) return false;
        for (int i = 1; i <= c.node_store.count(); i++) {
            Node n = get_node(i, c);
            if (n.kind is NodeKind.Variable or NodeKind.Binding &&
                (n.symbol == binding.symbol && i != first || n.symbol == reference.symbol && i != definition)) return false;
            if (n.kind != NodeKind.Name) continue;
            if (is_text(n.name, "eval", c)) return false;
            if (n.symbol == binding.symbol && !reads.Contains(i) || n.symbol == reference.symbol && i != construction.left) return false;
        }
        // Actual assignments/parameters prove the projection; the assertion alone
        // supplies no evidence. Reuse their conversion and ordering rules.
        var names = members.Select(member => get_field(member, c).name).ToList();
        ScalarConstructorPlan constructor = null;
        if (b != null) {
            if (!scalar_constructor(constructionEntry, declaration.left, names, members.Count, c, b, targetShape: binding.type)) return false;
        } else if (!TryPlanScalarConstructor(constructionEntry, declaration.left, names, members.Count, c, null,
            false, binding.type, out constructor) || constructor == null) return false;
        plan = new(first, constructionEntry, binding.next, total.symbol, members, readMembers, constructor);
        return true;
    }
}
