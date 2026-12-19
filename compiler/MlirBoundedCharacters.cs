using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> BoundedCharCodeCalls = [];

    void PlanBoundedCharCodeReads(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        bool Name(int id, int symbol) => N(id) is { kind: NodeKind.Name } name && name.symbol == symbol;
        bool OrdinaryProperty(int id, string name, int receiver) =>
            N(id) is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } property &&
            Name(property.left, receiver) && is_text(property.name, name, c);
        int Owner(int id)
        {
            for (; id != 0; id = Parent(id))
                if (N(id).kind == NodeKind.Function) return id;
            return 0;
        }
        bool Inside(int id, int ancestor)
        {
            for (; id != 0; id = Parent(id))
                if (id == ancestor) return true;
            return false;
        }

        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;

        bool StableString(int symbol, int loop)
        {
            if (!Bindings.TryGetValue(symbol, out var binding) || Captured.Contains(symbol) ||
                LocalArrowCells.ContainsKey(symbol) || declarations[symbol].Count() != 1 ||
                Owner(declarations[symbol].Single().Key) != Owner(loop)) return false;
            return names[symbol].All(id => incoming[id] == 1 &&
                MlirPlainClasses.ReadOnlyUse(id, c, Parents, stopAtOuterProperty: true));
        }

        bool StringLengthBound(int id, int text, int loop)
        {
            if (OrdinaryProperty(id, "length", text)) return true;
            if (N(id) is not { kind: NodeKind.Name, symbol: not 0 } bound ||
                !Bindings.TryGetValue(bound.symbol, out var binding) || binding.IsVar || binding.IsParameter ||
                !binding.Source.constant || binding.Source.left == 0 || Captured.Contains(bound.symbol) ||
                declarations[bound.symbol].Count() != 1 ||
                !OrdinaryProperty(binding.Source.left, "length", text)) return false;
            var declaration = declarations[bound.symbol].Single();
            return Owner(declaration.Key) == Owner(loop) &&
                BindingPrecedes(declaration.Key, loop, incoming, c);
        }

        bool StableCounter(int counter, int loop, int body)
        {
            if (!Bindings.TryGetValue(counter, out var binding) || binding.IsVar || binding.IsParameter ||
                Captured.Contains(counter) || LocalArrowCells.ContainsKey(counter) ||
                declarations[counter].Count() != 1 ||
                Owner(declarations[counter].Single().Key) != Owner(loop)) return false;
            return names[counter].Where(id => Inside(id, body)).All(id => incoming[id] == 1 &&
                MlirPlainClasses.ReadOnlyUse(id, c, Parents));
        }

        bool InitializedTo(int id, int counter, Func<int, bool> value)
        {
            var statement = N(id);
            if (statement.kind == NodeKind.Variable && statement.symbol == counter)
                return statement.left != 0 && value(statement.left);
            if (statement.kind == NodeKind.Expression && statement.left != 0)
            {
                var assignment = N(statement.left);
                return assignment.kind == NodeKind.Assign && is_text(get_token(assignment.token, c).text, "=", c) &&
                    Name(assignment.left, counter) && assignment.right != 0 && value(assignment.right);
            }
            return false;
        }

        bool Zero(int id) => N(id).kind == NodeKind.Number &&
            number(get_token(N(id).token, c).text, c) == 0;

        bool Forward(int loopId, int text, int counter)
        {
            var loop = N(loopId);
            if (loop.kind != NodeKind.For || loop.left == 0 || loop.right == 0 || loop.third == 0 ||
                loop.fourth == 0 || incoming[loopId] != 1 ||
                !InitializedTo(loop.left, counter, Zero) || !StableCounter(counter, loopId, loop.fourth)) return false;
            var condition = N(loop.right);
            if (condition.kind != NodeKind.Binary || !is_text(get_token(condition.token, c).text, "<", c) ||
                !Name(condition.left, counter) || !StringLengthBound(condition.right, text, loopId)) return false;
            var step = N(loop.third);
            return step.kind == NodeKind.Update && is_text(get_token(step.token, c).text, "++", c) &&
                Name(step.left, counter) && StableString(text, loopId);
        }

        bool Backward(int loopId, int text, int counter)
        {
            var loop = N(loopId);
            if (loop.kind != NodeKind.While || loop.left == 0 || loop.right == 0 || incoming[loopId] != 1 ||
                !StableCounter(counter, loopId, loop.right)) return false;
            var condition = N(loop.left);
            if (condition.kind != NodeKind.Update || condition.constant ||
                !is_text(get_token(condition.token, c).text, "--", c) || !Name(condition.left, counter)) return false;
            int block = Parent(loopId);
            if (N(block).kind != NodeKind.Block || incoming[block] != 1) return false;
            var earlier = new List<int>();
            int statement = N(block).children;
            for (; statement != 0 && statement != loopId; statement = N(statement).next)
                earlier.Add(statement);
            if (statement != loopId) return false;
            for (int position = earlier.Count - 1; position >= 0; position--)
            {
                statement = earlier[position];
                if (incoming[statement] != 1) return false;
                if (InitializedTo(statement, counter, bound => StringLengthBound(bound, text, statement)))
                    return StableString(text, loopId);
                if (N(statement).kind == NodeKind.Variable && N(statement).symbol == counter ||
                    names[counter].Any(id => Inside(id, statement) &&
                        !MlirPlainClasses.ReadOnlyUse(id, c, Parents))) return false;
            }
            return false;
        }

        foreach (int id in ids)
        {
            var call = N(id);
            if (call is not { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0 } ||
                N(call.left) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } method ||
                !is_text(method.name, "charCodeAt", c) ||
                N(method.left) is not { kind: NodeKind.Name, symbol: not 0, type: not 0 } receiver ||
                get_type(receiver.type, c).kind != TypeKind.String ||
                call.children == 0 || N(call.children) is not { kind: NodeKind.Name, symbol: not 0, next: 0 } index ||
                index.type == 0 || get_type(index.type, c).kind != TypeKind.Number ||
                incoming[id] != 1) continue;
            for (int child = id, parent = Parent(child); parent != 0; child = parent, parent = Parent(child))
            {
                var loop = N(parent);
                if (loop.kind == NodeKind.Function) break;
                if (loop.kind == NodeKind.For && loop.fourth == child)
                {
                    if (Forward(parent, receiver.symbol, index.symbol)) BoundedCharCodeCalls.Add(id);
                    break;
                }
                if (loop.kind == NodeKind.While && loop.right == child)
                {
                    if (Backward(parent, receiver.symbol, index.symbol)) BoundedCharCodeCalls.Add(id);
                    break;
                }
            }
        }
    }
}
