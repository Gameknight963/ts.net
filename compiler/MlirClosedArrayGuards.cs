using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> FoldedArrayGuardReads = [];
    readonly HashSet<int> requiredRecordListShapeReads = [];
    readonly HashSet<int> deadInlineFunctions = [];
    readonly Dictionary<int, bool> closedArrayBranches = [];

    internal bool InDeadClosedArrayBranch(int id, Compiler c, int[] incoming) =>
        InDeadBranch(id, closedArrayBranches, c, incoming);

    void PlanClosedArrayGuards(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var tests = ids.Select(id => (Statement: id, Argument: GuardArgument(N(id))))
            .Where(test => test.Argument != 0).ToLookup(test => N(test.Argument).symbol);
        if (tests.Count == 0) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var inlineFunctions = values.Where(group => group.Count() == 1 && !names.Contains(group.Key))
            .Select(group => group.Single())
            .Where(id => incoming[id] == 1 && N(id) is
                { symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } value &&
                incoming[value.left] == 1 && get_symbol(value.symbol, c).function == value.left &&
                N(value.left) is { kind: NodeKind.Function } function && function.symbol == value.symbol)
            .Select(value => N(value).left).ToHashSet();
        var shapes = new Dictionary<int, bool>();
        var candidateRecordListReads = new HashSet<int>();
        ILookup<int, int> functionReturns = null;
        HashSet<int> functionsUsingArguments = null;
        var candidates = new List<(int Function, int Position, int Parameter, int[] Branches, int[] GuardReads)>();

        foreach (var (symbol, function) in RootFunctions)
        {
            if (function.right != 0 || function.fourth != 0 || function.internal_continuation || values.Contains(symbol)) continue;
            int position = 0;
            foreach (int id in MlirPlainClasses.CallbackNodes(c, function.children))
            {
                var parameter = N(id);
                int ordinal = position++;
                if (!OrdinaryForwardingParameter(parameter) || declarations[parameter.symbol].Count() != 1) continue;
                var guards = tests[parameter.symbol].Where(test => incoming[test.Statement] == 1 &&
                    incoming[N(test.Statement).left] == 1 && incoming[test.Argument] == 1 &&
                    EnclosingFunction(test.Statement) == get_symbol(symbol, c).function).ToArray();
                if (guards.Length != 0)
                    candidates.Add((symbol, ordinal, parameter.symbol, guards.Select(test => test.Statement).ToArray(),
                        guards.Select(test => test.Argument).ToArray()));
            }
        }

        bool changed;
        do
        {
            changed = false;
            foreach (var candidate in candidates)
            {
                if (shapes.ContainsKey(candidate.Parameter)) continue;
                foreach (bool isArray in new[] { false, true })
                {
                    candidateRecordListReads.Clear();
                    if (!ClosedCallsAgree(isArray, candidate.Function, candidate.Position, candidate.Parameter, candidate.Branches))
                        continue;
                    shapes.Add(candidate.Parameter, isArray);
                    requiredRecordListShapeReads.UnionWith(candidateRecordListReads);
                    foreach (int statement in candidate.Branches) closedArrayBranches.Add(statement, isArray);
                    FoldedArrayGuardReads.UnionWith(candidate.GuardReads);
                    changed = true;
                    break;
                }
            }
        } while (changed);

        foreach (int function in inlineFunctions)
            if (IsDead(Parents.at(function), [], false))
            {
                deadInlineFunctions.Add(function);
                PlainClasses.ErasedFunctions.Add(N(function).symbol);
            }
        foreach (var (statement, outcome) in closedArrayBranches) KnownBranches.Add(statement, outcome);

        int GuardArgument(Node statement)
        {
            if (statement is not { kind: NodeKind.If, left: not 0 }) return 0;
            var call = N(statement.left);
            return MlirPlainClasses.IsCertifiedArrayTest(call, c) && N(call.left).array_is_array_proof &&
                N(call.children) is { kind: NodeKind.Name, symbol: not 0 } ? call.children : 0;
        }

        int EnclosingFunction(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }

        bool ClosedCallsAgree(bool isArray, int function, int position, int parameter, int[] branches)
        {
            if (names[parameter].Any(reference => !IsDead(reference, branches, isArray) &&
                (incoming[reference] != 1 || !MlirPlainClasses.ReadOnlyUse(reference, c, Parents, stopAtOuterProperty: true))))
                return false;
            bool hasEntry = false;
            foreach (int name in names[function])
            {
                if (IsDead(name, branches, isArray)) continue;
                int call = Parents.at(name);
                if (incoming[name] != 1 || incoming[call] > 1 ||
                    N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } invoke || invoke.left != name)
                    return false;
                var arguments = MlirPlainClasses.CallbackNodes(c, invoke.children).ToArray();
                if (position >= arguments.Length || arguments.Any(id => N(id).kind == NodeKind.Spread) ||
                    Shape(arguments[position], 16) != isArray)
                    return false;
                hasEntry = true;
            }
            return hasEntry;
        }

        bool? Shape(int id, int remaining)
        {
            if (id == 0 || remaining == 0 || incoming[id] != 1) return null;
            var node = N(id);
            if (node.kind == NodeKind.Object) return false;
            if (node.kind == NodeKind.Array) return true;
            if (node.kind == NodeKind.Call) return ReturnShape(id, node, remaining);
            if (node.kind == NodeKind.Index) return RecordListElementShape(id, node);
            if (node.kind != NodeKind.Name) return null;
            if (shapes.TryGetValue(node.symbol, out bool shape)) return shape;
            var entries = declarations[node.symbol];
            if (entries.Count() != 1) return null;
            var (declaration, binding) = entries.Single();
            if (binding.IsVar || EnclosingFunction(declaration) != EnclosingFunction(id)) return null;
            if (binding is { IsParameter: false, Source: { constant: true, left: not 0 } source })
                return (BindingPrecedes(declaration, id, incoming, c) || binding.Scope == 0 && ModuleBindingPrecedes(declaration, id)) &&
                    names[node.symbol].All(read => MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true))
                    ? Shape(source.left, remaining - 1) : null;
            return OriginalShape(id, declaration, binding, remaining);
        }

        bool? RecordListElementShape(int id, Node access)
        {
            if (access is not { left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                N(access.left) is not { kind: NodeKind.Call, type: not 0 } call ||
                get_type(call.type, c) is not { kind: TypeKind.Array, element: not 0 } array ||
                get_type(array.element, c).kind is not (TypeKind.Shape or TypeKind.Any) ||
                N(access.right).type == 0 || get_type(N(access.right).type, c).kind != TypeKind.Number ||
                N(call.left) is not { kind: NodeKind.Name } callee ||
                ClosedFunction(callee.symbol) is not {} sites || !sites.Calls.Contains(access.left))
                return null;
            // List selection runs later and must certify this exact read.
            candidateRecordListReads.Add(id);
            return false; // A typed row or a missing element is never an array.
        }

        bool? OriginalShape(int read, int declaration, MlirLexicalBinding binding, int remaining)
        {
            int owner = EnclosingFunction(declaration);
            if (owner == 0 || binding.Scope == 0) return null;
            var clears = new HashSet<int>();
            foreach (int use in names[binding.Storage.symbol])
            {
                if (IsDead(use, [], false)) continue;
                if (incoming[use] != 1 || EnclosingFunction(use) != owner) return null;
                if (MlirPlainClasses.ReadOnlyUse(use, c, Parents, stopAtOuterProperty: true)) continue;
                int assignment = Parents.at(use);
                if (N(assignment).left != use || incoming[assignment] != 1 ||
                    !PlainAssignment(N(assignment), c) || !DiscardedAssignment(assignment, c, incoming))
                    return null;
                clears.Add(assignment);
            }
            if (!binding.IsParameter && (binding.Source.left == 0 || !BindingPrecedes(declaration, read, incoming, c)))
                return null;
            if (clears.Count != 0 && !ReadsHaveValue(declaration, true, [read], [], c, incoming,
                    parameterBody: binding.IsParameter ? N(owner).left : 0, clears: clears))
                return null;
            if (!binding.IsParameter) return Shape(binding.Source.left, remaining - 1);

            functionsUsingArguments ??= ids.Where(id => N(id).kind == NodeKind.Arguments).Select(EnclosingFunction).ToHashSet();
            if (functionsUsingArguments.Contains(owner) ||
                ClosedFunction(N(owner).symbol) is not {} sites ||
                get_symbol(sites.Function.symbol, c).function != owner) return null;
            var parameters = MlirPlainClasses.CallbackNodes(c, sites.Function.children).ToArray();
            int ordinal = Array.IndexOf(parameters, declaration);
            if (ordinal < 0) return null;
            bool? first = Shape(sites.Arguments[0][ordinal], remaining - 1);
            return first != null && sites.Arguments.Skip(1).All(args => Shape(args[ordinal], remaining - 1) == first)
                ? first : null;
        }

        MlirPlainClasses.RootCallSites? ClosedFunction(int symbol) =>
            symbol == 0 || values.Contains(symbol) || !RootFunctions.TryGetValue(symbol, out var function) ||
            function.right != 0 || function.fourth != 0 || function.internal_continuation || declarations.Contains(symbol)
                ? null : MlirPlainClasses.OrdinaryCallSites(c, this, symbol, function, names, incoming);

        bool? ReturnShape(int id, Node call, int remaining)
        {
            var callee = N(call.left);
            if (callee.kind != NodeKind.Name || ClosedFunction(callee.symbol) is not {} sites ||
                !sites.Calls.Contains(id)) return null;

            functionReturns ??= ids.Where(statement => N(statement).kind == NodeKind.Return).ToLookup(EnclosingFunction);
            var exits = MlirPlainClasses.RecordReturnExpressions(sites.Function, c, this, functionReturns, incoming);
            if (exits.Length == 0) return null;
            // Only branches proved in earlier steps can remove a producer's return.
            bool? first = Shape(exits[0], remaining - 1);
            return first != null && exits.Skip(1).All(exit => Shape(exit, remaining - 1) == first) ? first : null;
        }

        bool ModuleBindingPrecedes(int declaration, int read)
        {
            int block = Parents.at(declaration);
            if (block == 0 && !MlirPlainClasses.CallbackNodes(c, c.statements).Contains(declaration)) return false;
            if (block != 0 && (Parents.at(block) != 0 || N(block).kind != NodeKind.Block ||
                !MlirPlainClasses.CallbackNodes(c, c.statements).Contains(block))) return false;
            while (Parents.at(read) != 0 && Parents.at(read) != block)
            {
                if (incoming[read] != 1 || N(read).kind == NodeKind.Function) return false;
                read = Parents.at(read);
            }
            if (N(read).kind == NodeKind.Function) return false;
            int statement = declaration;
            if (Parents.at(read) != block)
            {
                if (N(block).name != 0 || !MlirPlainClasses.CallbackNodes(c, N(block).children)
                    .All(id => N(id).kind == NodeKind.Variable)) return false;
                statement = block;
            }
            return MlirPlainClasses.CallbackNodes(c, N(statement).next).Contains(read);
        }

        bool IsDead(int id, int[] assumed, bool outcome)
        {
            for (int parent = Parents.at(id); parent != 0; id = parent, parent = Parents.at(parent))
            {
                if (incoming[id] != 1 || incoming[parent] != 1) return false;
                var node = N(parent);
                if (node.kind == NodeKind.Function && !inlineFunctions.Contains(parent)) return false;
                if (!closedArrayBranches.TryGetValue(parent, out bool taken))
                {
                    if (!assumed.Contains(parent)) continue;
                    taken = outcome;
                }
                if (id == (taken ? node.third : node.right)) return true;
            }
            return false;
        }
    }

    void ValidateArrayGuardRecordReads()
    {
        if (requiredRecordListShapeReads.Any(id => !PlainClasses.ListReads.ContainsKey(id)))
            throw new MlirTypedRejectionException(
                "Dynamic code is disabled. An array guard needs a proven record list read.");
    }
}
