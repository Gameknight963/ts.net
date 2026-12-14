using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal sealed record StringArrayCallback(int Source, int Function, int Expression, int Value, int Index, bool Some,
        int[] SourceReads);
    internal readonly Dictionary<int, StringArrayCallback> StringPredicates = [];
    internal readonly HashSet<int> DirectStringMapFunctions = [];
    readonly HashSet<int> closedStringCallbackReads = [];

    void PlanStringArrayCallbacks(Compiler c, bool mapping)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var calls = ids.Select(id =>
        {
            int some = mapping ? 0 : MethodReceiver(N(id), "some", c);
            return (Id: id, Some: some != 0,
                Source: some != 0 ? some : MethodReceiver(N(id), mapping ? "map" : "every", c));
        }).Where(call => call.Source != 0).ToArray();
        if (calls.Length == 0) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var candidates = new Dictionary<int, (StringArrayCallback Callback, int[] OuterReads, int DirectFunction)>();
        foreach (var (id, some, source) in calls)
        {
            var call = N(id);
            var arrow = N(call.children);
            if (incoming[id] != 1 || incoming[source] != 1 || StringMaps.ContainsKey(call.children) ||
                !IsTypedStringArrayExpression(source, c, requirePresent: true) ||
                arrow is not { kind: NodeKind.FunctionValue, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false, next: 0 } ||
                !is_text(get_token(arrow.token, c).text, "arrow function", c) ||
                incoming[call.children] != 1 || incoming[arrow.left] != 1) continue;
            var fn = N(arrow.left);
            if (fn is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                    constant: false, internal_continuation: false } ||
                fn.symbol != arrow.symbol || !Scalar(fn, mapping ? TypeKind.String : TypeKind.Boolean)) continue;
            var value = N(fn.children);
            var index = N(value.next);
            if (fn.children != 0 && (!OrdinaryForwardingParameter(value) || !Scalar(value, TypeKind.String)) ||
                value.next != 0 && (!OrdinaryForwardingParameter(index) || !Scalar(index, TypeKind.Number) || index.next != 0))
                continue;
            var body = N(fn.left);
            var result = body.kind == NodeKind.Block ? N(body.children) : body;
            bool direct = result is not { kind: NodeKind.Return, left: not 0, next: 0 };
            if (direct && (!mapping || body.kind != NodeKind.Block ||
                !MlirPlainClasses.AlwaysReturnsOrThrows(fn.left, c))) continue;
            int entry = direct ? fn.left : result.left;
            if (!ClosedCallback(id, source, entry, value.symbol, index.symbol, direct ? arrow.left : 0,
                out var sourceReads, out var outerReads)) continue;
            candidates.Add(id, (new(source, fn.symbol, direct ? 0 : entry, value.symbol, index.symbol, some, sourceReads),
                outerReads, direct ? arrow.left : 0));
        }
        if (candidates.Count == 0) return;

        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var density = new MlirPlainClasses.DenseStringArrayProof(c, this, names, declarations, incoming);
        ILookup<int, int> functionValues = null;
        // An enclosing reference could alias a named source or a field. Only
        // admit new captures when the callback receives a freshly made array.
        bool hasEval = candidates.Values.Any(candidate => candidate.OuterReads != null || candidate.DirectFunction != 0) &&
            names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c));
        var eligible = candidates.Where(entry => Eligible(entry.Value)).ToArray();
        var terminals = eligible.Select(entry => entry.Value.Callback.Source).ToHashSet();
        var borrowed = new HashSet<int>();
        foreach (var (id, (predicate, outerReads, directFunction)) in eligible)
        {
            if (!density.IsDenseSource(predicate.Source, terminals)) continue;
            if (directFunction != 0)
            {
                var captures = (outerReads ?? []).Select(read => N(read).symbol).Distinct()
                    .Select(symbol => declarations[symbol].Single().Value.Storage).ToArray();
                UpdateDirectLocalFunction(new(new(N(directFunction), [], []), captures));
                DirectStringMapFunctions.Add(predicate.Function);
                if (predicate.Value != 0) DefinedStringReadLocals.Add(predicate.Value);
            }
            else
                PlainClasses.ErasedFunctions.Add(predicate.Function);
            if (mapping)
                StringMaps.Add(N(id).children, new(predicate.Source, predicate.Expression, predicate.Value,
                    predicate.Index, StringInput: true, SourceReads: predicate.SourceReads, DirectFunction: directFunction));
            else
                StringPredicates.Add(id, predicate);
            if (outerReads == null) continue;
            closedStringCallbackReads.UnionWith(outerReads);
            foreach (int read in outerReads) borrowed.Add(N(read).symbol);
        }
        if (!hasEval)
            foreach (int symbol in borrowed)
            {
                var (id, binding) = declarations[symbol].Single();
                int owner = FunctionOwner(id);
                if (names[symbol].All(read => incoming[read] == 1 &&
                    (closedStringCallbackReads.Contains(read) || FunctionOwner(read) == owner &&
                        (binding.IsParameter ? InFunctionBody(read, owner) : BindingPrecedes(id, read, incoming, c)))))
                    Captured.Remove(symbol);
            }

        bool Eligible((StringArrayCallback Callback, int[] OuterReads, int DirectFunction) candidate)
        {
            var (callback, outerReads, direct) = candidate;
            if (outerReads == null && direct == 0) return true;
            if (!UnobservedCallback(callback.Function) ||
                outerReads != null && !density.IsFreshDenseValue(callback.Source)) return false;
            if (direct == 0) return true;
            return !hasEval && (outerReads ?? []).Select(read => N(read).symbol).Distinct()
                .All(symbol => names[symbol].All(read =>
                    MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true)));
        }

        bool UnobservedCallback(int symbol)
        {
            functionValues ??= ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
            return symbol != 0 && !names.Contains(symbol) && functionValues[symbol].Count() == 1;
        }

        bool Scalar(Node node, TypeKind kind) => node.type != 0 && get_type(node.type, c).kind == kind;

        int FunctionOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }

        bool InFunctionBody(int id, int owner)
        {
            while (id != 0 && Parents.at(id) != owner) id = Parents.at(id);
            return id != 0 && id == N(owner).left;
        }

        bool ClosedCallback(int call, int source, int expression, int value, int index, int directFunction,
            out int[] sourceReads, out int[] outerReads)
        {
            sourceReads = null;
            outerReads = null;
            List<int> reads = null;
            List<int> outer = null;
            int owner = FunctionOwner(call);
            bool allowFieldRead = directFunction == 0 && (mapping ? PlainClasses.RequiredStringFieldMaps.Contains(call) :
                PlainClasses.RequiredStringFieldPredicates.Contains(call));
            var sourceMember = N(source);
            bool returnsValue = false;
            var pending = new Stack<int>();
            pending.Push(expression);
            while (pending.TryPop(out int id))
            {
                var node = N(id);
                if (incoming[id] != 1 || node.kind is NodeKind.Function or NodeKind.FunctionValue or NodeKind.ClassValue or
                    NodeKind.ResolveThis or NodeKind.Arguments) return false;
                if (node.kind == NodeKind.Return && node.left != 0) returnsValue = true;
                if (node.kind == NodeKind.Name && !IsConsoleReceiver(id, node))
                {
                    if (directFunction != 0 && node.symbol != value && node.symbol != index &&
                        declarations[node.symbol].Count() == 1 &&
                        FunctionOwner(declarations[node.symbol].Single().Key) == directFunction) continue;
                    if (node.symbol == 0 || !MlirPlainClasses.ReadOnlyUse(id, c, Parents)) return false;
                    if (node.symbol != value && node.symbol != index)
                    {
                        int read = SourceFieldRead(id, node);
                        if (read != 0) (reads ??= []).Add(read);
                        else if (CanBorrow(node.symbol)) (outer ??= []).Add(id);
                        else return false;
                    }
                }
                if (node.left != 0 && node.kind is not (NodeKind.Break or NodeKind.Continue)) pending.Push(node.left);
                if (node.right != 0) pending.Push(node.right);
                if (node.third != 0) pending.Push(node.third);
                if (node.fourth != 0) pending.Push(node.fourth);
                for (int child = node.children; child != 0 && child != node.fourth; child = N(child).next)
                    pending.Push(child);
            }
            sourceReads = reads?.ToArray();
            outerReads = outer?.ToArray();
            return directFunction == 0 || returnsValue;

            bool CanBorrow(int symbol)
            {
                if (owner == 0 || N(owner) is { right: not 0 } or { internal_continuation: true } ||
                    !InFunctionBody(call, owner) || declarations[symbol].Count() != 1) return false;
                var (id, binding) = declarations[symbol].Single();
                if (binding is not { Scope: > 0, IsVar: false } || FunctionOwner(id) != owner) return false;
                return binding.IsParameter
                    ? N(owner).fourth != id && OrdinaryForwardingParameter(binding.Source) &&
                        (directFunction == 0 || N(owner).fourth == 0 ||
                            !is_text(N(N(owner).fourth).name, "arguments receiver", c))
                    : binding.Source is { kind: NodeKind.Variable, constant: true, left: not 0 } &&
                        BindingPrecedes(id, call, incoming, c);
            }

            int SourceFieldRead(int id, Node name)
            {
                if (!allowFieldRead || N(sourceMember.left).symbol != name.symbol) return 0;
                int property = Parents.at(id);
                var member = N(property);
                if (member is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                    member.left != id || member.name != sourceMember.name) return 0;
                int access = Parents.at(property);
                return N(access) is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } item &&
                    item.left == property && Scalar(N(item.right), TypeKind.Number) &&
                    MlirPlainClasses.ReadOnlyUse(access, c, Parents) ? property : 0;
            }
        }

        bool IsConsoleReceiver(int id, Node name)
        {
            if (name.symbol != 0 || !is_text(name.name, "console", c)) return false;
            int access = Parents.at(id);
            var member = N(access);
            return member is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0 } &&
                member.left == id && is_text(member.name, "log", c) &&
                N(Parents.at(access)) is { kind: NodeKind.Call } call && call.left == access;
        }
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value EmitStringPredicate(MlirCapturePlan.StringArrayCallback predicate)
        {
            var array = Expect(Expression(predicate.Source), StringArrayStorage, N(predicate.Source));
            var length = Call("__tsnet_string_array_iteration_length", "i32", array);
            return EmitArrayPredicate(length, predicate.Some, index =>
            {
                if (predicate.Value != 0)
                {
                    var value = Call("__tsnet_read_string_array_iteration", "!tsnet.optional_string", array, index);
                    packedValues.Add(predicate.Value, Unpack(value) with { Defined = null });
                }
                if (predicate.Index != 0) packedValues.Add(predicate.Index, FromInt32(index, unsigned: true));
                if (predicate.SourceReads != null)
                    foreach (int read in predicate.SourceReads) packedReads.Add(read, (array, default, array.Type));
                try { return Condition(predicate.Expression); }
                finally
                {
                    if (predicate.Value != 0) packedValues.Remove(predicate.Value);
                    if (predicate.Index != 0) packedValues.Remove(predicate.Index);
                    if (predicate.SourceReads != null)
                        foreach (int read in predicate.SourceReads) packedReads.Remove(read);
                }
            });
        }

        Value EmitArrayPredicate(Value length, bool some, Func<Value, Value> test)
        {
            var stopValue = Boolean(some);
            var exhausted = Boolean(!some);
            var zero = Integer(0);
            string loop = Label(), body = Label(), next = Label(), done = Label();
            var index = new Value("%v" + nextValue++, "i32");
            var result = "%v" + nextValue++;
            Jump($"{loop}({zero.Name} : i32)");
            Mark($"{loop}({index.Name}: i32)");
            var more = Instruction($"arith.cmpi ult, {index.Name}, {length.Name} : i32", "i1");
            Line($"cf.cond_br {more.Name}, ^{body}, ^{done}({exhausted.Name} : i1)");
            Mark(body);
            var passed = test(index);
            var stop = some ? passed : Not(passed);
            Line($"cf.cond_br {stop.Name}, ^{done}({stopValue.Name} : i1), ^{next}");
            Mark(next);
            var one = Integer(1);
            var following = Instruction($"arith.addi {index.Name}, {one.Name} : i32", "i32");
            Jump($"{loop}({following.Name} : i32)");
            Mark($"{done}({result}: i1)");
            return new(result, "i1");
        }
    }
}
