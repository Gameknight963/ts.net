using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string UnaryClosureType = "!tsnet.clr_number_unary_delegate";
    internal const string NullableClosureCaptureType = "!tsnet.clr_record<{captured = !tsnet.number}>";
    internal readonly Dictionary<int, int> ReturnedClosureFactories = [];
    internal readonly Dictionary<int, int> ReturnedClosureBindings = [];
    internal readonly Dictionary<int, int> ReturnedClosureCalls = [];
    internal readonly HashSet<int> ReturnedClosureRecordCaptureCandidates = [];
    internal readonly Dictionary<int, int> ReturnedClosureRecordCaptures = [];

    internal string ReturnedClosureType(int closure)
    {
        var typed = TypedClosures[closure];
        if (typed.ByteCaptureConstants != null) return Uint8ArrayStorage;
        if (typed.RecordCaptureStorage != null) return typed.RecordCaptureStorage;
        return typed.DirectCalls ? NullableClosureCaptureType : UnaryClosureType;
    }

    void FinalizeReturnedClosures()
    {
        foreach (var group in ReturnedClosureBindings.GroupBy(binding => binding.Value))
        {
            var closure = TypedClosures[group.Key];
            if (closure.ByteCaptureConstants != null) continue;
            if (!closure.DirectCalls) continue;
            if (group.All(binding => StaticBindings.ContainsKey(binding.Key)))
                foreach (var binding in group)
                    StaticBindings[binding.Key] = closure.RecordCaptureStorage ?? NullableClosureCaptureType;
            else
                TypedClosures[group.Key] = closure with { DirectCalls = false };
        }
    }

    void PlanReturnedClosures(Compiler c, bool byteCapturesOnly = false)
    {
        Node N(int id) => get_node(id, c);
        int[] incoming = null;
        int SoleReturn(Node function)
        {
            if (function.left == 0 || function.right != 0 || function.fourth != 0 ||
                function.internal_continuation) return 0;
            var block = N(function.left);
            if (block.kind == NodeKind.Block && block.children == 0) return 0;
            var statement = block.kind == NodeKind.Block ? N(block.children) : block;
            return statement.kind == NodeKind.Return && statement.next == 0 ? statement.left : 0;
        }

        int FactoryResult(Node function, Dictionary<int, int> constants, out int capturedWrite)
        {
            capturedWrite = 0;
            int ordinary = ClosureFactoryReturn(function, c, constants);
            if (ordinary != 0 || constants?.Count > 0) return ordinary;
            return ReassignedByteFactoryReturn(function, out capturedWrite);
        }

        int ReassignedByteFactoryReturn(Node function, out int writeReference)
        {
            writeReference = 0;
            if (function.left == 0 || function.right != 0 || function.fourth != 0 || function.internal_continuation ||
                function.children == 0 || N(function.children) is not { next: 0 } parameter ||
                !OrdinaryForwardingParameter(parameter) ||
                !c.ArrayParameterHints.TryGetValue(function.children, out var family) || family != OwnedArrayFamily.Uint8) return 0;

            var body = N(function.left);
            if (body.kind != NodeKind.Block || body.children == 0) return 0;
            incoming ??= MlirPlainClasses.RecordIncomingEdges(c);
            int statementId = body.children;
            var statement = N(statementId);
            if (statement is not { kind: NodeKind.Expression, left: not 0, next: not 0, right: 0,
                    third: 0, fourth: 0, children: 0 } || incoming[statementId] != 1 ||
                Parents.at(statementId) != function.left) return 0;
            int assignmentId = statement.left;
            var assignment = N(assignmentId);
            if (assignment is not { kind: NodeKind.Assign, left: not 0, right: not 0, third: 0, fourth: 0,
                    children: 0 } || !is_text(get_token(assignment.token, c).text, text_assign, c) ||
                N(assignment.left) is not { kind: NodeKind.Name } target || target.symbol != parameter.symbol ||
                !TryEncodeByteLiteral(assignment.right, c, out _) || incoming[assignmentId] != 1 ||
                Parents.at(assignmentId) != statementId || incoming[assignment.left] != 1 ||
                Parents.at(assignment.left) != assignmentId || incoming[assignment.right] != 1 ||
                Parents.at(assignment.right) != assignmentId) return 0;

            int returnId = statement.next;
            var exit = N(returnId);
            if (exit is not { kind: NodeKind.Return, left: not 0, next: 0 } ||
                Parents.at(returnId) != function.left || incoming[returnId] != 1 ||
                incoming[exit.left] != 1 || Parents.at(exit.left) != returnId ||
                N(exit.left).kind != NodeKind.FunctionValue) return 0;
            writeReference = assignment.left;
            return exit.left;
        }

        var factories = RootFunctions.Values.Where(fn => !Captured.Contains(fn.symbol) && !WrittenFunctions.Contains(fn.symbol) &&
                !ReturnedClosureFactories.ContainsKey(fn.symbol))
            .Select(fn => (Function: fn, Result: FactoryResult(fn, null, out _)))
            .Where(candidate => candidate.Result != 0 && N(candidate.Result).kind == NodeKind.FunctionValue)
            .ToArray();
        if (factories.Length == 0) return;
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.Any(group => group.Any(id => is_text(N(id).name, "eval", c)))) return;
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);

        bool NumericParameter(Node parameter) =>
            parameter.kind == NodeKind.Variable && parameter.type != 0 && OrdinaryForwardingParameter(parameter) &&
            get_type(parameter.type, c).kind == TypeKind.Number;

        bool DirectCall(int call, int target)
        {
            if (call == 0) return false;
            var node = N(call);
            if (node.kind != NodeKind.Call || node.left != target || node.right != 0 || node.third != 0 || node.fourth != 0)
                return false;
            for (int argument = node.children; argument != 0; argument = N(argument).next)
                if (N(argument).kind == NodeKind.Spread) return false;
            return true;
        }

        bool CaptureUsesStayInClosure(int symbol, int closureSymbol, int allowedWrite)
        {
            foreach (int reference in names[symbol])
            {
                if (reference == allowedWrite && N(Parents.at(reference)) is { kind: NodeKind.Assign } assignment &&
                    assignment.left == reference) continue;
                int parent = Parents.at(reference);
                while (parent != 0 && N(parent).kind != NodeKind.Function) parent = Parents.at(parent);
                if (parent == 0 || N(parent).symbol != closureSymbol) return false;
            }
            return true;
        }

        bool KnownByteArrayInput(int id, bool early)
        {
            if (TryEncodeByteLiteral(id, c, out _)) return true;
            var input = N(id);
            if (input.kind == NodeKind.Name)
            {
                if (!early && TypedArrayBindings.GetValueOrDefault(input.symbol) == Uint8ArrayStorage) return true;
                if (declarations[input.symbol].Count() == 1 && declarations[input.symbol].Single() is
                    { IsParameter: false, IsVar: false, Source: { constant: true, left: not 0 } } binding)
                    input = N(binding.Source.left);
            }
            return input.kind == NodeKind.Construct && input.left != 0 &&
                N(input.left).kind == NodeKind.BuiltinNamespace &&
                is_text(get_token(N(input.left).token, c).text, "Uint8Array", c);
        }

        foreach (var (factory, creation) in factories)
        {
            var value = N(creation);
            if (value.symbol == 0 || value.left == 0 || value.constant ||
                value.right != 0 || value.third != 0 || value.fourth != 0 || value.children != 0 ||
                functionValues[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                value.left != get_symbol(value.symbol, c).function) continue;

            var closure = N(value.left);
            int expression = SoleReturn(closure);
            if (closure.children == 0) continue;
            var parameter = N(closure.children);
            if (expression == 0 || closure.kind != NodeKind.Function || closure.symbol != value.symbol || closure.type == 0 ||
                get_type(closure.type, c).kind != TypeKind.Number || !NumericParameter(parameter) || parameter.next != 0)
                continue;

            var factoryParameters = new HashSet<int>();
            bool byteCapture = factory.children != 0 && N(factory.children) is { next: 0 } inputParameter &&
                OrdinaryForwardingParameter(inputParameter) && !NumericParameter(inputParameter) &&
                declarations[inputParameter.symbol].Count() == 1;
            if (byteCapturesOnly && !byteCapture) continue;
            if (!byteCapture && SoleReturn(factory) != creation) continue;
            bool validParameters = true;
            for (int id = factory.children; !byteCapture && id != 0; id = N(id).next)
            {
                var input = N(id);
                if (!NumericParameter(input) || !factoryParameters.Add(input.symbol) || declarations[input.symbol].Count() != 1)
                {
                    validParameters = false;
                    break;
                }
            }
            if (!validParameters) continue;

            int capture = 0, captureRead = 0, budget = 64;
            Dictionary<int, int> constants = null;
            int reassignedCapture = 0;
            if (byteCapture)
            {
                capture = N(factory.children).symbol;
                constants = [];
                int result = FactoryResult(factory, constants, out reassignedCapture);
                bool body = ByteCaptureExpression(expression, capture, parameter.symbol, constants, c, out captureRead);
                bool uses = CaptureUsesStayInClosure(capture, closure.symbol, reassignedCapture);
                if (result != creation || !body || !uses)
                    continue;
            }
            bool AllowedRead(int id)
            {
                var name = N(id);
                if (name.kind != NodeKind.Name) return false;
                if (name.symbol == parameter.symbol) return true;
                if (!factoryParameters.Contains(name.symbol) || capture != 0 && name.symbol != capture) return false;
                capture = name.symbol;
                captureRead = id;
                return true;
            }
            if (!byteCapture && !scalar_numeric_expression(expression, AllowedRead, c, ref budget)) continue;

            var calls = new List<int>();
            var bindings = new List<int>();
            var literals = new Dictionary<int, string>();
            bool immediateCall = false;
            bool CollectUses(int reference)
            {
                int call = Parents.at(reference);
                if (!DirectCall(call, reference)) return false;
                if (byteCapture)
                {
                    int input = N(call).children;
                    if (!KnownByteArrayInput(input, byteCapturesOnly)) return false;
                    if (TryEncodeByteLiteral(input, c, out string hex)) literals[input] = hex;
                }
                int consumer = Parents.at(call);
                if (DirectCall(consumer, call))
                {
                    immediateCall = true;
                    calls.Add(consumer);
                    return true;
                }
                if (!Declarations.TryGetValue(consumer, out var binding) || binding.IsVar || binding.IsParameter ||
                    binding.Source.kind != NodeKind.Variable ||
                    binding.Source.left != call || binding.Source.fourth != 0 ||
                    declarations[binding.Storage.symbol].Count() != 1 ||
                    (binding.Scope == 0 ? !binding.Source.constant : Captured.Contains(binding.Storage.symbol))) return false;
                foreach (int read in names[binding.Storage.symbol])
                {
                    int invocation = Parents.at(read);
                    if (!DirectCall(invocation, read)) return false;
                    calls.Add(invocation);
                }
                bindings.Add(binding.Storage.symbol);
                return true;
            }
            if (!names[factory.symbol].All(CollectUses) || calls.Count == 0) continue;

            ReturnedClosureFactories.Add(factory.symbol, closure.symbol);
            foreach (int binding in bindings) ReturnedClosureBindings.Add(binding, closure.symbol);
            foreach (int call in calls) ReturnedClosureCalls.Add(call, closure.symbol);
            TypedClosures.Add(closure.symbol, new(expression, captureRead, parameter.symbol, NullableCapture: true,
                DirectCalls: byteCapture || capture != 0 && !immediateCall, ByteCaptureConstants: constants));
            if (capture != 0) Captured.Remove(capture);
            if (byteCapture)
            {
                Uint8ArrayParameters.Add(capture);
                foreach (int symbol in constants.Keys) Captured.Remove(symbol);
                foreach (var (literal, hex) in literals) Uint8ArrayLiterals[literal] = hex;
            }
        }
    }
}
