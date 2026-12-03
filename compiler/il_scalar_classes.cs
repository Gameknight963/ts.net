namespace Tsnet.Compiler;

using static Tsnet.Compiler.CompilerFunctions;

internal sealed partial class IlBackend
{
    internal readonly Dictionary<int, List<(int Name, int Value)>> scalar_class_initializers = [];
    internal readonly Dictionary<int, List<(int Argument, int Type, int Symbol)>> scalar_constructor_arguments = [];
    internal readonly Dictionary<int, List<(int Name, int Value)>> scalar_constructor_assignments = [];
    internal readonly Dictionary<int, Dictionary<int, int>> scalar_constructor_defaults = [];
    internal readonly Dictionary<int, int> scalar_binding_constructions = [];
}

internal static partial class CompilerFunctions
{
    internal static bool scalar_class_literal(int entry, TypeKind kind, Compiler c)
    {
        Node value = get_node(entry, c);
        if (kind == TypeKind.Number && value.kind == NodeKind.Unary && value.left != 0 &&
            value.right == 0 && value.third == 0 && value.fourth == 0 && value.children == 0)
        {
            int operation = get_token(value.token, c).text;
            if (!is_text(operation, text_plus, c) && !is_text(operation, text_minus, c)) return false;
            value = get_node(value.left, c);
        }
        if (value.left != 0 || value.right != 0 || value.third != 0 || value.fourth != 0 || value.children != 0) return false;
        return kind == TypeKind.Number && value.kind == NodeKind.Number ||
            kind == TypeKind.String && value.kind == NodeKind.String || kind == TypeKind.Boolean && value.kind == NodeKind.Boolean;
    }

    internal static int scalar_field_function(int value, Compiler c)
    {
        if (value == 0) return 0;
        Node reference = get_node(value, c);
        if (reference.kind != NodeKind.FunctionValue || reference.symbol == 0 || reference.left == 0 ||
            get_symbol(reference.symbol, c).function != reference.left) return 0;
        Node function = get_node(reference.left, c);
        return function.kind == NodeKind.Function && function.right == 0 && !function.internal_continuation ? reference.left : 0;
    }

    internal static int known_class_definition(int entry, Vector<int> definitions, Vector<int> declarations,
        Vector<int> parameters, Compiler c, IlBackend b, bool allowMembers = false)
        => KnownClassDefinition(entry, definitions, declarations, parameters, c,
            symbol => b.written_symbols.at(symbol) != 0, allowMembers);

    internal static int KnownClassDefinition(int entry, Vector<int> definitions, Vector<int> declarations,
        Vector<int> parameters, Compiler c, Func<int, bool> isWritten, bool allowMembers)
    {
        Node construction = get_node(entry, c);
        if (construction.kind != NodeKind.Construct || construction.left == 0 || construction.type == 0 ||
            get_type(construction.type, c).kind != TypeKind.Shape) return 0;
        Node reference = get_node(construction.left, c);
        if (reference.kind != NodeKind.Name || reference.symbol == 0 || parameters.at(reference.symbol) != 0 ||
            declarations.at(reference.symbol) != 1 || isWritten(reference.symbol)) return 0;
        int declaration = (int)definitions.at(reference.symbol);
        if (declaration == 0) return 0;
        Node definition = get_node(declaration, c);
        if (definition.kind != NodeKind.Variable || definition.left == 0) return 0;
        Node call = get_node(definition.left, c);
        if (call.kind != NodeKind.Call || call.children != 0 || call.left == 0) return 0;
        int factory = scalar_field_function(call.left, c);
        if (factory == 0 || get_node(factory, c).children != 0 || get_node(factory, c).left == 0) return 0;
        Node scope = get_node(get_node(factory, c).left, c);
        if (scope.kind != NodeKind.Block || scope.children == 0) return 0;
        Node binding = get_node(scope.children, c);
        if (binding.kind != NodeKind.Variable || binding.symbol == 0 || binding.left == 0 || binding.next == 0) return 0;
        Node initialize = get_node(binding.next, c);
        if (initialize.kind != NodeKind.ClassStatic || initialize.left == 0 || initialize.right == 0 || initialize.next == 0) return 0;
        Node result = get_node(initialize.next, c);
        if (binding.kind != NodeKind.Variable || binding.symbol == 0 || isWritten(binding.symbol) ||
            result.kind != NodeKind.Return || result.left == 0 || result.next != 0 ||
            get_node(initialize.left, c).kind != NodeKind.Name || get_node(initialize.left, c).symbol != binding.symbol ||
            get_node(result.left, c).kind != NodeKind.Name || get_node(result.left, c).symbol != binding.symbol) return 0;
        Node klass = get_node(binding.left, c);
        // Scalar replacement excludes members and static initialization. Direct
        // heap construction can retain them without changing their execution.
        if (klass.kind != NodeKind.ClassValue || klass.left == 0 || klass.fourth == 0 || klass.third != 0 || (!allowMembers && klass.children != 0) ||
            get_node(klass.fourth, c).type != construction.type) return 0;
        int statics = scalar_field_function(initialize.right, c);
        if (statics == 0 || get_node(statics, c).left == 0 || get_node(get_node(statics, c).left, c).kind != NodeKind.Block ||
            (!allowMembers && get_node(get_node(statics, c).left, c).children != 0)) return 0;
        return binding.left;
    }

    internal static List<(int Name, int Value)> scalar_class_fields(int entry, Vector<int> definitions,
        Vector<int> declarations, Vector<int> parameters, Compiler c, IlBackend b, bool recordPlan = true, bool heapConstruction = false)
    {
        int definition = known_class_definition(entry, definitions, declarations, parameters, c, b);
        if (definition == 0) return null;
        var values = ScalarClassInitializers(entry, definition, c, heapConstruction, out int count);
        if (values == null || !scalar_constructor(entry, get_node(definition, c).right,
            values.Select(value => value.Name).ToList(), count, c, b, recordPlan, heapConstruction)) return null;
        return values;
    }

    internal static List<(int Name, int Value)> ScalarClassInitializers(int entry, int definition,
        Compiler c, bool heapConstruction, out int count)
    {
        count = 0;
        Node construction = get_node(entry, c);
        Node klass = get_node(definition, c);
        int fields = scalar_field_function(klass.left, c);
        if (fields == 0) return null;
        Node function = get_node(fields, c);
        if (function.left == 0 || function.fourth == 0) return null;
        Node body = get_node(function.left, c);
        Node receiver = get_node(function.fourth, c);
        if (body.kind != NodeKind.Block || function.fourth == 0 || function.children != function.fourth || receiver.next != 0) return null;
        for (int member = get_type(construction.type, c).fields; member != 0; member = get_field(member, c).next)
        {
            Field field = get_field(member, c);
            if (field.optional || get_type(field.type, c).kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean) ||
                ++count > (heapConstruction ? 32 : 8)) return null;
        }
        if (count == 0) return null;
        var values = new List<(int Name, int Value)>();
        for (int statement = body.children; statement != 0; statement = get_node(statement, c).next)
        {
            Node field = get_node(statement, c);
            if (field.kind != NodeKind.ClassField || field.name == 0 || field.left == 0 || field.right == 0 || field.third != 0 || field.fourth != 0 ||
                get_node(field.left, c).kind != NodeKind.Name || get_node(field.left, c).symbol != receiver.symbol ||
                values.Any(previous => same(previous.Name, field.name, c))) return null;
            int member = CompilerFunctions.field(construction.type, field.name, c);
            if (member == 0) return null;
            Node value = get_node(field.right, c);
            TypeKind kind = get_type(get_field(member, c).type, c).kind;
            bool literal = scalar_class_literal(field.right, kind, c);
            // A void expression can run user code before producing undefined.
            bool emptyUndefined = value.kind == NodeKind.Undefined && !value.constant && value.left == 0 &&
                value.right == 0 && value.third == 0 && value.fourth == 0 && value.children == 0;
            if (!literal && !emptyUndefined) return null;
            values.Add((field.name, field.right));
        }
        return values;
    }

    internal sealed record ScalarConstructorPlan(List<(int Argument, int Type, int Symbol)> Arguments,
        Dictionary<int, int> Defaults, List<(int Name, int Value)> Assignments);

    internal static bool scalar_constructor(int entry, int constructor, List<int> owned, int count, Compiler c, IlBackend b, bool recordPlan = true, bool allowEmptyConstructor = false, int targetShape = 0)
    {
        if (!TryPlanScalarConstructor(entry, constructor, owned, count, c, b, allowEmptyConstructor, targetShape, out var proof))
            return false;
        if (recordPlan && proof != null) {
            b.scalar_constructor_arguments[entry] = proof.Arguments;
            if (proof.Defaults != null) b.scalar_constructor_defaults[entry] = proof.Defaults;
            b.scalar_constructor_assignments[entry] = proof.Assignments;
        }
        return true;
    }

    internal static bool TryPlanScalarConstructor(int entry, int constructor, List<int> owned, int count,
        Compiler c, IlBackend b, bool allowEmptyConstructor, int targetShape, out ScalarConstructorPlan proof)
    {
        proof = null;
        Node construction = get_node(entry, c);
        int shape = targetShape != 0 ? targetShape : construction.type;
        if (constructor == 0) return construction.children == 0 && owned.Count == count;
        int target = scalar_field_function(constructor, c);
        if (target == 0) return false;
        Node function = get_node(target, c);
        if (function.left == 0) return false;
        Node body = get_node(function.left, c);
        // The frontend omits an unused receiver, including for an empty
        // implicit constructor. Supplied arguments still require evaluation.
        if (allowEmptyConstructor && function.fourth == 0 && function.children == 0 &&
            body.kind == NodeKind.Block && body.children == 0 && construction.children == 0)
            return owned.Count == count;
        if (function.fourth == 0) return false;
        Node receiver = get_node(function.fourth, c);
        if (body.kind != NodeKind.Block || function.fourth == 0 || function.children != function.fourth ||
            receiver.kind != NodeKind.Variable || receiver.symbol == 0 || receiver.name != 0 || receiver.constant) return false;
        var arguments = new List<(int Argument, int Type, int Symbol)>();
        Dictionary<int, int> defaults = null;
        int parameter = receiver.next, argument = construction.children;
        while (parameter != 0)
        {
            Node p = get_node(parameter, c);
            bool supplied = argument != 0;
            int source = supplied ? argument : p.left;
            if (source == 0 || p.type == 0) return false;
            Node value = get_node(source, c);
            if (value.type == 0) return false;
            int storageType = p.left != 0 ? get_node(p.left, c).type : supplied ? p.type : value.type;
            TypeKind kind = get_type(storageType, c).kind;
            if (p.kind != NodeKind.Variable || p.symbol == 0 || (supplied && p.constant && p.left == 0) || p.right != 0 ||
                p.third != 0 || p.fourth != 0 || p.children != 0 ||
                kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean) ||
                value.kind == NodeKind.Spread || get_type(value.type, c).kind != kind) return false;
            // Literal defaults have no effects. Resolve supplied undefined values
            // after all arguments have run, before evaluating the field assignments.
            if (p.left != 0) {
                if (!scalar_class_literal(p.left, kind, c)) return false;
                (defaults ??= new())[p.symbol] = p.left;
            }
            if (!supplied && !scalar_class_literal(source, kind, c)) return false;
            if (arguments.Count == 8) return false;
            arguments.Add((source, storageType, p.symbol));
            parameter = p.next;
            if (supplied) argument = value.next;
        }
        if (argument != 0) return false;
        var assignments = new List<(int Name, int Value)>();
        for (int statement = body.children; statement != 0; statement = get_node(statement, c).next)
        {
            Node expression = get_node(statement, c);
            int name;
            int expressionValue;
            if (expression.kind == NodeKind.ClassField)
            {
                if (expression.name == 0 || expression.left == 0 || expression.right == 0 ||
                    expression.third != 0 || expression.fourth != 0) return false;
                Node owner = get_node(expression.left, c);
                if (owner.kind != NodeKind.Name || owner.symbol != receiver.symbol) return false;
                name = expression.name;
                expressionValue = expression.right;
                if (!owned.Any(previous => same(previous, name, c))) owned.Add(name);
            }
            else
            {
                if (expression.kind != NodeKind.Expression || expression.left == 0) return false;
                Node assign = get_node(expression.left, c);
                if (assign.kind != NodeKind.Assign || assign.left == 0 || assign.right == 0 ||
                    !is_text(get_token(assign.token, c).text, text_assign, c)) return false;
                Node property = get_node(assign.left, c);
                if (property.kind != NodeKind.Property || property.left == 0 || property.fourth != 0) return false;
                Node owner = get_node(property.left, c);
                if (owner.kind != NodeKind.ResolveThis || owner.left == 0 || get_node(owner.left, c).kind != NodeKind.Name ||
                    get_node(owner.left, c).symbol != receiver.symbol) return false;
                name = property.name;
                expressionValue = assign.right;
                // Assignments must not skip a possible inherited setter.
                if (!owned.Any(previous => same(previous, name, c))) return false;
            }
            int member = field(shape, name, c);
            if (member == 0) return false;
            int remaining = 32;
            if (!scalar_constructor_expression(expressionValue, get_type(get_field(member, c).type, c).kind,
                arguments, ref remaining, c, b)) return false;
            if (assignments.Count == 32) return false;
            assignments.Add((name, expressionValue));
        }
        if (owned.Count != count) return false;
        proof = new(arguments, defaults, assignments);
        return true;
    }

    static void il_scalar_constructor_default(int entry, int symbol, int type, Compiler c, IlBackend b)
    {
        if (!b.scalar_constructor_defaults.TryGetValue(entry, out var defaults) ||
            !defaults.TryGetValue(symbol, out int value)) return;
        int slot = b.local(b.type(type, c)), present = b.label(), done = b.label();
        b.emit(0xfe0e, slot); b.emit(0xfe0c, slot); b.missing(type, c); b.emit(0x39, present);
        il_as(value, type, c, b); b.emit(0x38, done);
        b.mark(present); b.emit(0xfe0c, slot); b.mark(done);
    }

    internal static void il_scalar_class_initialize(int entry, List<ScalarField> fields, Compiler c, IlBackend b)
    {
        Node value = get_node(entry, c);
        // Keep the constructor binding read, including TDZ checks, before arguments.
        il_boxed(value.left, c, b); b.op(0x26);
        var parameters = new Dictionary<int, (int Slot, int Type)>();
        if (b.scalar_constructor_arguments.TryGetValue(entry, out var arguments))
        {
            var evaluated = new List<(int Slot, int Type)>();
            // Evaluate all arguments before checking any constructor parameters.
            foreach (var argument in arguments)
            {
                int type = get_node(argument.Argument, c).type, slot = b.local(b.type(type, c));
                il_expression(argument.Argument, c, b); b.emit(0xfe0e, slot); evaluated.Add((slot, type));
            }
            for (int i = 0; i < arguments.Count; i++)
            {
                var parameter = arguments[i]; int slot = b.local(b.type(parameter.Type, c));
                b.emit(0xfe0c, evaluated[i].Slot); b.convert(evaluated[i].Type, parameter.Type, c);
                il_scalar_constructor_default(entry, parameter.Symbol, parameter.Type, c, b);
                b.emit(0xfe0e, slot);
                parameters[parameter.Symbol] = (slot, parameter.Type);
            }
        }
        foreach (var initializer in b.scalar_class_initializers[entry])
        {
            ScalarField storage = fields.First(field => same(field.name, initializer.Name, c));
            il_as(initializer.Value, storage.type, c, b); b.emit(0xfe0e, storage.slot);
        }
        if (b.scalar_constructor_assignments.TryGetValue(entry, out var assignments))
        {
            foreach (var assignment in assignments)
            {
                ScalarField storage = fields.First(field => same(field.name, assignment.Name, c));
                int assignedType = il_scalar_constructor_expression(assignment.Value, parameters, c, b);
                b.convert(assignedType, storage.type, c); b.emit(0xfe0e, storage.slot);
            }
        }
    }

    internal static bool il_scalar_class_property(int entry, Compiler c, IlBackend b)
    {
        Node property = get_node(entry, c);
        if (property.fourth != 0 || !b.scalar_class_initializers.ContainsKey(property.left)) return false;
        int member = field(get_node(property.left, c).type, property.name, c);
        if (member == 0) return false;
        var fields = new List<ScalarField>();
        for (int item = get_type(get_node(property.left, c).type, c).fields; item != 0; item = get_field(item, c).next)
        {
            Field field = get_field(item, c);
            fields.Add(new ScalarField {name = field.name, type = field.type, slot = b.local(b.type(field.type, c))});
        }
        il_scalar_class_initialize(property.left, fields, c, b);
        ScalarField result = fields.First(field => same(field.name, property.name, c));
        b.emit(0xfe0c, result.slot); b.convert(result.type, property.type, c);
        return true;
    }

    internal static bool scalar_initial_value(int entry, Vector<int> definitions, Vector<int> declarations,
        Vector<int> parameters, Compiler c, IlBackend b)
    {
        if (scalar_literal(entry, c)) return true;
        var fields = scalar_class_fields(entry, definitions, declarations, parameters, c, b);
        if (fields == null) return false;
        b.scalar_class_initializers[entry] = fields;
        return true;
    }
}
