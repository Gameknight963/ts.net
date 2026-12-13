using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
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
            return value.kind == NodeKind.Name ? ClosedLocal(id, returning: false, otherReads) : IsFreshDenseValue(id);
        }

        internal bool IsDenseFieldInitializer(int id)
        {
            if (id == 0 || incoming[id] != 1) return false;
            var value = N(id);
            return value.kind == NodeKind.Array
                ? Arguments(value.children).All(item => incoming[item] == 1 && N(item).kind == NodeKind.String)
                : IsFreshDenseValue(id);
        }

        internal bool FieldReadPreservesDensity(int id)
        {
            int useId = Parent(id);
            var use = N(useId);
            if (incoming[id] != 1 || incoming[useId] != 1 || use.left != id || !ReadOnly(useId)) return false;
            if (use is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 })
                return Scalar(use.right, TypeKind.Number);
            if (!OrdinaryMember(use)) return false;
            if (is_text(use.name, "length", c)) return true;
            var call = N(Parent(useId));
            return OrdinaryCall(call) && call.left == useId &&
                (is_text(use.name, "map", c) || is_text(use.name, "some", c) ||
                 is_text(use.name, "every", c) || is_text(use.name, "join", c));
        }

        bool IsFreshDenseValue(int id)
        {
            if (id == 0 || incoming[id] != 1) return false;
            var value = N(id);
            if (captures.StringArrayLiterals.Contains(id))
                return Arguments(value.children).All(argument => N(argument).kind == NodeKind.String);
            if (!OrdinaryCall(value)) return false;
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
                captures.IsCaptureFreeRegExp(arguments[0], c, declarations);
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
            if (loop.kind != NodeKind.For || loop.fourth != body) return false;
            var key = N(N(index).right);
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
            if (names[key.symbol].Any(id => id != step.left && !ReadOnly(id))) return false;

            // A read in the RHS cannot shrink the receiver between the length
            // test and the store. All aliases were excluded by ClosedLocal.
            return names[array].Where(id => Inside(id, write.right)).All(id =>
            {
                int member = Parent(id);
                var node = N(member);
                return node.left == id && (node.kind == NodeKind.Index && ReadOnly(member) ||
                    OrdinaryMember(node) && is_text(node.name, "length", c) && ReadOnly(member));
            });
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
