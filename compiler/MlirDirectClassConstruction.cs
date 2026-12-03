using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed record DirectClassFields(int[] Values, List<int> Members, int Parameter, TypeKind ParameterKind);
    readonly Dictionary<int, DirectClassFields> directClassFields = [];

    void PlanDirectClassConstruction()
    {
        var fields = ClassFieldPlan.For(compiler);
        if (fields.Eligible.Count == 0) return;
        var definitions = zero_ids(compiler.symbol_store.count() + 1);
        var declarations = zero_ids(compiler.symbol_store.count() + 1);
        var parameters = zero_ids(compiler.symbol_store.count() + 1);
        var written = new HashSet<int>();
        for (int id = 1; id <= compiler.node_store.count(); id++) {
            var node = get_node(id, compiler);
            if (node.kind is NodeKind.Variable or NodeKind.Binding && node.symbol != 0) {
                definitions.at_mut(node.symbol) = id;
                declarations.at_mut(node.symbol)++;
            }
            if (node.kind == NodeKind.Function)
                for (int p = node.children; p != 0; p = get_node(p, compiler).next)
                    if (get_node(p, compiler).symbol != 0) parameters.at_mut(get_node(p, compiler).symbol) = 1;
            if (node.kind != NodeKind.Name || node.symbol == 0) continue;
            if (is_text(node.name, "eval", compiler)) return;
            for (int child = id, parent = captures.Parents.at(id); parent != 0; child = parent, parent = captures.Parents.at(parent)) {
                var context = get_node(parent, compiler);
                if (context.kind == NodeKind.Function) break;
                if (context.kind == NodeKind.Destructure ||
                    (context.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForIn or NodeKind.ForOf && child == context.left)) {
                    written.Add(node.symbol);
                    break;
                }
            }
        }

        for (int id = 1; id <= compiler.node_store.count(); id++) {
            var node = get_node(id, compiler);
            if (node.kind != NodeKind.Construct || !fields.Eligible.Contains(node.type) ||
                fields.Members[node.type] is not { Count: >= 1 and <= 4 } members) continue;
            var definition = KnownClassDefinition(id, definitions, declarations, parameters, compiler, written.Contains, false);
            if (definition == 0) continue;
            var klass = get_node(definition, compiler);
            int fieldFunction = scalar_field_function(klass.left, compiler);
            if (fieldFunction == 0) continue;
            var literals = fields.LiteralInitializers(get_node(fieldFunction, compiler).symbol, node.type, compiler);
            if (literals == null || literals.Any(value => get_node(value, compiler).kind == NodeKind.Undefined)) continue;
            var names = members.Select(member => get_field(member, compiler).name).ToList();
            if (!TryPlanScalarConstructor(id, klass.right, names, members.Count, compiler, null, true, 0, out var proof) ||
                proof is { Defaults: not null } || proof?.Arguments.Count > 1 || names.Count != members.Count) continue;
            int parameter = proof is { Arguments.Count: 1 } ? proof.Arguments[0].Symbol : 0;
            TypeKind parameterKind = parameter != 0 ? get_type(proof.Arguments[0].Type, compiler).kind : TypeKind.Void;
            var values = literals.ToArray();
            bool valid = true;
            foreach (var (name, value) in proof?.Assignments ?? []) {
                int slot = names.FindIndex(candidate => same(name, candidate, compiler));
                var expression = get_node(value, compiler);
                var kind = get_type(get_field(members[slot], compiler).type, compiler).kind;
                if (!scalar_class_literal(value, kind, compiler) &&
                    (parameter == 0 || expression.kind != NodeKind.Name || expression.symbol != parameter || kind != parameterKind)) {
                    valid = false;
                    break;
                }
                values[slot] = value;
            }
            if (valid) directClassFields.Add(id, new(values, members, parameter, parameterKind));
        }
    }

    sealed partial class Body
    {
        Value ConstructDirectClass(DirectClassFields construction, Value target, int arguments, Node node)
        {
            var argument = arguments == 0 ? default : Expression(arguments);
            Value Fallback() => arguments == 0 ? Call("__tsnet_construct0", "!tsnet.value", target)
                : argument.Type == "f64" ? Call("__tsnet_construct_number1", "!tsnet.value", target, Pack(argument))
                : Call("__tsnet_construct_argument", "!tsnet.value", target, Convert(argument, "!tsnet.value", N(arguments)));

            Value value = argument;
            Value present;
            switch (construction.ParameterKind) {
                case TypeKind.Void:
                    present = Boolean(true);
                    break;
                case TypeKind.Number when argument.Type == "f64" && argument.Addition == null:
                case TypeKind.Boolean when argument.Type == "i1":
                    present = Defined(argument);
                    break;
                case TypeKind.String:
                    value = Convert(argument, "!tsnet.value", N(arguments));
                    argument = value;
                    present = Call("__tsnet_class_string_argument", "i1", value);
                    break;
                default:
                    return Fallback();
            }
            var defaults = ClassFieldPlan.For(C).DeferredInitializers(node.type, C, owner.captures.Parents);
            bool hasDefaults = defaults.Any(field => field != 0);
            if (hasDefaults && !defaults.Zip(construction.Values).All(pair => pair.First == 0 || pair.First == pair.Second))
                return Fallback();

            return Merge(present, () => {
                var scalars = new Value[4];
                var references = new Value[4];
                int referenceMask = 0;
                for (int i = 0; i < construction.Members.Count; i++) {
                    if (defaults[i] != 0) continue;
                    int field = construction.Members[i];
                    int entry = construction.Values[i];
                    var source = N(entry);
                    var final = construction.Parameter != 0 && source.kind == NodeKind.Name ? value : Expression(entry);
                    if (get_type(get_field(field, C).type, C).kind == TypeKind.Number) scalars[i] = final with { Defined = null };
                    else {
                        referenceMask |= 1 << i;
                        references[i] = Convert(final, "!tsnet.value", source);
                    }
                }
                var zero = Constant(0);
                var unused = Undefined();
                for (int i = 0; i < 4; i++) {
                    if (scalars[i].Type == null) scalars[i] = zero;
                    if (references[i].Type == null) references[i] = unused;
                }
                var result = hasDefaults
                    ? Call("__tsnet_construct_with_defaults", "!tsnet.value",
                        [target, .. scalars, .. references, .. ClassLayoutOperands(node.type, includeDefaults: true, out _)])
                    : Call("__tsnet_construct_scalar_fields", "!tsnet.value",
                        [target, Integer(construction.Members.Count), Integer(referenceMask), .. scalars, .. references]);
                var success = Not(Call("__tsnet_is_undefined", "i1", result));
                return Merge(success, () => result, Fallback, node);
            }, Fallback, node);
        }
    }
}
