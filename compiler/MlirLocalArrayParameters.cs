using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> LocalArrayDefaults = [];

    static bool SupportsLocalDefault(int id, Node parameter, Compiler c) =>
        parameter.left != 0 && parameter.type != 0 && parameter.constant &&
        OrdinaryForwardingParameter(parameter with { left = 0 }) &&
        ((get_type(parameter.type, c).kind, get_node(parameter.left, c).kind) is
            (TypeKind.Number, NodeKind.Number) or (TypeKind.Boolean, NodeKind.Boolean) ||
            c.ScalarArrayParameterHints.TryGetValue(id, out var element) &&
            ScalarArrayLiteral(parameter.left, element, c, constantItems: true));

    static bool ScalarArrayLiteral(int id, TypeKind element, Compiler c, bool constantItems = false)
    {
        if (get_node(id, c) is not { kind: NodeKind.Array } literal) return false;
        foreach (int item in MlirPlainClasses.CallbackNodes(c, literal.children))
        {
            var value = get_node(item, c);
            if (constantItems && value.kind is not (NodeKind.Number or NodeKind.String) &&
                value is not { kind: NodeKind.Undefined, left: 0 }) return false;
            if (value.kind != NodeKind.Undefined &&
                (value.kind == NodeKind.Spread || value.type == 0 || get_type(value.type, c).kind != element))
                return false;
        }
        return true;
    }

    void PlanLocalArrayParameters(Compiler c)
    {
        if (LocalArrowFunctions.Count == 0) return;
        TypeKind Element(int id)
        {
            if (c.ScalarArrayParameterHints.TryGetValue(id, out var hint)) return hint;
            return ScalarArrayElement(N(id), c);
        }

        var candidates = LocalArrowFunctions.Values.SelectMany(arrow =>
            MlirPlainClasses.CallbackNodes(c, arrow.Sites.Function.children)
                .Select((id, position) => (Id: id, Element: Element(id), Position: position, arrow.Sites.Arguments)))
            .Where(candidate => candidate.Element is TypeKind.Number or TypeKind.String).ToArray();
        if (candidates.Length == 0) return;
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var plans = new List<(int Symbol, string Storage, TypeKind Element, HashSet<int> Literals, bool HasDefault)>();
        foreach (var (id, element, position, arguments) in candidates)
        {
            var parameter = N(id);
            int symbol = parameter.symbol;
            string storage = element == TypeKind.Number ? NumericArrayStorage : StringArrayStorage;
            if (Captured.Contains(symbol) || TypedArrayBindings.ContainsKey(symbol) ||
                PlainClasses.LocalInstances.ContainsKey(symbol) || PlainClasses.Lists.ContainsKey(symbol) ||
                LocalArrowCells.ContainsKey(symbol) ||
                !names[symbol].All(read => incoming[read] == 1 &&
                    MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true))) continue;
            var literals = new HashSet<int>();
            bool hasDefault = parameter.left != 0;
            if (hasDefault && (!SupportsLocalDefault(id, parameter, c) || !IncludeLiteral(parameter.left)) ||
                !arguments.All(site => IncludeArgument(site[position]))) continue;
            plans.Add((symbol, storage, element, literals, hasDefault));

            bool IncludeArgument(int actual)
            {
                if (IsMissingOwnedArrayArgument(actual, c)) return hasDefault;
                if (N(actual) is { kind: NodeKind.Name } name)
                    return TypedArrayBindings.GetValueOrDefault(name.symbol) == storage &&
                        !NullableStringRowBindings.Contains(name.symbol);
                return IncludeLiteral(actual);
            }

            bool IncludeLiteral(int literal)
            {
                if (incoming[literal] != 1 || !ScalarArrayLiteral(literal, element, c) ||
                    PlainClasses.ListLiterals.ContainsKey(literal) || PlainClasses.TupleLiterals.ContainsKey(literal) ||
                    PlainClasses.RecordLiterals.ContainsKey(literal) ||
                    (element == TypeKind.Number ? StringArrayLiterals : NumericArrayLiterals).Contains(literal))
                    return false;
                literals.Add(literal);
                return true;
            }
        }
        foreach (var (symbol, storage, element, literals, hasDefault) in plans)
        {
            TypedArrayBindings.Add(symbol, storage);
            (element == TypeKind.Number ? NumericArrayLiterals : StringArrayLiterals).UnionWith(literals);
            if (hasDefault) LocalArrayDefaults.Add(symbol);
        }

        Node N(int id) => get_node(id, c);
    }

    static TypeKind ScalarArrayElement(Node node, Compiler c)
    {
        if (node.type == 0) return TypeKind.Any;
        var type = get_type(node.type, c);
        return type is { kind: TypeKind.Array, element: not 0 } ? get_type(type.element, c).kind : TypeKind.Any;
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value LocalArrayDefaultIsMissing(Value argument) =>
            Call(argument.Type == NumericArrayStorage ? "__tsnet_numeric_array_is_missing" : "__tsnet_string_array_is_missing",
                "i1", argument);

        Value MissingLocalArrayArgument(Node parameter)
        {
            string storage = owner.StorageType(parameter);
            return Call(storage == NumericArrayStorage ? "__tsnet_missing_numeric_array" : "__tsnet_missing_string_array", storage);
        }
    }
}
