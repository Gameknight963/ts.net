using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal sealed record StringMap(int Source, int Expression, int Value, int Index, bool StringInput = false);
    internal readonly Dictionary<int, StringMap> StringMaps = [];

    void PlanFilledStringMaps(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool Scalar(Node node, TypeKind kind) => node.type != 0 && get_type(node.type, c).kind == kind;
        var candidates = Enumerable.Range(1, c.node_store.count())
            .Where(id => MethodReceiver(N(id), "map", c) != 0).ToArray();
        if (candidates.Length == 0) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        foreach (int id in candidates)
        {
            var call = N(id);
            if (incoming[id] != 1 || StringMaps.ContainsKey(call.children)) continue;
            int source = MethodReceiver(call, "map", c);
            var fill = N(source);
            int construction = MethodReceiver(fill, "fill", c);
            var array = N(construction);
            var target = N(array.left);
            var size = N(array.children);
            var element = N(fill.children);
            if (array is not { kind: NodeKind.Call or NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0,
                    children: not 0 } ||
                target.kind != NodeKind.BuiltinNamespace || !is_text(get_token(target.token, c).text, "Array", c) ||
                size is not { kind: not NodeKind.Spread, next: 0 } || !Scalar(size, TypeKind.Number) ||
                fill.children == 0 || element is not { kind: not NodeKind.Spread, next: 0 } || !Scalar(element, TypeKind.Number) ||
                incoming[source] != 1 || incoming[construction] != 1) continue;

            var arrow = N(call.children);
            var function = N(arrow.left);
            if (arrow is not { kind: NodeKind.FunctionValue, constant: false, left: not 0,
                    right: 0, third: 0, fourth: 0, children: 0, next: 0 } ||
                !is_text(get_token(arrow.token, c).text, "arrow function", c) ||
                incoming[call.children] != 1 || incoming[arrow.left] != 1 ||
                function is not { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0, internal_continuation: false } ||
                function.symbol != arrow.symbol || !Scalar(function, TypeKind.String)) continue;
            var value = N(function.children);
            var index = N(value.next);
            if (function.children != 0 && !OrdinaryForwardingParameter(value) ||
                value.next != 0 && (!OrdinaryForwardingParameter(index) || !Scalar(index, TypeKind.Number) || index.next != 0))
                continue;
            var body = N(function.left);
            var exit = body.kind == NodeKind.Block ? N(body.children) : body;
            if (exit is not { kind: NodeKind.Return, left: not 0, next: 0 } ||
                !ClosedExpression(exit.left, value, index, out bool readsValue))
                continue;

            NumericArrayConstructions.Add(construction);
            PlainClasses.ErasedFunctions.Add(function.symbol);
            StringMaps.Add(call.children, new(source, exit.left, readsValue ? value.symbol : 0, index.symbol));
        }

        bool ClosedExpression(int entry, Node value, Node index, out bool readsValue)
        {
            readsValue = false;
            var pending = new Stack<int>();
            pending.Push(entry);
            while (pending.TryPop(out int id))
            {
                var node = N(id);
                if (incoming[id] != 1 || node.kind is NodeKind.FunctionValue or NodeKind.ClassValue or NodeKind.ResolveThis)
                    return false;
                if (node.kind == NodeKind.Name)
                {
                    if (node.symbol == 0 || !MlirPlainClasses.ReadOnlyUse(id, c, Parents)) return false;
                    if (node.symbol == value.symbol && Scalar(value, TypeKind.Number)) readsValue = true;
                    else if (node.symbol != index.symbol) return false;
                }
                if (node.left != 0) pending.Push(node.left);
                if (node.right != 0) pending.Push(node.right);
                if (node.third != 0) pending.Push(node.third);
                if (node.fourth != 0) pending.Push(node.fourth);
                for (int child = node.children; child != 0 && child != node.fourth; child = N(child).next)
                    pending.Push(child);
            }
            return true;
        }
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value EmitStringMap(MlirCapturePlan.StringMap mapping)
        {
            string storage = mapping.StringInput ? StringArrayStorage : NumericArrayStorage;
            var source = Expect(Expression(mapping.Source), storage, N(mapping.Source));
            var length = Call(mapping.StringInput ? "__tsnet_string_array_length" : "__tsnet_numeric_array_length", "f64", source);
            var result = NewStringArray(length);
            string check = Label(), body = Label(), done = Label();
            var index = new Value("%v" + nextValue++, "f64");
            var zero = Constant(0);
            Jump($"{check}({zero.Name} : f64)");
            Mark($"{check}({index.Name}: f64)");
            var more = Instruction($"arith.cmpf olt, {index.Name}, {length.Name} : f64", "i1");
            Line($"cf.cond_br {more.Name}, ^{body}, ^{done}");
            Mark(body);
            var key = Pack(index);
            if (mapping.Value != 0)
                packedValues.Add(mapping.Value, mapping.StringInput
                    ? Unpack(Call("__tsnet_read_string_array", "!tsnet.optional_string", source, key)) with { Defined = null }
                    : Unpack(Call("__tsnet_read_numeric_array", "!tsnet.number", source, key)));
            if (mapping.Index != 0) packedValues.Add(mapping.Index, index);
            try
            {
                var item = StringOperand(mapping.Expression);
                if (mapping.StringInput && item.Defined != null)
                    throw RejectTyped(N(mapping.Expression), "The mapped string may be undefined");
                Effect("__tsnet_write_string_array", result, key, Pack(item));
            }
            finally
            {
                if (mapping.Value != 0) packedValues.Remove(mapping.Value);
                if (mapping.Index != 0) packedValues.Remove(mapping.Index);
            }
            var one = Constant(1);
            var next = Instruction($"arith.addf {index.Name}, {one.Name} : f64", "f64");
            Jump($"{check}({next.Name} : f64)");
            Mark(done);
            return result;
        }
    }
}
