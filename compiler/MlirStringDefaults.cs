using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> StringDefaultParameters = [];

    static bool StringDefault(Node parameter, Compiler c) =>
        parameter.kind == NodeKind.Variable && parameter.left != 0 &&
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
    // compatibility ABI. Closed calls and read-only bindings can use strings.
    internal void SelectStringDefaults(Compiler c, Node function, IReadOnlyList<int> calls, ILookup<int, int> names)
    {
        if (calls.Count == 0) return;
        Node N(int id) => get_node(id, c);
        var options = new List<Node>();
        for (int parameter = function.children; parameter != 0; parameter = N(parameter).next)
            options.Add(N(parameter));
        if (!options.Any(parameter => StringDefault(parameter, c))) return;

        var compatible = options.Select(parameter => StringDefault(parameter, c) &&
            names[parameter.symbol].All(read => MlirPlainClasses.ReadOnlyUse(read, c, Parents))).ToArray();
        foreach (int call in calls)
        {
            int position = 0;
            for (int arg = N(call).children; arg != 0; arg = N(arg).next, position++)
            {
                var argument = N(arg);
                if (argument.kind == NodeKind.Spread) return;
                if (position < options.Count && argument.kind != NodeKind.Undefined &&
                    get_type(argument.type, c).kind != TypeKind.String) compatible[position] = false;
            }
        }
        for (int position = 0; position < options.Count; position++)
            if (compatible[position]) StringDefaultParameters.Add(options[position].symbol);
    }
}
