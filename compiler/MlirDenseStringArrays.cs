using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal const string DenseStringListStorage = "!tsnet.clr_list<!tsnet.optional_string>";
    internal readonly HashSet<int> DenseStringListPushes = [];
    internal readonly HashSet<int> DenseStringListLengths = [];
    internal readonly HashSet<int> DenseStringListIndices = [];
    internal readonly HashSet<int> DenseStringArrayFieldReads = [];

    // A typed string array can still contain holes or present undefined values.
    // A record map can use a dense CLR list only when neither is possible.
    internal sealed class DenseStringArrayProof(Compiler c, MlirCapturePlan captures, ILookup<int, int> names,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming)
    {
        readonly Dictionary<int, bool> denseFunctions = [];
        readonly HashSet<int> activeFunctions = [];
        ILookup<int, int> returns;

        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        bool Scalar(int id, TypeKind kind) => N(id) is { type: not 0 } node && get_type(node.type, c).kind == kind;
        bool ReadOnly(int id) => ReadOnlyUse(id, c, captures.Parents, stopAtOuterProperty: true);
        bool OrdinaryMember(Node node) => node is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 };
        bool OrdinaryCall(Node node) => node is { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0 };

        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        internal bool IsDenseSource(int id, IReadOnlySet<int> otherReads = null)
        {
            var value = N(id);
            if (captures.PlainClasses.DenseStringArrayFieldReads.Contains(id)) return true;
            if (value.kind == NodeKind.Name &&
                captures.OptionalStringArrayDenseInputs.TryGetValue(value.symbol, out var inputs))
                return inputs.All(IsFreshDenseValue);
            return value.kind == NodeKind.Name ? ClosedLocal(id, returning: false, otherReads) : IsFreshDenseValue(id);
        }

        internal bool IsDenseFieldInitializer(int id)
        {
            if (id == 0 || incoming[id] != 1) return false;
            var value = N(id);
            if (value is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } &&
                is_text(get_token(value.token, c).text, "as", c) && N(value.left).kind == NodeKind.Array)
                return IsDenseFieldInitializer(value.left);
            return value.kind == NodeKind.Array
                ? Arguments(value.children).All(item => incoming[item] == 1 && N(item).kind == NodeKind.String)
                : IsFreshDenseValue(id);
        }

        internal bool FieldReadPreservesDensity(int id)
        {
            int useId = Parent(id);
            var use = N(useId);
            if (incoming[id] != 1 || incoming[useId] != 1) return false;
            if (captures.IsReadOnlyLocalStringArgument(id)) return true;
            if (use.left != id || !ReadOnly(useId)) return false;
            if (use is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 })
                return Scalar(use.right, TypeKind.Number);
            if (!OrdinaryMember(use)) return false;
            if (is_text(use.name, "length", c)) return true;
            int callId = Parent(useId);
            var call = N(callId);
            if (!OrdinaryCall(call) || call.left != useId) return false;
            if (is_text(use.name, "push", c))
                return Arguments(call.children).All(DefinedString) ||
                    N(N(id).left).kind == NodeKind.Name && CheckedStringAppend(callId);
            return is_text(use.name, "map", c) || is_text(use.name, "some", c) ||
                is_text(use.name, "every", c) || is_text(use.name, "join", c);
        }

        bool CheckedStringAppend(int callId)
        {
            int argument = N(callId).children;
            var read = N(argument);
            if (incoming[callId] != 1 || incoming[argument] != 1 ||
                read is not { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0, next: 0 } ||
                N(read.left) is not { kind: NodeKind.Name, symbol: not 0 } array ||
                N(read.right) is not { kind: NodeKind.Name, symbol: not 0 } index || !Scalar(read.right, TypeKind.Number))
                return false;
            if (!captures.IsTypedStringArrayExpression(read.left, c, requirePresent: true))
            {
                // Captured split results may be assigned their final storage later.
                var bindings = declarations[array.symbol];
                if (bindings.Count() != 1 || bindings.Single().Value is not
                    { IsVar: false, IsParameter: false, Source: { constant: true, left: not 0 } source } ||
                    !IsFreshDenseValue(source.left)) return false;
            }
            int statement = Parent(callId);
            if (N(statement) is not { kind: NodeKind.Expression } expression || expression.left != callId)
                return false;

            for (int child = statement, enclosing = Parent(child); enclosing != 0; child = enclosing, enclosing = Parent(child))
            {
                if (incoming[child] != 1) return false;
                var container = N(enclosing);
                if (container.kind == NodeKind.If && (container.right == child || container.third == child))
                {
                    if (!Stable(container.left)) return false;
                    continue;
                }
                if (container.kind != NodeKind.Block) return false;
                var statements = Arguments(container.children).ToArray();
                int position = Array.IndexOf(statements, child);
                if (position < 0) return false;
                for (int previous = position - 1; previous >= 0; previous--)
                {
                    var node = N(statements[previous]);
                    // A store to a different lexical binding is local. Its initializer
                    // must also be safe to cross, including either arm of a conditional.
                    if (node.kind != NodeKind.Expression &&
                        (node is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                         node.symbol == array.symbol || node.symbol == index.symbol))
                        return false;
                    if (!Stable(node.left)) return false;
                    if (ChecksElement(node.left)) return true;
                }
            }
            return false;

            bool SameElement(Node element) => element is
                { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                Name(element.left, array.symbol) && Name(element.right, index.symbol);

            bool ChecksElement(int id)
            {
                while (N(id) is { kind: NodeKind.Binary or NodeKind.Conditional, left: not 0 } first)
                    id = first.left;
                var length = N(id);
                return OrdinaryMember(length) && is_text(length.name, "length", c) && SameElement(N(length.left));
            }

            bool Stable(int id, int budget = 32)
            {
                if (id == 0 || budget == 0 || incoming[id] != 1) return false;
                var node = N(id);
                return node.kind switch
                {
                    NodeKind.Name => node.symbol != 0 && node.type != 0 &&
                        get_type(node.type, c).kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String,
                    NodeKind.Number or NodeKind.Boolean or NodeKind.String => true,
                    NodeKind.Property => OrdinaryMember(node) && is_text(node.name, "length", c) &&
                        (Name(node.left, array.symbol) || SameElement(N(node.left)) && Stable(node.left, budget - 1)),
                    NodeKind.Index => node.third == 0 && node.fourth == 0 && node.children == 0 &&
                        (SameElement(node) || SameElement(N(node.left)) && Stable(node.left, budget - 1)) &&
                        Stable(node.right, budget - 1),
                    NodeKind.Binary => node.third == 0 && node.fourth == 0 && node.children == 0 &&
                        Stable(node.left, budget - 1) && Stable(node.right, budget - 1),
                    NodeKind.Conditional => node.fourth == 0 && node.children == 0 &&
                        Stable(node.left, budget - 1) && Stable(node.right, budget - 1) && Stable(node.third, budget - 1),
                    _ => false
                };
            }
        }

        internal bool IsFreshDenseValue(int id)
        {
            if (id == 0 || incoming[id] != 1) return false;
            var value = N(id);
            if (captures.StringArrayFallbacks.Contains(id)) return true;
            if (captures.TypedStringSpread(value, c) != 0) return true;
            if (captures.StringArrayLiterals.Contains(id))
                return Arguments(value.children).All(argument => N(argument).kind == NodeKind.String);
            if (!OrdinaryCall(value)) return false;
            if (captures.StringMaps.ContainsKey(value.children)) return true;
            var target = N(value.left);
            if (captures.IsTypedStringArrayCall(id) && target.kind == NodeKind.Name &&
                captures.RootFunctions.TryGetValue(target.symbol, out var function))
                return ReturnsDense(function.symbol);
            if (!OrdinaryMember(target) || !Scalar(target.left, TypeKind.String) ||
                !is_text(target.name, "split", c)) return false;
            var arguments = Arguments(value.children).ToArray();
            if (arguments.Length == 0) return true;
            if (arguments.Length > 2 || arguments.Any(argument => N(argument).kind == NodeKind.Spread)) return false;
            return N(arguments[0]).kind is NodeKind.String or NodeKind.Undefined ||
                captures.HasOnlyParticipatingSplitCaptures(arguments[0], c, declarations);
        }

        IEnumerable<int> Arguments(int id)
        {
            for (; id != 0; id = N(id).next) yield return id;
        }

        bool ReturnsDense(int symbol)
        {
            if (denseFunctions.TryGetValue(symbol, out bool dense)) return dense;
            if (activeFunctions.Count == 64 || !activeFunctions.Add(symbol)) return false;
            returns ??= Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Return).ToLookup(Owner);
            int function = get_symbol(symbol, c).function;
            // The existing typed return plan has already established that no
            // successful exit falls through or returns a different representation.
            dense = returns[function].Any() && returns[function].All(id =>
                N(N(id).left).kind == NodeKind.Name ? ClosedLocal(N(id).left, returning: true) : IsFreshDenseValue(N(id).left));
            activeFunctions.Remove(symbol);
            denseFunctions.Add(symbol, dense);
            return dense;
        }

        bool ClosedLocal(int terminal, bool returning, IReadOnlySet<int> otherReads = null)
        {
            int symbol = N(terminal).symbol;
            if (declarations[symbol].Count() != 1 || captures.Captured.Contains(symbol) ||
                captures.TypedArrayBindings.GetValueOrDefault(symbol) != MlirCapturePlan.StringArrayStorage) return false;
            var (declaration, binding) = declarations[symbol].Single();
            if (binding is not { Scope: > 0, IsParameter: false, IsVar: false, Source:
                { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } source } ||
                !IsFreshDenseValue(source.left)) return false;
            int owner = Owner(declaration);
            foreach (int reference in names[symbol])
            {
                if (incoming[reference] != 1 || Owner(reference) != owner ||
                    !captures.BindingPrecedes(declaration, reference, incoming, c)) return false;
                int parent = Parent(reference);
                var use = N(parent);
                if (reference == terminal || otherReads?.Contains(reference) == true ||
                    returning && use.kind == NodeKind.Return && use.left == reference) continue;
                if (use.left != reference) return false;
                if (use is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    Scalar(use.right, TypeKind.Number))
                {
                    if (!ReadOnly(parent) && !BoundedOverwrite(symbol, parent)) return false;
                    continue;
                }
                if (!OrdinaryMember(use)) return false;
                if (is_text(use.name, "length", c) && ReadOnly(parent)) continue;
                var call = N(Parent(parent));
                if (!OrdinaryCall(call) || call.left != parent) return false;
                var arguments = Arguments(call.children).ToArray();
                if (arguments.Any(id => N(id).kind == NodeKind.Spread)) return false;
                if (is_text(use.name, "map", c) && captures.StringMaps.ContainsKey(call.children)) continue;
                if (is_text(use.name, "push", c))
                {
                    if (arguments.All(DefinedString)) continue;
                    return false;
                }
                if (is_text(use.name, "pop", c) || is_text(use.name, "shift", c) ||
                    arguments.Length <= 1 && (is_text(use.name, "splice", c) || is_text(use.name, "at", c))) continue;
                return false;
            }
            return true;
        }

        bool DefinedString(int id)
        {
            var value = N(id);
            if (value.kind == NodeKind.String) return true;
            if (!OrdinaryCall(value)) return false;
            var target = N(value.left);
            if (!OrdinaryMember(target) || !Scalar(target.left, TypeKind.String)) return false;
            // These typed intrinsics either return a defined string or throw.
            return is_text(target.name, "trim", c) || is_text(target.name, "trimStart", c) ||
                is_text(target.name, "trimEnd", c) || is_text(target.name, "replace", c) ||
                is_text(target.name, "slice", c) || is_text(target.name, "substring", c) ||
                is_text(target.name, "toLowerCase", c) || is_text(target.name, "toUpperCase", c);
        }

        bool BoundedOverwrite(int array, int index)
        {
            int assignment = Parent(index), statement = Parent(assignment);
            var write = N(assignment);
            if (!MlirCapturePlan.PlainAssignment(write, c) || write.left != index ||
                N(statement) is not { kind: NodeKind.Expression, next: 0 } expression || expression.left != assignment ||
                !DefinedString(write.right)) return false;
            int body = statement;
            if (N(Parent(body)) is { kind: NodeKind.Block } block && block.children == body) body = Parent(body);
            int loopId = Parent(body);
            var loop = N(loopId);
            if (loop.kind != NodeKind.For || loop.fourth != body || !BoundedLoopIndex(array, N(index).right, loopId))
                return false;

            // A read in the RHS cannot shrink the receiver between the length
            // test and the store. All aliases were excluded by ClosedLocal.
            return names[array].Where(id => Inside(id, write.right)).All(ReadArrayElementOrLength);
        }

        internal bool IsBoundedDenseRead(int id)
        {
            var index = N(id);
            if (index is not { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                N(index.left) is not { kind: NodeKind.Name, symbol: not 0 } array ||
                captures.TypedArrayBindings.GetValueOrDefault(array.symbol) != MlirCapturePlan.StringArrayStorage ||
                !ReadOnly(id)) return false;
            for (int child = id; child != 0 && incoming[child] == 1; child = Parent(child))
            {
                int parent = Parent(child);
                var node = N(parent);
                if (node.kind == NodeKind.Function) return false;
                if (node.kind == NodeKind.For && node.fourth == child)
                    return incoming[parent] == 1 && BoundedLoopIndex(array.symbol, index.right, parent) &&
                        names[array.symbol].Where(reference => Inside(reference, child)).All(ReadArrayElementOrLength) &&
                        IsDenseSource(index.left);
            }
            return false;
        }

        bool BoundedLoopIndex(int array, int keyId, int loopId)
        {
            var loop = N(loopId);
            var key = N(keyId);
            if (key.kind != NodeKind.Name || declarations[key.symbol].Count() != 1 ||
                captures.Captured.Contains(key.symbol)) return false;
            var (declaration, counter) = declarations[key.symbol].Single();
            var initial = N(counter.Source.left);
            if (counter.IsVar || counter.IsParameter || counter.Source.constant || Owner(declaration) != Owner(loopId) ||
                initial.kind != NodeKind.Number || number(get_token(initial.token, c).text, c) != 0) return false;
            if (loop.left == 0 ? !captures.BindingPrecedes(declaration, loopId, incoming, c)
                : il_loop_binding(loopId, c) != declaration) return false;
            var condition = N(loop.right);
            var bound = N(condition.right);
            var step = N(loop.third);
            if (condition.kind != NodeKind.Binary || !is_text(get_token(condition.token, c).text, "<", c) ||
                !Name(condition.left, key.symbol) || !OrdinaryMember(bound) || !is_text(bound.name, "length", c) ||
                !Name(bound.left, array) || step.kind != NodeKind.Update ||
                !is_text(get_token(step.token, c).text, "++", c) || !Name(step.left, key.symbol)) return false;
            return names[key.symbol].All(id => id == step.left || ReadOnly(id));
        }

        bool ReadArrayElementOrLength(int id)
        {
            int member = Parent(id);
            var node = N(member);
            return node.left == id && (node.kind == NodeKind.Index ||
                OrdinaryMember(node) && is_text(node.name, "length", c)) && ReadOnly(member);
        }

        bool Name(int id, int symbol) => N(id) is { kind: NodeKind.Name } node && node.symbol == symbol;

        bool Inside(int id, int ancestor)
        {
            for (; id != 0; id = Parent(id))
                if (id == ancestor) return true;
            return false;
        }
    }
}

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> BoundedStringArrayReads = [];
    internal readonly HashSet<int> DefinedStringReadLocals = [];

    void PlanDefinedStringAccumulators(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = Enumerable.Range(1, c.node_store.count())
            .Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        foreach (var (id, binding) in Declarations)
        {
            var local = binding.Source;
            int symbol = local.symbol;
            if (binding.Scope <= 0 || binding.IsParameter || binding.IsVar ||
                local is not { kind: NodeKind.Variable, constant: false, left: not 0, right: 0,
                    third: 0, fourth: 0, children: 0, type: not 0 } ||
                N(local.left) is not { kind: NodeKind.String, left: 0, right: 0, third: 0,
                    fourth: 0, children: 0 } ||
                get_type(local.type, c).kind != TypeKind.String || incoming[id] != 1 ||
                incoming[local.left] != 1 || declarations[symbol].Count() != 1 ||
                Captured.Contains(symbol) || BindingAlreadyTyped(symbol) ||
                StringOrByteViewLocals.Contains(symbol) ||
                ClosedScalarLocals.TryGetValue(symbol, out string storage) && storage != "!tsnet.string")
                continue;
            int owner = scalar_owner(id, Parents, c);
            if (owner == 0 || !names[symbol].Any() || !names[symbol].All(AllowedUse)) continue;
            DefinedStringReadLocals.Add(symbol);

            bool AllowedUse(int read)
            {
                if (incoming[read] != 1 || scalar_owner(read, Parents, c) != owner ||
                    !BindingPrecedes(id, read, incoming, c)) return false;
                int parent = Parents.at(read);
                var use = N(parent);
                if (use.kind == NodeKind.Assign && use.left == read)
                    return incoming[parent] == 1 && is_text(get_token(use.token, c).text, "+=", c) &&
                        use.right != 0 && get_type(N(use.right).type, c).kind == TypeKind.String;
                return MlirPlainClasses.ReadOnlyUse(read, c, Parents);
            }
        }
    }

    void PlanBoundedStringArrayReads(Compiler c)
    {
        if (!TypedArrayBindings.ContainsValue(StringArrayStorage)) return;
        var ids = Enumerable.Range(1, c.node_store.count());
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var reads = ids.Where(id => N(id) is { kind: NodeKind.Index, left: not 0 } read &&
            N(read.left).kind == NodeKind.Name &&
            TypedArrayBindings.GetValueOrDefault(N(read.left).symbol) == StringArrayStorage).ToArray();
        if (reads.Length == 0) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var proof = new MlirPlainClasses.DenseStringArrayProof(c, this, names, declarations, incoming);
        foreach (int id in reads)
        {
            if (!proof.IsBoundedDenseRead(id)) continue;
            BoundedStringArrayReads.Add(N(id).left);
            int parent = Parents.at(id);
            var local = N(parent);
            if (local is not { kind: NodeKind.Variable, constant: true, symbol: not 0, type: not 0 } ||
                local.left != id || get_type(local.type, c).kind != TypeKind.String ||
                !Declarations.TryGetValue(parent, out var binding) || binding.Scope <= 0 ||
                binding.IsParameter || binding.IsVar || Captured.Contains(local.symbol) ||
                declarations[local.symbol].Count() != 1) continue;
            if (names[local.symbol].All(read => incoming[read] == 1 && BindingPrecedes(parent, read, incoming, c) &&
                MlirPlainClasses.ReadOnlyUse(read, c, Parents)))
                DefinedStringReadLocals.Add(local.symbol);
        }
    }
}
