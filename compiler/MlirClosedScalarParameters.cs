using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, string> ClosedScalarParameters = [];

    void PlanClosedScalarParameters(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        bool Candidate(Node parameter) => parameter.type != 0 && !parameter.constant &&
            get_type(parameter.type, c).kind == TypeKind.Any && OrdinaryForwardingParameter(parameter) &&
            !Captured.Contains(parameter.symbol);
        if (!Declarations.Values.Any(binding => binding.IsParameter && Candidate(binding.Source))) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functions = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        foreach (var (function, _, arguments) in MlirPlainClasses.FindRootCallSites(c, this, names, functions, incoming))
        {
            if (arguments.Length == 0) continue;
            int position = 0;
            for (int id = function.children; id != 0; id = N(id).next, position++)
            {
                var parameter = N(id);
                int symbol = parameter.symbol;
                if (!Candidate(parameter) || declarations[symbol].Count() != 1 ||
                    !names[symbol].All(read => incoming[read] == 1 && MlirPlainClasses.ReadOnlyUse(read, c, Parents)))
                    continue;
                string storage = ScalarArgument(arguments[0][position]);
                if (storage != null && arguments.All(site => ScalarArgument(site[position]) == storage))
                    ClosedScalarParameters.TryAdd(symbol, storage);
            }
        }

        string ScalarArgument(int id)
        {
            if (id == 0 || incoming[id] != 1 || N(id).type == 0) return null;
            return get_type(N(id).type, c).kind switch
            {
                TypeKind.Boolean => "i1",
                TypeKind.Number => "f64",
                _ => null,
            };
        }
    }
}
