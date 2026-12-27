using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly record struct IdentityCatch(int Expected, int Tail);
    internal readonly Dictionary<int, IdentityCatch> IdentityCatches = [];
    internal readonly Dictionary<int, (int Symbol, int Body)> RethrowHandlers = [];
    internal readonly HashSet<int> ElidedCatchBindings = [];
    internal readonly HashSet<int> ObjectThrowTokens = [];
    readonly HashSet<int> pendingVisitorThrowTokens = [];

    void PlanIdentityCatches(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var tries = ids.Where(id => N(id) is { kind: NodeKind.Try, right: not 0, third: 0 }).ToArray();
        if (tries.Length == 0) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var guards = new List<(int Try, int Handler, int Caught, int Expected, int Tail)>();

        foreach (int id in tries)
        {
            int handler = N(id).right;
            var wrapper = N(handler);
            int declaration = wrapper.children;
            var binding = N(declaration);
            int body = binding.next;
            int guard = N(body).children;
            var branch = N(guard);
            if (wrapper.kind != NodeKind.Block || !is_text(wrapper.name, "scope", c) ||
                binding is not { kind: NodeKind.Variable, symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0 } ||
                N(binding.left) is not { kind: NodeKind.CatchValue, symbol: 0 } || N(body) is not { kind: NodeKind.Block, next: 0 } ||
                !new int[] { id, handler, declaration, binding.left, body }.All(node => incoming[node] == 1))
                continue;

            // A bare CLR handler can rethrow the current exception without
            // materializing an untyped catch variable.
            if (names.Contains(binding.symbol) && !Captured.Contains(binding.symbol) &&
                names[binding.symbol].All(IsDirectRethrow))
            {
                int owner = Parents.at(id);
                while (owner != 0 && N(owner).kind != NodeKind.Function) owner = Parents.at(owner);
                if (owner != 0 && c.DotnetOwners.ContainsKey(N(owner).symbol))
                {
                    RethrowHandlers.Add(handler, (binding.symbol, body));
                    ElidedCatchBindings.Add(binding.symbol);
                    continue;
                }
            }

            bool IsDirectRethrow(int read)
            {
                int parent = Parents.at(read);
                if (incoming[read] != 1 || N(parent).kind != NodeKind.Throw || N(parent).left != read) return false;
                while (parent != body)
                {
                    if (parent == 0 || incoming[parent] != 1 || N(parent).kind is NodeKind.Function or NodeKind.Try) return false;
                    parent = Parents.at(parent);
                }
                return true;
            }

            if (branch is not { kind: NodeKind.If, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                !new int[] { guard, branch.left, branch.right }.All(node => incoming[node] == 1))
                continue;

            var comparison = N(branch.left);
            if (comparison is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                !is_text(get_token(comparison.token, c).text, "!==", c)) continue;
            int caught = comparison.left, expected = comparison.right;
            if (N(expected).symbol == binding.symbol) (caught, expected) = (expected, caught);
            if (N(caught) is not { kind: NodeKind.Name } caughtName || caughtName.symbol != binding.symbol ||
                N(expected) is not { kind: NodeKind.Name } token || incoming[expected] != 1 || incoming[caught] != 1 ||
                declarations[token.symbol].Count() != 1) continue;

            var (expectedDeclaration, expectedBinding) = declarations[token.symbol].Single();
            if (expectedBinding.Scope == 0 || !expectedBinding.Source.constant ||
                !BindingPrecedes(expectedDeclaration, id, incoming, c)) continue;

            int rethrow = N(branch.right).kind == NodeKind.Block ? N(branch.right).children : branch.right;
            if (N(rethrow) is not { kind: NodeKind.Throw, left: not 0, next: 0 } thrown ||
                N(thrown.left) is not { kind: NodeKind.Name } thrownName || thrownName.symbol != binding.symbol ||
                incoming[rethrow] != 1 || incoming[thrown.left] != 1 ||
                names[binding.symbol].Count() != 2 || !names[binding.symbol].All(read => read == caught || read == thrown.left))
                continue;
            guards.Add((id, handler, binding.symbol, expected, branch.next));
        }

        foreach (var group in guards.GroupBy(guard => N(guard.Expected).symbol))
        {
            int symbol = group.Key;
            if (!ErrorBindings.Contains(symbol))
            {
                var (declaration, binding) = declarations[symbol].Single();
                int initializer = binding.Source.left;
                if (binding.IsVar || binding.IsParameter ||
                    N(initializer) is not { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } construct ||
                    N(construct.left) is not { kind: NodeKind.BuiltinNamespace } target ||
                    !is_text(get_token(target.token, c).text, "Object", c) ||
                    incoming[initializer] != 1 || incoming[construct.left] != 1)
                    continue;

                var guardReads = group.Select(guard => guard.Expected).ToHashSet();
                var protectedBodies = group.Select(guard => N(guard.Try).left).ToHashSet();
                var throws = names[symbol].Where(read => !guardReads.Contains(read)).ToArray();
                if (throws.Length == 0 || !throws.All(IsProtectedThrow)) continue;

                ObjectThrowTokens.Add(initializer);
                ErrorBindings.Add(symbol);
                if (Captured.Contains(symbol)) pendingVisitorThrowTokens.Add(symbol);

                bool IsProtectedThrow(int read)
                {
                    int parent = Parents.at(read);
                    if (incoming[read] != 1 || N(parent) is not { kind: NodeKind.Throw } thrown || thrown.left != read)
                        return false;
                    for (; parent != 0 && incoming[parent] == 1; parent = Parents.at(parent))
                        if (protectedBodies.Contains(parent)) return true;
                    return false;
                }
            }
            foreach (var guard in group)
            {
                IdentityCatches.Add(guard.Handler, new(guard.Expected, guard.Tail));
                ElidedCatchBindings.Add(guard.Caught);
            }
        }
    }

    internal bool LocalProtectedControlFlow(int root, Compiler c, bool siblings, out bool hasReturn, HashSet<int> exits = null)
    {
        hasReturn = false;
        var visited = new HashSet<int>();
        var targets = new HashSet<int>();
        var pending = new Stack<int>();
        if (siblings) PushStatements(root);
        else pending.Push(root);
        while (pending.TryPop(out int id))
        {
            if (id == 0 || !visited.Add(id)) continue;
            var node = get_node(id, c);
            if (node.kind == NodeKind.CatchValue && node.symbol == 0) return false;
            if (node.kind == NodeKind.Try && IdentityCatches.TryGetValue(node.right, out var identity))
            {
                pending.Push(node.left);
                PushStatements(identity.Tail);
                continue;
            }
            if (node.kind == NodeKind.Try && RethrowHandlers.TryGetValue(node.right, out (int Symbol, int Body) rethrow))
            {
                pending.Push(node.left);
                pending.Push(rethrow.Body);
                continue;
            }
            if (node.kind == NodeKind.Return) hasReturn = true;
            if (node.kind is NodeKind.Break or NodeKind.Continue)
            {
                targets.Add(node.left);
                continue;
            }
            if (node.kind is NodeKind.Function or NodeKind.FunctionValue) continue;
            pending.Push(node.left);
            pending.Push(node.right);
            pending.Push(node.third);
            pending.Push(node.fourth);
            for (int child = node.children; child != 0; child = get_node(child, c).next) pending.Push(child);
        }
        if (exits == null) return targets.IsSubsetOf(visited);
        targets.ExceptWith(visited);
        exits.UnionWith(targets);
        return true;

        void PushStatements(int first)
        {
            for (int statement = first; statement != 0; statement = get_node(statement, c).next) pending.Push(statement);
        }
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool protectedReturn;
        ProtectedScope typedJumps;
        int clrCatchSymbol;

        string ClrCatchType(Node node)
        {
            if (node.right == 0 || N(node.right).children == 0) return null;
            Node binding = N(N(node.right).children);
            if (binding.kind != NodeKind.Variable || binding.left == 0 ||
                N(binding.left) is not { kind: NodeKind.CatchValue, symbol: > 0 } caught) return null;
            string type = C.DotnetTypes.GetValueOrDefault(caught.symbol);
            if (!MlirClrType.IsException(C.DotnetClasses, MlirClrType.ImportIndex(type)))
                throw Error(binding, "Expected a CLR System.Exception in catch guard");
            if (Captured(caught.symbol)) throw Error(binding, "Captured CLR catch variables are not supported");
            return type;
        }

        bool TryTypedProtectedRegion(Node node, bool returnsVoid)
        {
            string catchType = ClrCatchType(node);
            bool guarded = owner.captures.IdentityCatches.TryGetValue(node.right, out var identity);
            bool finalizer = node.right == 0 && node.third != 0;
            HashSet<int> exits = [];
            (int Symbol, int Body) rethrow = owner.captures.RethrowHandlers.GetValueOrDefault(node.right);
            int handler = finalizer ? node.third : guarded ? identity.Tail : rethrow.Body != 0 ? rethrow.Body : node.right;
            // A recognized identity catch can have an empty tail: its guard
            // rethrows non-matching values and intentionally swallows the token.
            if (!owner.NoDynamic && catchType == null || protectedScope != null || (handler == 0 && !guarded) || !finalizer && node.third != 0 ||
                !owner.captures.LocalProtectedControlFlow(node.left, C, siblings: false, out bool tryReturns, exits) ||
                !owner.captures.LocalProtectedControlFlow(handler, C, siblings: guarded, out bool handlerReturns, finalizer ? null : exits) ||
                !exits.IsSubsetOf(loops.Keys) ||
                finalizer && handlerReturns)
            {
                if (catchType != null) throw Error(node, "Unsupported control flow in a CLR catch");
                if (guarded) throw RejectTyped(node, "An identity catch cannot transfer control out of its protected blocks");
                return false;
            }

            // The matcher reads a dominating const, so taking the reference here has no effects.
            var expected = guarded ? AsBaseError(Expression(identity.Expected), node) : default;

            // CLR leave executes intervening finally handlers. Dispatch the jump only if
            // all of them succeeded, keeping the ordinary return payload independent.
            ProtectedScope outerJumps = typedJumps;
            typedJumps = null;
            if (exits.Count != 0)
            {
                Value slot = Instruction("\"tsnet.local\"() : () -> memref<1xi32>", "memref<1xi32>");
                typedJumps = new(exits) { JumpSlot = slot.Name };
                Line($"memref.store {Integer(0).Name}, {slot.Name}[%zero_index] : memref<1xi32>");
            }
            bool enclosingReturn = protectedReturn;
            bool hasReturn = function.HasValue && (tryReturns || handlerReturns);
            string storage = hasReturn && !returnsVoid ? owner.StorageType(function.Value) : null;
            bool paired = storage != null && Paired(storage);
            string results = !hasReturn ? "()" : storage == null ? "i1" : paired ? $"(i1, {storage}, i1)" : $"(i1, {storage})";
            string completion = hasReturn ? "%v" + nextValue++ : null;
            string prefix = !hasReturn ? "" : storage == null ? $"{completion} = " : $"{completion}:{(paired ? 3 : 2)} = ";
            protectedReturn = hasReturn;
            var before = initialized;
            bool Region(Action emit, bool endFinally = false)
            {
                initialized = new(before);
                terminated = false;
                emit();
                if (terminated) return false;
                if (endFinally) Operation("\"tsnet.end_finally\"() : () -> ()");
                else LeaveProtected();
                return true;
            }
            string operation = finalizer ? "tsnet.try_finally" : "tsnet.try_catch";
            Line(prefix + $"\"{operation}\"({expected.Name}) ({{");
            int previousSymbol = clrCatchSymbol;
            clrCatchSymbol = 0;
            bool tryContinues = Region(() => Statement(node.left));
            Line("}, {");
            Value? previousCatch = caughtValue;
            clrCatchSymbol = rethrow.Symbol;
            if (catchType != null)
            {
                string argument = "%v" + nextValue++;
                Line($"^{Label()}({argument}: {catchType}):");
                caughtValue = new Value(argument, catchType);
                clrCatchSymbol = N(N(node.right).children).symbol;
            }
            bool handlerContinues = Region(() =>
            {
                if (!guarded) Statement(handler);
                else
                    for (int statement = identity.Tail; statement != 0 && !terminated; statement = N(statement).next)
                        Statement(statement);
            }, endFinally: finalizer);
            caughtValue = previousCatch;
            clrCatchSymbol = previousSymbol;
            Line($"}}) : ({expected.Type}) -> {results}");
            protectedReturn = enclosingReturn;
            initialized = before;
            terminated = false;
            ProtectedScope jumps = typedJumps;
            typedJumps = outerJumps;
            if (jumps != null && jumps.Exits.Count != 0)
            {
                Value code = Instruction($"memref.load {jumps.JumpSlot}[%zero_index] : memref<1xi32>", "i32");
                DispatchJumps(code, jumps, node);
            }
            if (!hasReturn) return true;

            string resume = null;
            if (tryContinues || !finalizer && handlerContinues)
            {
                string finish = Label();
                resume = Label();
                string pending = storage == null ? completion : completion + "#0";
                Operation($"cf.cond_br {pending}, ^{finish}, ^{resume}");
                Mark(finish);
            }
            if (storage == null)
                EmitVoidReturn();
            else
                BranchToReturn(new(completion + "#1", storage, paired ? completion + "#2" : null));
            if (resume != null) Mark(resume);
            return true;
        }

        void LeaveProtected() => Operation("\"tsnet.leave_protected\"() : () -> ()");

        bool ReturnThroughProtectedRegion(Value? result = null)
        {
            if (!protectedReturn) return false;
            var pending = Boolean(true);
            string operands = pending.Name;
            string types = "i1";
            if (result is {} value)
            {
                operands += ", " + value.Name;
                types += ", " + value.Type;
                if (Paired(value.Type))
                {
                    operands += ", " + Defined(value).Name;
                    types += ", i1";
                }
            }
            Operation($"\"tsnet.leave_protected\"({operands}) : ({types}) -> ()");
            terminated = true;
            return true;
        }

        void EmitVoidReturn()
        {
            if (!ReturnThroughProtectedRegion()) Jump(returnLabel);
        }
    }
}
