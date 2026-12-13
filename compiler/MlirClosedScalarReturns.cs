using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, string> ClosedScalarReturns = [];
    internal readonly HashSet<int> PrimitiveReturnCalls = [];
    internal readonly HashSet<int> FalseOrStringReturnCalls = [];
    internal readonly HashSet<int> FalseOrStringReturnFunctions = [];

    void PlanClosedScalarReturns(Compiler c)
    {
        if (!RootFunctions.Values.Any(function => get_type(function.type, c).kind == TypeKind.Any)) return;

        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(ReturnOwner);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var candidates = new List<(Node Function, int[] Calls, int[] Expressions)>();
        foreach (var (function, calls, _) in MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming,
            canOmit: MlirPlainClasses.OrdinaryDefaultParameter, supportsDefault: MlirPlainClasses.OrdinaryDefaultParameter))
        {
            if (!RootFunctions.ContainsKey(function.symbol) || get_type(function.type, c).kind != TypeKind.Any ||
                ClosedScalarReturns.ContainsKey(function.symbol)) continue;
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
            else if (expressions.All(id => incoming[id] == 1))
                candidates.Add((function, calls, expressions));
        }

        var callKinds = new Dictionary<int, PrimitiveResultKinds>();
        bool changed;
        do
        {
            changed = false;
            foreach (var (function, calls, expressions) in candidates)
            {
                if (ClosedScalarReturns.ContainsKey(function.symbol)) continue;
                var kinds = PrimitiveResultKinds.None;
                foreach (int expression in expressions)
                    kinds |= ResultKinds(expression);
                if (kinds.HasFlag(PrimitiveResultKinds.Other) || !HasMixedKinds(kinds)) continue;
                ClosedScalarReturns.Add(function.symbol, PrimitiveValueStorage);
                bool falseOrString = kinds == (PrimitiveResultKinds.String | PrimitiveResultKinds.False);
                if (falseOrString) FalseOrStringReturnFunctions.Add(function.symbol);
                foreach (int call in calls)
                {
                    callKinds.Add(call, kinds);
                    PrimitiveReturnCalls.Add(call);
                    if (falseOrString) FalseOrStringReturnCalls.Add(call);
                }
                changed = true;
            }
        } while (changed);

        PrimitiveResultKinds ResultKinds(int id)
        {
            if (callKinds.TryGetValue(id, out var forwarded)) return forwarded;
            var expression = N(id);
            return expression.kind switch
            {
                NodeKind.Undefined => PrimitiveResultKinds.Undefined,
                NodeKind.Null => PrimitiveResultKinds.Null,
                NodeKind.Boolean when is_text(get_token(expression.token, c).text, "false", c) => PrimitiveResultKinds.False,
                _ when expression.type != 0 => get_type(expression.type, c).kind switch
                {
                    TypeKind.Number => PrimitiveResultKinds.Number,
                    TypeKind.String => PrimitiveResultKinds.String,
                    TypeKind.Boolean => PrimitiveResultKinds.Boolean,
                    _ => PrimitiveResultKinds.Other
                },
                _ => PrimitiveResultKinds.Other
            };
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

    [Flags]
    enum PrimitiveResultKinds
    {
        None = 0, Number = 1, String = 2, Boolean = 4, False = 8, Undefined = 16, Null = 32, Other = 64
    }

    static bool HasMixedKinds(PrimitiveResultKinds kinds)
    {
        if (kinds.HasFlag(PrimitiveResultKinds.False))
            kinds = (kinds & ~PrimitiveResultKinds.False) | PrimitiveResultKinds.Boolean;
        int bits = (int)kinds;
        return (bits & (bits - 1)) != 0;
    }
}
