using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed record RecordPredicate(int Source, int Function, int Expression, int Item, int Index, bool Some,
        int[] Reads, NestedPredicate[] Children)
    {
        internal bool Filter { get; init; }
        internal int[] BorrowedReceivers { get; init; } = [];
        internal int[] CapturedReads { get; init; } = [];
    }
    internal sealed record NestedPredicate(int Call, int Source, RecordPredicate Records);
    internal readonly Dictionary<int, (RecordPredicate Predicate, Field[] Layout)> RecordPredicates = [];
    internal readonly HashSet<int> RequiredStringFieldPredicates = [];

    static RecordPredicate PlanRecordPredicate(int id, int source, bool some, Compiler c, MlirCapturePlan captures,
        int[] incoming, int remaining = 16)
    {
        Node N(int node) => node == 0 ? default : get_node(node, c);
        int Parent(int node) => captures.Parents.at(node);
        bool Scalar(Node node, TypeKind type) => node.type != 0 && get_type(node.type, c).kind == type;

        if (remaining == 0) return null;
        int argument = N(id).children;
        var arrow = N(argument);
        if (incoming[id] != 1 || incoming[source] != 1 || incoming[argument] != 1 ||
            arrow is not { kind: NodeKind.FunctionValue, left: not 0, right: 0, third: 0, fourth: 0,
                children: 0, constant: false, next: 0 } ||
            !is_text(get_token(arrow.token, c).text, "arrow function", c) || incoming[arrow.left] != 1)
            return null;
        var function = N(arrow.left);
        if (function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                internal_continuation: false, children: not 0 } ||
            function.symbol != arrow.symbol || captures.Captured.Contains(function.symbol) || !Scalar(function, TypeKind.Boolean))
            return null;
        var item = N(function.children);
        var index = N(item.next);
        if (!OrdinaryForwardingParameter(item) ||
            item.next != 0 && (!OrdinaryForwardingParameter(index) || !Scalar(index, TypeKind.Number) ||
                index.next != 0 || captures.Captured.Contains(index.symbol)))
            return null;
        var body = N(function.left);
        var exit = body.kind == NodeKind.Block ? N(body.children) : body;
        if (exit is not { kind: NodeKind.Return, left: not 0, next: 0 }) return null;

        var reads = new List<int>();
        var capturedReads = new List<int>();
        var children = new List<NestedPredicate>();
        var borrowedReceivers = new HashSet<int>();
        var pending = new Stack<int>();
        pending.Push(exit.left);
        while (pending.TryPop(out int current))
        {
            var node = N(current);
            if (node.kind == NodeKind.Property && DirectReceiverFieldRead(current)) continue;
            if (incoming[current] != 1 || node.kind is NodeKind.FunctionValue or NodeKind.ClassValue or NodeKind.Arguments or
                    NodeKind.ResolveThis or NodeKind.Assign or NodeKind.Update or NodeKind.Construct ||
                node.kind == NodeKind.Unary && is_text(get_token(node.token, c).text, "delete", c))
                return null;
            if (node.kind == NodeKind.Call && !ConsoleLog(node))
            {
                if (captures.RegExpTests.Contains(current) &&
                    DirectRegExpReceiver(MlirCapturePlan.MethodReceiver(node, "test", c)))
                {
                    pending.Push(node.children);
                    continue;
                }
                int someSource = MlirCapturePlan.MethodReceiver(node, "some", c);
                int receiver = someSource != 0 ? someSource : MlirCapturePlan.MethodReceiver(node, "every", c);
                var field = N(receiver);
                if (receiver == 0 || incoming[receiver] != 1 || RecordReadName(field, c) == 0 ||
                    N(field.left) is not { kind: NodeKind.Name } row || row.symbol != item.symbol ||
                    incoming[field.left] != 1)
                    return null;
                RecordPredicate nested = null;
                if (!MlirCapturePlan.HasStringArrayElements(field, c))
                {
                    nested = PlanRecordPredicate(current, receiver, someSource != 0, c, captures, incoming, remaining - 1);
                    if (nested == null) return null;
                }
                children.Add(new(current, receiver, nested));
                continue;
            }
            if (node.kind == NodeKind.Name)
            {
                if (node.symbol == item.symbol)
                {
                    int read = Parent(current);
                    if (N(read).left != current || RecordReadName(N(read), c) == 0 || !ReadOnlyUse(read, c, captures.Parents))
                        return null;
                    reads.Add(read);
                }
                else if (node.symbol != 0 && node.symbol != index.symbol)
                {
                    var declarations = captures.Declarations.Where(declaration =>
                        declaration.Value.Storage.symbol == node.symbol).Select(declaration => declaration.Key).ToArray();
                    if (!captures.Captured.Contains(node.symbol) || !captures.Bindings.TryGetValue(node.symbol, out var binding) ||
                        binding.Scope == 0 || !binding.IsParameter && binding.Source.kind != NodeKind.Variable ||
                        get_type(binding.Storage.type, c).kind is not (TypeKind.Number or TypeKind.Boolean or TypeKind.String) ||
                        declarations.Length != 1 ||
                        FunctionOwner(declarations[0], c, captures) != FunctionOwner(source, c, captures) ||
                        !binding.IsParameter && !captures.BindingPrecedes(declarations[0], id, incoming, c) ||
                        N(Parent(current)) is { kind: NodeKind.Property or NodeKind.Index or NodeKind.Call or NodeKind.Assign or NodeKind.Update })
                        return null;
                    capturedReads.Add(current);
                }
                else if (node.symbol == 0 && !ConsoleLog(N(Parent(Parent(current))))) return null;
            }
            if (node.left != 0) pending.Push(node.left);
            if (node.right != 0) pending.Push(node.right);
            if (node.third != 0) pending.Push(node.third);
            if (node.fourth != 0) pending.Push(node.fourth);
            for (int child = node.children; child != 0 && child != node.fourth; child = N(child).next)
                pending.Push(child);
        }
        if (captures.Captured.Contains(item.symbol) && !children.Any(child => child.Records == null))
            return null;
        return new(source, function.symbol, exit.left, item.symbol, index.symbol, some, reads.ToArray(), children.ToArray())
            { BorrowedReceivers = borrowedReceivers.ToArray(), CapturedReads = capturedReads.ToArray() };

        bool ConsoleLog(Node call)
        {
            if (call.kind != NodeKind.Call) return false;
            int receiver = MlirCapturePlan.MethodReceiver(call, "log", c);
            return N(receiver) is { kind: NodeKind.Name, symbol: 0 } console && is_text(console.name, "console", c);
        }

        bool DirectRegExpReceiver(int id)
        {
            var classes = captures.PlainClasses;
            bool regexField = true;
            while (id != 0 && incoming[id] == 1)
            {
                var access = N(id);
                if (access.kind == NodeKind.Name) return access.symbol != 0;
                if (access is { kind: NodeKind.ResolveThis, constant: false, left: not 0 })
                {
                    var receiver = N(access.left);
                    int owner = FunctionOwner(source, c, captures);
                    if (incoming[access.left] != 1 || receiver.kind != NodeKind.Name ||
                        !classes.Receivers.ContainsKey(receiver.symbol) || N(N(owner).fourth).symbol != receiver.symbol)
                        return false;
                    borrowedReceivers.Add(access.left);
                    return true;
                }
                if (access is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 })
                    return false;
                bool staticRecordRead = captures.TryReadStableStaticRegExpField(id, out var field);
                if (!staticRecordRead && !classes.Reads.TryGetValue(id, out field) || field.MethodSymbol != 0 ||
                    staticRecordRead && (field.Optional || field.Alternative != null ||
                        (regexField ? field.Storage != MlirCapturePlan.RegExpStorage : field.Nested == null)) ||
                    classes.InstanceGetterReads.ContainsKey(id) || classes.StaticGetterReads.ContainsKey(id) ||
                    classes.ConstantFieldReads.ContainsKey(id) || classes.RecordVariantReads.ContainsKey(id))
                    return false;
                regexField = false;
                id = access.left;
            }
            return false;
        }

        bool DirectReceiverFieldRead(int id)
        {
            var property = N(id);
            if (incoming[id] != 1 || !ReadOnlyUse(id, c, captures.Parents) ||
                property is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                N(property.left) is not { kind: NodeKind.ResolveThis, constant: false, left: not 0 } resolved ||
                N(resolved.left) is not { kind: NodeKind.Name, symbol: not 0 } receiver ||
                !captures.PlainClasses.Receivers.ContainsKey(receiver.symbol)) return false;

            int owner = FunctionOwner(source, c, captures);
            if (owner == 0 || N(N(owner).fourth).symbol != receiver.symbol ||
                !captures.PlainClasses.Reads.TryGetValue(id, out var field) || field.MethodSymbol != 0 ||
                field.Optional || field.Nested != null || field.Alternative != null ||
                field.Storage is not ("f64" or "!tsnet.number" or "i1" or "!tsnet.optional_boolean" or
                    "!tsnet.string" or "!tsnet.optional_string") ||
                captures.PlainClasses.InstanceGetterReads.ContainsKey(id) ||
                captures.PlainClasses.StaticGetterReads.ContainsKey(id) ||
                captures.PlainClasses.RecordVariantReads.ContainsKey(id)) return false;

            borrowedReceivers.Add(resolved.left);
            return true;
        }
    }

    static int FunctionOwner(int id, Compiler c, MlirCapturePlan captures)
    {
        while (id != 0 && get_node(id, c).kind != NodeKind.Function) id = captures.Parents.at(id);
        return id;
    }

    void PublishRecordPredicate(int call, RecordPredicate predicate, Field[] layout, Compiler c)
    {
        foreach (int read in predicate.Reads)
        {
            int name = RecordReadName(get_node(read, c), c);
            var field = layout.FirstOrDefault(field => field.Name == name);
            if (field?.Storage is not ("f64" or "!tsnet.number" or "!tsnet.string" or "!tsnet.optional_string" or
                "!tsnet.optional_boolean" or "i1") || field.Optional || field.MethodSymbol != 0 || !Reads.TryAdd(read, field))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A record predicate needs typed scalar fields.");
        }
        ErasedFunctions.Add(predicate.Function);
        RecordPredicates.Add(call, (predicate, layout));
    }

    internal void FinishRecordPredicateCaptures(Compiler c, MlirCapturePlan captures)
    {
        var borrowed = new Dictionary<int, (int Function, HashSet<int> Reads)>();
        var scalarCaptures = new Dictionary<int, (int Owner, HashSet<int> Reads)>();
        foreach (var (predicate, _) in RecordPredicates.Values)
        {
            foreach (int read in predicate.CapturedReads)
            {
                int symbol = get_node(read, c).symbol;
                if (!captures.Captured.Contains(symbol)) continue;
                if (!scalarCaptures.TryGetValue(symbol, out var capture))
                {
                    var declaration = captures.Declarations.FirstOrDefault(entry => entry.Value.Storage.symbol == symbol);
                    if (declaration.Key == 0) continue;
                    int owner = FunctionOwner(declaration.Key, c, captures);
                    capture = (owner, []);
                    scalarCaptures.Add(symbol, capture);
                }
                if (capture.Owner != FunctionOwner(predicate.Source, c, captures)) continue;
                capture.Reads.Add(read);
            }
            foreach (int read in predicate.BorrowedReceivers)
            {
                int symbol = get_node(read, c).symbol;
                if (!captures.Captured.Contains(symbol)) continue;
                if (!borrowed.TryGetValue(symbol, out var receiver))
                {
                    receiver = (FunctionOwner(predicate.Source, c, captures), []);
                    borrowed.Add(symbol, receiver);
                }
                receiver.Reads.Add(read);
            }
            if (!captures.Captured.Contains(predicate.Item)) continue;
            var reads = new HashSet<int>();
            foreach (var child in predicate.Children)
                if (child.Records == null && captures.StringPredicates[child.Call].SourceReads is {} fields)
                    reads.UnionWith(fields.Select(id => get_node(id, c).left));
            borrowed.Add(predicate.Item, (get_symbol(predicate.Function, c).function, reads));
        }
        foreach (var (symbol, capture) in scalarCaptures.ToArray())
        {
            if (capture.Reads.Count == 0) { scalarCaptures.Remove(symbol); continue; }
            bool safe = true;
            for (int id = 1; id <= c.node_store.count(); id++)
            {
                var node = get_node(id, c);
                if (node.kind == NodeKind.Name && node.symbol == symbol &&
                    FunctionOwner(id, c, captures) != capture.Owner && !capture.Reads.Contains(id))
                { safe = false; break; }
            }
            if (!safe) scalarCaptures.Remove(symbol);
        }
        if (borrowed.Count == 0 && scalarCaptures.Count == 0) return;

        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var node = get_node(id, c);
            if (node.kind != NodeKind.Name || !borrowed.TryGetValue(node.symbol, out var binding) ||
                binding.Reads.Contains(id)) continue;
            if (FunctionOwner(id, c, captures) != binding.Function)
                throw new MlirTypedRejectionException("Dynamic code is disabled. A nested predicate captures a record outside its array read.");
        }
        captures.Captured.ExceptWith(borrowed.Keys);
        captures.Captured.ExceptWith(scalarCaptures.Keys);
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value EmitRecordPredicate(MlirPlainClasses.RecordPredicate predicate, MlirPlainClasses.Field[] layout)
        {
            var source = Expect(Expression(predicate.Source), owner.PlainClassType(layout, list: true), N(predicate.Source));
            RequireRecordListReceiver(predicate.Source, source, () => Text(predicate.Filter ? "filter" : predicate.Some ? "some" : "every"));
            var type = owner.PlainClassType(layout);
            var length = ClrListSize(source);
            if (!predicate.Filter)
                return EmitArrayPredicate(length, predicate.Some, offset => Test(ReadItem(offset), offset));

            var list = Instruction($"\"tsnet.clr_list_new\"() : () -> {source.Type}", source.Type);
            string loop = Label(), body = Label(), keep = Label(), next = Label(), done = Label();
            var index = new Value("%v" + nextValue++, "i32");
            Jump($"{loop}({Integer(0).Name} : i32)");
            Mark($"{loop}({index.Name}: i32)");
            var more = Instruction($"arith.cmpi ult, {index.Name}, {length.Name} : i32", "i1");
            Line($"cf.cond_br {more.Name}, ^{body}, ^{done}");
            Mark(body);
            var item = ReadItem(index);
            Line($"cf.cond_br {Test(item, index).Name}, ^{keep}, ^{next}");
            Mark(keep);
            AppendClrList(list, item);
            Jump(next);
            Mark(next);
            var following = Instruction($"arith.addi {index.Name}, {Integer(1).Name} : i32", "i32");
            Jump($"{loop}({following.Name} : i32)");
            Mark(done);
            return list;

            Value ReadItem(Value offset) => Instruction(
                $"\"tsnet.clr_list_read\"({source.Name}, {offset.Name}) : ({source.Type}, i32) -> {type}", type);

            Value Test(Value row, Value offset)
            {
                packedValues.Add(predicate.Item, row);
                if (predicate.Index != 0) packedValues.Add(predicate.Index, FromInt32(offset, unsigned: true));
                try { return Condition(predicate.Expression); }
                finally
                {
                    packedValues.Remove(predicate.Item);
                    if (predicate.Index != 0) packedValues.Remove(predicate.Index);
                }
            }
        }
    }
}
