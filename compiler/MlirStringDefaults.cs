using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> StringDefaultParameters = [];
    internal readonly HashSet<int> StringFallbackParameters = [];

    void PlanStringFallbacks(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        if (!Declarations.Values.Any(binding => binding.IsParameter && CandidateType(binding.Source))) return;
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var calls = MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming)
            .Concat(LocalArrowFunctions.Values.Select(arrow => arrow.Sites));
        foreach (var group in calls)
        {
            int position = 0;
            for (int id = group.Function.children; id != 0; id = N(id).next, position++)
            {
                var parameter = N(id);
                int symbol = parameter.symbol;
                if (!CandidateType(parameter) || Captured.Contains(symbol) || OmittedParameters.Contains(symbol) ||
                    TypedArrayBindings.ContainsKey(symbol) || TypedCallbackBindings.ContainsKey(symbol) ||
                    PlainClasses.LocalInstances.ContainsKey(symbol) || StringOrRegExpParameters.Contains(symbol) ||
                    RegExpBindings.Contains(symbol) || !names.Contains(symbol) || !names[symbol].All(IsFallbackRead)) continue;
                if (group.Arguments.All(arguments => StringOrFalsy(arguments[position])))
                    StringFallbackParameters.Add(symbol);
            }
        }

        bool IsFallbackRead(int read)
        {
            int parent = Parents.at(read);
            return incoming[read] == 1 && parent != 0 && incoming[parent] == 1 &&
                N(parent) is { kind: NodeKind.Binary, right: not 0, third: 0, fourth: 0, children: 0 } use &&
                use.left == read && is_text(get_token(use.token, c).text, "||", c);
        }

        bool StringOrFalsy(int id)
            => IsStringFallbackDefault(id, c) || N(id).type != 0 && get_type(N(id).type, c).kind == TypeKind.String;

        bool CandidateType(Node parameter) => parameter.type != 0 && OrdinaryForwardingParameter(parameter) &&
            get_type(parameter.type, c).kind is TypeKind.String or TypeKind.Any;
    }

    internal static bool IsStringFallbackDefault(int id, Compiler c)
    {
        if (id == 0) return true;
        var node = get_node(id, c);
        if (node.right != 0 || node.third != 0 || node.fourth != 0 || node.children != 0) return false;
        if (node.kind == NodeKind.Undefined) return true;
        if (node.kind == NodeKind.Unary && node.left != 0 && is_text(get_token(node.token, c).text, "-", c))
        {
            var operand = get_node(node.left, c);
            return operand is { kind: NodeKind.Number, left: 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                number(get_token(operand.token, c).text, c) == 0;
        }
        if (node.left != 0) return false;
        return node.kind == NodeKind.Null ||
            node.kind == NodeKind.Boolean && is_text(get_token(node.token, c).text, "false", c) ||
            node.kind == NodeKind.Number && number(get_token(node.token, c).text, c) == 0;
    }

    internal static bool StringDefault(Node parameter, Compiler c) =>
        parameter.kind == NodeKind.Variable && parameter.left != 0 && parameter.type != 0 &&
        get_type(parameter.type, c).kind == TypeKind.Any &&
        get_type(get_node(parameter.left, c).type, c).kind == TypeKind.String &&
        OrdinaryForwardingParameter(parameter with { left = 0 });

    void PlanStringDefaults(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        bool HasDefault(Node function)
        {
            for (int id = function.children; id != 0; id = N(id).next)
                if (StringDefault(N(id), c)) return true;
            return false;
        }
        var roots = RootFunctions.Values.Where(function => function.right == 0 && function.fourth == 0 &&
            !Captured.Contains(function.symbol) && HasDefault(function)).ToArray();
        if (roots.Length == 0) return;

        var nodes = Enumerable.Range(1, c.node_store.count());
        var names = nodes.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var values = nodes.Where(id => N(id).kind == NodeKind.FunctionValue).Select(id => N(id).symbol).ToHashSet();
        var declarations = Declarations.Values.Select(binding => binding.Storage.symbol).ToHashSet();
        foreach (var function in roots)
        {
            if (values.Contains(function.symbol) || declarations.Contains(function.symbol)) continue;
            var calls = new List<int>();
            foreach (int id in names[function.symbol])
            {
                int parent = Parents.at(id);
                if (parent == 0 || N(parent) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call || call.left != id)
                {
                    calls.Clear();
                    break;
                }
                calls.Add(parent);
            }
            SelectStringDefaults(c, function, calls, names);
        }
    }

    // The front end keeps default string parameters open to all values for the
    // compatibility ABI. Closed calls can use strings after each write is audited.
    internal bool SelectStringDefaults(Compiler c, Node function, IReadOnlyList<int> calls,
        ILookup<int, int> names, int[] classIncoming = null)
    {
        if (calls.Count == 0) return false;
        Node N(int id) => get_node(id, c);
        var options = new List<Node>();
        for (int parameter = function.children; parameter != 0; parameter = N(parameter).next)
            options.Add(N(parameter));
        if (!options.Any(parameter => StringDefault(parameter, c))) return false;

        var compatible = options.Select(parameter => StringDefault(parameter, c) &&
            (classIncoming == null || !Captured.Contains(parameter.symbol)) && names[parameter.symbol].All(Use)).ToArray();
        foreach (int call in calls)
        {
            int position = 0;
            for (int arg = N(call).children; arg != 0; arg = N(arg).next, position++)
            {
                var argument = N(arg);
                if (argument.kind == NodeKind.Spread) return false;
                if (position < options.Count && argument.kind != NodeKind.Undefined &&
                    !StringValue(argument)) compatible[position] = false;
            }
        }
        for (int position = 0; position < options.Count; position++)
            if (compatible[position]) StringDefaultParameters.Add(options[position].symbol);
        return compatible.Any(value => value);

        bool StringValue(Node node) => node.type != 0 && get_type(node.type, c).kind == TypeKind.String &&
            (classIncoming == null || node.kind is not (NodeKind.Assert or NodeKind.Null));

        bool Use(int id)
        {
            if (classIncoming != null && classIncoming[id] != 1) return false;
            if (MlirPlainClasses.ReadOnlyUse(id, c, Parents)) return true;
            if (classIncoming == null) return false;
            int parent = Parents.at(id);
            var write = N(parent);
            return classIncoming[parent] == 1 && PlainAssignment(write, c) && write.left == id &&
                StringValue(N(write.right));
        }
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value StringFallbackArgument(int id)
        {
            if (id == 0 || N(id).kind == NodeKind.Undefined) return StringOperand(id);
            // All reads test truthiness before selecting the fallback.
            if (MlirCapturePlan.IsStringFallbackDefault(id, C)) return StringOperand(0);
            var value = Expression(id);
            if (value.Type != "!tsnet.string" && !value.Missing && value.Addition == null)
                throw RejectTyped(N(id), "The string fallback argument has an observable non-string value");
            return Convert(value, "!tsnet.string", N(id));
        }
    }
}
