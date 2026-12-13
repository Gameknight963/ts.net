using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    enum ClosedShape { RecordOrMissing, Array, String }
    readonly record struct ShapeGuard(int Statement, int Argument, ClosedShape Matches, bool Negated = false, int InnerTest = 0);
    internal readonly record struct SingletonListNormalization(int Assignment, int Literal, int Input, int Target);

    internal readonly HashSet<int> FoldedShapeGuardReads = [];
    internal readonly HashSet<int> ClosedArrayParameters = [];
    internal readonly HashSet<int> ClosedRecordParameters = [];
    internal readonly Dictionary<int, SingletonListNormalization> SingletonListParameters = [];
    readonly HashSet<int> requiredRecordListShapeReads = [];
    readonly HashSet<int> requiredModuleRecordShapes = [];
    readonly HashSet<(int Pattern, int Symbol)> requiredTupleStringShapes = [];
    readonly HashSet<int> deadInlineFunctions = [];
    readonly Dictionary<int, bool> closedShapeBranches = [];

    internal bool InDeadClosedShapeBranch(int id, Compiler c, int[] incoming) =>
        InDeadBranch(id, closedShapeBranches, c, incoming);

    void PlanClosedShapeGuards(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var tests = ids.Select(Guard)
            .Where(test => test.Argument != 0).ToLookup(test => N(test.Argument).symbol);
        if (tests.Count == 0 && KnownBranches.Count == 0) return;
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
        var shapes = new Dictionary<int, ClosedShape>();
        var candidateRecordListReads = new HashSet<int>();
        var candidateModuleRecords = new HashSet<int>();
        var candidateTupleStrings = new HashSet<(int Pattern, int Symbol)>();
        HashSet<int> moduleDeclarations = null;
        ILookup<int, int> functionReturns = null;
        HashSet<int> functionsUsingArguments = null;
        var candidates = new List<(int Function, int Position, int Parameter, ShapeGuard[] Guards)>();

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
                    (test.InnerTest == 0 || incoming[test.InnerTest] == 1) &&
                    EnclosingFunction(test.Statement) == get_symbol(symbol, c).function).ToArray();
                if (guards.Length != 0)
                    candidates.Add((symbol, ordinal, parameter.symbol, guards));
            }
        }

        var possibleShapes = Enum.GetValues<ClosedShape>();
        bool changed;
        do
        {
            changed = false;
            foreach (var candidate in candidates)
            {
                if (shapes.ContainsKey(candidate.Parameter) || SingletonListParameters.ContainsKey(candidate.Parameter)) continue;
                foreach (var shape in possibleShapes)
                {
                    candidateRecordListReads.Clear();
                    candidateModuleRecords.Clear();
                    candidateTupleStrings.Clear();
                    var outcomes = candidate.Guards.ToDictionary(guard => guard.Statement,
                        guard => (guard.Matches == shape) != guard.Negated);
                    var singleton = shape == ClosedShape.RecordOrMissing && candidate.Guards.Length == 1
                        ? SingletonNormalization(candidate.Function, candidate.Parameter, candidate.Guards[0]) : default;
                    if (!ClosedCallsAgree(shape, candidate.Function, candidate.Position, candidate.Parameter, outcomes, singleton.Target))
                        continue;
                    if (singleton.Assignment != 0) SingletonListParameters.Add(candidate.Parameter, singleton);
                    else shapes.Add(candidate.Parameter, shape);
                    if (shape == ClosedShape.Array) ClosedArrayParameters.Add(candidate.Parameter);
                    if (shape == ClosedShape.RecordOrMissing && singleton.Assignment == 0)
                        ClosedRecordParameters.Add(candidate.Parameter);
                    requiredRecordListShapeReads.UnionWith(candidateRecordListReads);
                    requiredModuleRecordShapes.UnionWith(candidateModuleRecords);
                    requiredTupleStringShapes.UnionWith(candidateTupleStrings);
                    foreach (var (statement, taken) in outcomes) closedShapeBranches.Add(statement, taken);
                    FoldedShapeGuardReads.UnionWith(candidate.Guards.Select(guard => guard.Argument));
                    changed = true;
                    break;
                }
            }
        } while (changed);

        foreach (int function in inlineFunctions)
            if (IsDead(Parents.at(function)))
            {
                deadInlineFunctions.Add(function);
                PlainClasses.ErasedFunctions.Add(N(function).symbol);
            }
        foreach (var (statement, outcome) in closedShapeBranches)
            if (!KnownBranches.TryAdd(statement, outcome) && KnownBranches[statement] != outcome)
                throw new MlirTypedRejectionException("Dynamic code is disabled. Branch proofs disagree.");

        ShapeGuard Guard(int id)
        {
            if (N(id) is not { kind: NodeKind.If, left: not 0 } statement) return default;
            var condition = N(statement.left);
            int innerTest = condition is
                { kind: NodeKind.Unary, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(condition.token, c).text, "!", c) ? condition.left : 0;
            var arrayTest = innerTest == 0 ? condition : N(innerTest);
            if (MlirPlainClasses.IsCertifiedArrayTest(arrayTest, c) && N(arrayTest.left).array_is_array_proof &&
                N(arrayTest.children) is { kind: NodeKind.Name, symbol: not 0 })
                return new(id, arrayTest.children, ClosedShape.Array, innerTest != 0, innerTest);
            if (condition is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 })
                return default;
            int op = get_token(condition.token, c).text;
            bool negated = is_text(op, "!==", c);
            if (!negated && !is_text(op, "===", c)) return default;
            var tested = N(condition.left);
            var expected = N(condition.right);
            if (expected.kind == NodeKind.TypeOf) (tested, expected) = (expected, tested);
            if (tested is not { kind: NodeKind.TypeOf, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                N(tested.left) is not { kind: NodeKind.Name, symbol: not 0 } ||
                expected.kind != NodeKind.String || !is_text(get_token(expected.token, c).text, "string", c))
                return default;
            return new(id, tested.left, ClosedShape.String, negated);
        }

        int EnclosingFunction(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }

        bool ClosedCallsAgree(ClosedShape shape, int function, int position, int parameter,
            IReadOnlyDictionary<int, bool> outcomes, int normalizationTarget)
        {
            if (names[parameter].Any(reference => reference != normalizationTarget && !IsDead(reference, outcomes) &&
                (incoming[reference] != 1 || !MlirPlainClasses.ReadOnlyUse(reference, c, Parents, stopAtOuterProperty: true))))
                return false;
            bool hasEntry = false;
            foreach (int name in names[function])
            {
                if (IsDead(name, outcomes)) continue;
                int call = Parents.at(name);
                if (incoming[name] != 1 || incoming[call] > 1 ||
                    N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } invoke || invoke.left != name)
                    return false;
                var arguments = MlirPlainClasses.CallbackNodes(c, invoke.children).ToArray();
                if (position >= arguments.Length || arguments.Any(id => N(id).kind == NodeKind.Spread) ||
                    Shape(arguments[position], 16) != shape)
                    return false;
                hasEntry = true;
            }
            return hasEntry;
        }

        SingletonListNormalization SingletonNormalization(int function, int parameter, ShapeGuard guard)
        {
            if (guard.Matches != ClosedShape.Array || !guard.Negated || guard.InnerTest == 0) return default;
            int owner = get_symbol(function, c).function;
            var body = N(N(owner).left);
            var statement = N(guard.Statement);
            if (body.kind != NodeKind.Block || body.children != guard.Statement || statement.right == 0 || statement.third != 0)
                return default;
            int arm = statement.right;
            if (N(arm).kind == NodeKind.Block)
            {
                if (incoming[arm] != 1) return default;
                arm = N(arm).children;
            }
            if (arm == 0 || incoming[arm] != 1 ||
                N(arm) is not { kind: NodeKind.Expression, left: not 0, right: 0, third: 0, fourth: 0, children: 0, next: 0 } write ||
                incoming[write.left] != 1 || !PlainAssignment(N(write.left), c))
                return default;
            var assignment = N(write.left);
            var literal = N(assignment.right);
            if (incoming[assignment.left] != 1 || incoming[assignment.right] != 1 ||
                N(assignment.left) is not { kind: NodeKind.Name } target || target.symbol != parameter ||
                literal is not { kind: NodeKind.Array, children: not 0, left: 0, right: 0, third: 0, fourth: 0, constant: false } ||
                incoming[literal.children] != 1 || N(literal.children) is not
                    { kind: NodeKind.Name, next: 0, left: 0, right: 0, third: 0, fourth: 0, children: 0 } item || item.symbol != parameter)
                return default;
            functionsUsingArguments ??= ids.Where(id => N(id).kind == NodeKind.Arguments).Select(EnclosingFunction).ToHashSet();
            if (functionsUsingArguments.Contains(owner) || names[parameter].Any(reference =>
                reference != guard.Argument && reference != assignment.left && reference != literal.children &&
                (EnclosingFunction(reference) != owner || !BindingPrecedes(guard.Statement, reference, incoming, c))))
                return default;
            return new(write.left, assignment.right, literal.children, assignment.left);
        }

        ClosedShape? Shape(int id, int remaining)
        {
            if (id == 0 || remaining == 0 || incoming[id] != 1) return null;
            var node = N(id);
            if (node.kind == NodeKind.Object) return ClosedShape.RecordOrMissing;
            if (node.kind == NodeKind.Array) return ClosedShape.Array;
            if (node.kind == NodeKind.String) return ClosedShape.String;
            if (node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0,
                    constant: false, type: not 0 } && get_type(node.type, c).kind == TypeKind.Array &&
                is_text(get_token(node.token, c).text, "as", c))
                return Shape(node.left, remaining - 1) == ClosedShape.Array ? ClosedShape.Array : null;
            if (node.kind == NodeKind.Call) return ReturnShape(id, node, remaining);
            if (node.kind == NodeKind.Index) return RecordListElementShape(id, node);
            if (node.kind != NodeKind.Name) return null;
            if (shapes.TryGetValue(node.symbol, out var shape)) return shape;
            var entries = declarations[node.symbol];
            if (entries.Count() != 1) return null;
            var (declaration, binding) = entries.Single();
            if (binding.IsVar) return null;
            bool sameFunction = EnclosingFunction(declaration) == EnclosingFunction(id);
            if (binding is { IsParameter: false, Storage.constant: true, Source.kind: NodeKind.Binding })
                return TupleStringShape(id, declaration, binding, sameFunction, remaining - 1);
            if (binding is { IsParameter: false, Source: { constant: true, left: not 0 } source })
            {
                if (!names[node.symbol].All(read => MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true)))
                    return null;
                if (!sameFunction)
                {
                    // The caller still evaluates the module read and checks initialization.
                    if (binding.Scope != 0 || source is not { kind: NodeKind.Variable, fourth: 0 } ||
                        !(moduleDeclarations ??= ModuleVariableDeclarations(c.statements, c).ToHashSet()).Contains(declaration))
                        return null;
                    var initializer = N(source.left);
                    if (initializer.kind == NodeKind.String && binding.Storage.type != 0 &&
                        get_type(binding.Storage.type, c).kind == TypeKind.String) return ClosedShape.String;
                    if (initializer.kind != NodeKind.Index || Shape(source.left, remaining - 1) != ClosedShape.RecordOrMissing)
                        return null;
                    candidateModuleRecords.Add(node.symbol);
                    return ClosedShape.RecordOrMissing;
                }
                return BindingPrecedes(declaration, id, incoming, c) || binding.Scope == 0 && ModuleBindingPrecedes(declaration, id)
                    ? Shape(source.left, remaining - 1) : null;
            }
            return sameFunction ? OriginalShape(id, declaration, binding, remaining) : null;
        }

        ClosedShape? TupleStringShape(int read, int declaration, MlirLexicalBinding binding, bool sameFunction, int remaining)
        {
            int pattern = Parents.at(declaration);
            if (remaining == 0 || pattern == 0 || incoming[pattern] != 1 || incoming[declaration] != 1 ||
                !MlirPlainClasses.CanDestructureRecord(pattern, N(pattern).left, N(pattern), c, this, objectPattern: false) ||
                binding.Storage.type == 0 || get_type(binding.Storage.type, c).kind != TypeKind.String ||
                !names[binding.Storage.symbol].All(use => MlirPlainClasses.ReadOnlyUse(use, c, Parents)) ||
                (sameFunction
                    ? !BindingPrecedes(pattern, read, incoming, c) && !(binding.Scope == 0 && ModuleBindingPrecedes(pattern, read))
                    : binding.Scope != 0)) return null;
            var source = binding.Source;
            if (source is not { left: 0, right: 0, third: 0, fourth: 0, children: 0, constant: false }) return null;
            int position = Array.IndexOf(MlirPlainClasses.CallbackNodes(c, N(pattern).children).ToArray(), declaration);
            if (position < 0) return null;
            int call = N(pattern).left;
            if (N(call) is not { kind: NodeKind.Call, left: not 0 } invoke ||
                N(invoke.left) is not { kind: NodeKind.Name } callee ||
                ClosedFunction(callee.symbol) is not {} sites || !sites.Calls.Contains(call)) return null;
            functionReturns ??= ids.Where(statement => N(statement).kind == NodeKind.Return).ToLookup(EnclosingFunction);
            var exits = MlirPlainClasses.RecordReturnExpressions(sites.Function, c, this, functionReturns, incoming);
            if (MlirPlainClasses.FindTupleResult(c, this, sites, exits, incoming) is not {} tuple ||
                tuple.Returns.Any(item => position >= item.Elements.Length ||
                    Shape(item.Elements[position], remaining) != ClosedShape.String)) return null;
            candidateTupleStrings.Add((pattern, binding.Storage.symbol));
            return ClosedShape.String;
        }

        ClosedShape? RecordListElementShape(int id, Node access)
        {
            if (access is not { left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                N(access.left) is not { type: not 0 } receiver ||
                get_type(receiver.type, c) is not { kind: TypeKind.Array, element: not 0 } array ||
                get_type(array.element, c).kind is not (TypeKind.Shape or TypeKind.Any) ||
                N(access.right).type == 0 || get_type(N(access.right).type, c).kind != TypeKind.Number)
                return null;
            if (receiver.kind == NodeKind.Call)
            {
                if (N(receiver.left) is not { kind: NodeKind.Name } callee ||
                    ClosedFunction(callee.symbol) is not {} sites || !sites.Calls.Contains(access.left))
                    return null;
            }
            else if (receiver.kind != NodeKind.Name || declarations[receiver.symbol].Count() != 1)
                return null;
            // List selection runs later and must certify this exact read.
            candidateRecordListReads.Add(id);
            return ClosedShape.RecordOrMissing;
        }

        ClosedShape? OriginalShape(int read, int declaration, MlirLexicalBinding binding, int remaining)
        {
            int owner = EnclosingFunction(declaration);
            if (owner == 0 || binding.Scope == 0) return null;
            var clears = new HashSet<int>();
            bool stringAppend = false;
            foreach (int use in names[binding.Storage.symbol])
            {
                if (IsDead(use)) continue;
                if (incoming[use] != 1 || EnclosingFunction(use) != owner) return null;
                if (MlirPlainClasses.ReadOnlyUse(use, c, Parents, stopAtOuterProperty: true)) continue;
                int assignment = Parents.at(use);
                var write = N(assignment);
                if (write.left != use || incoming[assignment] != 1 || !DiscardedAssignment(assignment, c, incoming))
                    return null;
                if (PlainAssignment(write, c)) clears.Add(assignment);
                else if (!binding.IsParameter && write is
                    { kind: NodeKind.Assign, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    is_text(get_token(write.token, c).text, "+=", c)) stringAppend = true;
                else return null;
            }
            if (!binding.IsParameter && (binding.Source.left == 0 || !BindingPrecedes(declaration, read, incoming, c)))
                return null;
            if (clears.Count != 0 && !ReadsHaveValue(declaration, true, [read], [], c, incoming,
                    parameterBody: binding.IsParameter ? N(owner).left : 0, clears: clears))
                return null;
            if (!binding.IsParameter)
            {
                var initial = Shape(binding.Source.left, remaining - 1);
                return stringAppend && initial != ClosedShape.String ? null : initial;
            }

            functionsUsingArguments ??= ids.Where(id => N(id).kind == NodeKind.Arguments).Select(EnclosingFunction).ToHashSet();
            if (!OrdinaryForwardingParameter(binding.Source) || functionsUsingArguments.Contains(owner) ||
                ClosedFunction(N(owner).symbol) is not {} sites ||
                get_symbol(sites.Function.symbol, c).function != owner) return null;
            var parameters = MlirPlainClasses.CallbackNodes(c, sites.Function.children).ToArray();
            int ordinal = Array.IndexOf(parameters, declaration);
            if (ordinal < 0) return null;
            var first = Shape(sites.Arguments[0][ordinal], remaining - 1);
            return first != null && sites.Arguments.Skip(1).All(args => Shape(args[ordinal], remaining - 1) == first)
                ? first : null;
        }

        MlirPlainClasses.RootCallSites? ClosedFunction(int symbol) =>
            symbol == 0 || values.Contains(symbol) || !RootFunctions.TryGetValue(symbol, out var function) ||
            function.right != 0 || function.fourth != 0 || function.internal_continuation || declarations.Contains(symbol)
                ? null : MlirPlainClasses.OrdinaryCallSites(c, this, symbol, function, names, incoming,
                    canOmit: EmptyDefault, supportsDefault: EmptyDefault);

        bool EmptyDefault(Node parameter) => EmptyOptionDefault(parameter, c);

        ClosedShape? ReturnShape(int id, Node call, int remaining)
        {
            var callee = N(call.left);
            if (callee.kind != NodeKind.Name || ClosedFunction(callee.symbol) is not {} sites ||
                !sites.Calls.Contains(id)) return null;

            functionReturns ??= ids.Where(statement => N(statement).kind == NodeKind.Return).ToLookup(EnclosingFunction);
            var exits = MlirPlainClasses.RecordReturnExpressions(sites.Function, c, this, functionReturns, incoming);
            if (exits.Length == 0) return null;
            // Only branches proved in earlier steps can remove a producer's return.
            var first = Shape(exits[0], remaining - 1);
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

        bool IsDead(int id, IReadOnlyDictionary<int, bool> assumed = null)
        {
            for (int parent = Parents.at(id); parent != 0; id = parent, parent = Parents.at(parent))
            {
                if (incoming[id] != 1 || incoming[parent] != 1) return false;
                var node = N(parent);
                if (node.kind == NodeKind.Function && !inlineFunctions.Contains(parent)) return false;
                if (!KnownBranches.TryGetValue(parent, out bool taken) &&
                    !closedShapeBranches.TryGetValue(parent, out taken) &&
                    assumed?.TryGetValue(parent, out taken) != true) continue;
                if (id == (taken ? node.third : node.right)) return true;
            }
            return false;
        }
    }

    void ValidateArrayGuardRecordReads(Compiler c)
    {
        foreach (var (pattern, symbol) in requiredTupleStringShapes)
            if (!PlainClasses.RecordPatterns.TryGetValue(pattern, out var fields) ||
                !fields.Any(field => field.Symbol == symbol && field.Field.Storage == "!tsnet.optional_string" &&
                    (!field.Module || StaticBindings.GetValueOrDefault(symbol) == field.Field.Storage)))
                throw new MlirTypedRejectionException("Dynamic code is disabled. An array guard needs a proven tuple string binding.");
        if (requiredModuleRecordShapes.Any(symbol => !PlainClasses.Instances.ContainsKey(symbol)))
            throw new MlirTypedRejectionException(
                "Dynamic code is disabled. An array guard needs a proven module record binding.");
        if (requiredRecordListShapeReads.Any(id => !PlainClasses.ListReads.ContainsKey(id) ||
            get_node(get_node(id, c).left, c).kind == NodeKind.Name && !PlainClasses.NullableListReads.Contains(id)))
            throw new MlirTypedRejectionException(
                "Dynamic code is disabled. An array guard needs a proven record list read.");
    }
}
