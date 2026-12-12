using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal sealed record RecordCopy(int[] Inputs, int TupleInput, int[] OutputProperties)
    {
        internal bool TupleOverrides => TupleInput != 0 && Inputs[1] == TupleInput;
    }
    internal readonly Dictionary<int, RecordCopy> RecordCopyCalls = [];
    internal readonly HashSet<int> RecordCopyFunctions = [];
    readonly Dictionary<int, RecordCopy> recordCopyCandidates = [];

    void PlanRecordCopies(Compiler c, bool afterBranchProofs = false)
    {
        if (afterBranchProofs && ByteRecordBranches.Count == 0) return;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        if (!ids.Any(id => N(id).kind == NodeKind.ForIn)) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functions = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var tuplePatterns = PlainClasses.TupleMapCandidates.SelectMany(map => map.Values.Patterns).ToHashSet();
        var tupleProjections = PlainClasses.TupleMapCandidates.SelectMany(map => map.Projections)
            .Select(projection => projection.Read).ToHashSet();
        var tupleBindings = Declarations.Where(entry => entry.Value is { Scope: > 0, IsVar: false, IsParameter: false, Source.kind: NodeKind.Binding } &&
            tuplePatterns.Contains(Parents.at(entry.Key)) && !Captured.Contains(entry.Value.Storage.symbol))
            .ToLookup(entry => entry.Value.Storage.symbol, entry => Parents.at(entry.Key));

        foreach (var (function, calls, arguments) in MlirPlainClasses.FindRootCallSites(c, this, names, functions, incoming))
        {
            if (RecordCopyFunctions.Contains(function.symbol) || ModuleFunctionAliasCalls.ContainsKey(function.symbol) ||
                ModuleArrowBindings.TryGetValue(function.symbol, out int binding) && !c.ModuleLocalArrowBindings.Contains(binding) ||
                !CopiesTwoRecords(function)) continue;
            var live = Enumerable.Range(0, calls.Length)
                .Where(index => !afterBranchProofs || !InDeadByteRecordArm(calls[index], c, incoming)).ToArray();
            if (live.Length == 0 || afterBranchProofs && live.Length == calls.Length) continue;
            if (!afterBranchProofs)
                foreach (int index in live)
                    if (CopyFromLiterals(arguments[index]) is {} candidate)
                        recordCopyCandidates.Add(calls[index], candidate);
            var copies = live.Select(index => afterBranchProofs ? CopyFromLiterals(arguments[index]) :
                recordCopyCandidates.GetValueOrDefault(calls[index])).ToArray();
            if (copies.Any(copy => copy == null)) continue;
            RecordCopyFunctions.Add(function.symbol);
            for (int i = 0; i < live.Length; i++) RecordCopyCalls.Add(calls[live[i]], copies[i]);
        }

        bool CopiesTwoRecords(Node function)
        {
            var parameters = MlirPlainClasses.CallbackNodes(c, function.children).Select(N).ToArray();
            if (parameters.Length != 2 || parameters.Any(parameter => parameter.constant ||
                !OrdinaryForwardingParameter(parameter))) return false;
            var body = N(function.left);
            if (body.kind != NodeKind.Block) return false;
            var statements = MlirPlainClasses.CallbackNodes(c, body.children).ToArray();
            if (statements.Length != 4 || statements.Any(id => incoming[id] != 1)) return false;
            var destination = N(statements[0]);
            if (destination is not { kind: NodeKind.Variable, symbol: not 0, constant: true, left: not 0,
                    right: 0, third: 0, fourth: 0 } ||
                WithoutRecordAssertion(N(destination.left)) is not { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false }) return false;
            var returned = N(statements[3]);
            if (returned.kind != NodeKind.Return || returned.left == 0) return false;
            var value = WithoutRecordAssertion(N(returned.left));
            return value.kind == NodeKind.Name && value.symbol == destination.symbol &&
                CopiesFields(statements[1], parameters[0].symbol, destination.symbol) &&
                CopiesFields(statements[2], parameters[1].symbol, destination.symbol);
        }

        Node WithoutRecordAssertion(Node value) =>
            value is { kind: NodeKind.Assert, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } &&
            get_type(value.type, c) is { kind: TypeKind.Shape or TypeKind.Any or TypeKind.Unknown, name: 0 } &&
            is_text(get_token(value.token, c).text, "as", c) ? N(value.left) : value;

        bool CopiesFields(int id, int source, int destination)
        {
            var loop = N(id);
            if (loop is not { kind: NodeKind.ForIn, left: not 0, right: not 0, third: 0, fourth: not 0, children: 0 } ||
                !Name(loop.right, source)) return false;
            var key = N(loop.left);
            if (key.kind == NodeKind.Block) key = N(key.children);
            if (key is not { kind: NodeKind.Variable, constant: true, symbol: not 0, right: 0,
                third: 0, fourth: 0, children: 0, next: 0 } ||
                key.left != 0 && !IsExplicitUndefined(key.left, c)) return false;
            var body = N(loop.fourth);
            if (body.kind == NodeKind.Block)
            {
                body = N(body.children);
                if (body.next != 0) return false;
            }
            var assignment = N(body.left);
            return body.kind == NodeKind.Expression && PlainAssignment(assignment, c) &&
                Index(assignment.left, destination, key.symbol) && Index(assignment.right, source, key.symbol);
        }

        bool Name(int id, int symbol) => N(id) is { kind: NodeKind.Name } name && name.symbol == symbol;

        bool Index(int id, int receiver, int key) =>
            N(id) is { kind: NodeKind.Index, third: 0, fourth: 0, children: 0 } member &&
            Name(member.left, receiver) && Name(member.right, key);

        RecordCopy CopyFromLiterals(int[] arguments)
        {
            var output = new Dictionary<int, int>();
            int tupleInput = tupleProjections.Contains(arguments[1]) && N(arguments[1]).type != 0 &&
                get_type(N(arguments[1]).type, c).kind is TypeKind.Shape or TypeKind.Any ? arguments[1] : 0;
            foreach (int argument in arguments)
            {
                var literal = N(argument);
                if (incoming[argument] != 1) return null;
                if (tupleInput == arguments[1] &&
                    (argument == tupleInput || IsMissingOwnedArrayValue(argument, c))) continue;
                if (tupleInput == 0 && argument == arguments[0] && literal.kind == NodeKind.Name &&
                    tupleBindings[literal.symbol].Count() == 1 &&
                    BindingPrecedes(tupleBindings[literal.symbol].Single(), argument, incoming, c))
                {
                    tupleInput = argument;
                    continue;
                }
                if (literal is not
                    { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false }) return null;
                var own = new HashSet<int>();
                foreach (int id in MlirPlainClasses.CallbackNodes(c, literal.children))
                {
                    var property = N(id);
                    if (incoming[id] != 1 || property is not { kind: NodeKind.Property, name: not 0, left: not 0,
                            right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                        incoming[property.left] != 1 || MlirPlainClasses.InheritedObjectProperty(property.name, c) ||
                        !own.Add(property.name)) return null;
                    output[property.name] = id;
                }
            }
            return new(arguments, tupleInput, output.Values.ToArray());
        }
    }

    void ValidateRecordCopies(Compiler c)
    {
        if (RecordCopyCalls.Count == 0) return;
        var incoming = ByteRecordBranches.Count == 0 ? null : MlirPlainClasses.RecordIncomingEdges(c);
        if (RecordCopyCalls.Keys.Any(call => !PlainClasses.RecordLiterals.ContainsKey(call) &&
            (incoming == null || !InDeadByteRecordArm(call, c, incoming))))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A copied record needs a proven layout.");
        PlainClasses.ErasedFunctions.UnionWith(RecordCopyFunctions);
    }
}
