using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal sealed record StringMap(int Source, int Expression, int Value, int Index, bool StringInput = false,
        int[] SourceReads = null, int DirectFunction = 0);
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
        Value EmitStringMap(MlirCapturePlan.StringMap mapping, bool rawResult)
        {
            string storage = mapping.StringInput ? StringArrayStorage : NumericArrayStorage;
            var source = Expression(mapping.Source);
            bool rawSource = mapping.StringInput && source.Type == MlirCapturePlan.RawStringArrayStorage;
            if (!rawSource) source = Expect(source, storage, N(mapping.Source));
            string indexType = mapping.StringInput ? "i32" : "f64";
            var length = rawSource ? RawStringArraySize(source) : Call(
                mapping.StringInput ? "__tsnet_string_array_iteration_length" : "__tsnet_numeric_array_length",
                indexType, source);
            var result = rawResult ? NewRawStringArray(length) :
                NewStringArray(mapping.StringInput ? FromInt32(length, unsigned: true) : length);
            string check = Label(), body = Label(), done = Label();
            var index = new Value("%v" + nextValue++, indexType);
            var zero = mapping.StringInput ? Integer(0) : Constant(0);
            Jump($"{check}({zero.Name} : {indexType})");
            Mark($"{check}({index.Name}: {indexType})");
            string comparison = mapping.StringInput ? "cmpi ult" : "cmpf olt";
            var more = Instruction($"arith.{comparison}, {index.Name}, {length.Name} : {indexType}", "i1");
            Line($"cf.cond_br {more.Name}, ^{body}, ^{done}");
            Mark(body);
            var key = mapping.StringInput ? index : Pack(index);
            if (mapping.DirectFunction != 0)
                EmitDirectItem();
            else
                EmitInlineItem();
            var one = mapping.StringInput ? Integer(1) : Constant(1);
            string add = mapping.StringInput ? "addi" : "addf";
            var next = Instruction($"arith.{add} {index.Name}, {one.Name} : {indexType}", indexType);
            Jump($"{check}({next.Name} : {indexType})");
            Mark(done);
            return result;

            void EmitDirectItem()
            {
                var callback = N(mapping.DirectFunction);
                var arguments = new List<Value>();
                foreach (var binding in LocalArrowCaptures(callback))
                    arguments.Add(LocalArrowArgument(binding, callback));
                foreach (var parameter in owner.Parameters(callback))
                {
                    var argument = parameter.symbol == mapping.Value
                        ? ReadSourceString()
                        : FromInt32(index, unsigned: true);
                    arguments.Add(DirectArgument(argument, parameter, callback));
                }
                var item = Unpack(Call(owner.FunctionName(callback), owner.AbiType(callback), arguments.ToArray()));
                WriteResultString(item);
            }

            void EmitInlineItem()
            {
                if (mapping.Value != 0)
                    packedValues.Add(mapping.Value, mapping.StringInput
                        ? ReadSourceString() with { Defined = null }
                        : Unpack(Call("__tsnet_read_numeric_array", "!tsnet.number", source, key)));
                if (mapping.Index != 0)
                    packedValues.Add(mapping.Index, mapping.StringInput ? FromInt32(index, unsigned: true) : index);
                if (mapping.SourceReads != null)
                    foreach (int read in mapping.SourceReads)
                        packedReads.Add(read, (source, default, source.Type));
                try
                {
                    var item = StringOperand(mapping.Expression);
                    if (mapping.StringInput && item.Defined != null)
                        throw RejectTyped(N(mapping.Expression), "The mapped string may be undefined");
                    if (mapping.StringInput) WriteResultString(item);
                    else Effect("__tsnet_write_string_array", result, key, Pack(item));
                }
                finally
                {
                    if (mapping.Value != 0) packedValues.Remove(mapping.Value);
                    if (mapping.Index != 0) packedValues.Remove(mapping.Index);
                    if (mapping.SourceReads != null)
                        foreach (int read in mapping.SourceReads) packedReads.Remove(read);
                }
            }

            Value ReadSourceString() => rawSource
                ? LoadFixedArrayItem(source, key, "!tsnet.string")
                : Unpack(Call("__tsnet_read_string_array_iteration", "!tsnet.optional_string", source, key));

            void WriteResultString(Value item)
            {
                if (rawResult)
                {
                    if (item.Defined != null)
                        throw RejectTyped(N(mapping.Expression), "The mapped string may be undefined");
                    var offset = Instruction($"arith.index_cast {key.Name} : i32 to index", "index");
                    Line($"memref.store {item.Name}, {result.Name}[{offset.Name}] : {result.Type}");
                }
                else Effect("__tsnet_write_string_array_iteration", result, key, item);
            }
        }
    }
}
