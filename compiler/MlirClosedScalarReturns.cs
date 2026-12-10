using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, string> ClosedScalarReturns = [];

    void PlanClosedScalarReturns(Compiler c)
    {
        if (!RootFunctions.Values.Any(function => get_type(function.type, c).kind == TypeKind.Any)) return;

        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(ReturnOwner);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        foreach (var (function, calls, _) in MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming,
            canOmit: MlirPlainClasses.OrdinaryDefaultParameter, supportsDefault: MlirPlainClasses.OrdinaryDefaultParameter))
        {
            if (!RootFunctions.ContainsKey(function.symbol) || get_type(function.type, c).kind != TypeKind.Any) continue;
            if (calls.All(IsStatementCall) && !PlainClasses.ErasedFunctions.Contains(function.symbol) &&
                HasOnlyBareReturns(function.left, c))
            {
                PlainClasses.VoidFunctions.Add(function.symbol);
                continue;
            }
            var expressions = MlirPlainClasses.RecordReturnExpressions(function, c, this, returns, incoming);
            if (expressions.Length == 0) continue;
            NodeKind kind = N(expressions[0]).kind;
            string storage = kind switch {
                NodeKind.Number => "f64",
                NodeKind.Boolean => "i1",
                NodeKind.String => "!tsnet.string",
                _ => null
            };
            if (storage != null && expressions.All(id => incoming[id] == 1 && N(id) is
                { left: 0, right: 0, third: 0, fourth: 0, children: 0 } literal && literal.kind == kind))
                ClosedScalarReturns.Add(function.symbol, storage);
        }

        bool IsStatementCall(int id)
        {
            int parent = Parents.at(id);
            return incoming[id] == 1 && incoming[parent] == 1 &&
                N(parent) is { kind: NodeKind.Expression } statement && statement.left == id;
        }

        int ReturnOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }
    }
}
