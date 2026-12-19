using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    static int ReturnedClosureValue(Node function, Compiler c)
    {
        if (function.left == 0 || function.right != 0 || function.fourth != 0 || function.internal_continuation)
            return 0;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var body = N(function.left);
        if (body.kind != NodeKind.Block) return body.kind == NodeKind.Return && body.next == 0 ? body.left : 0;
        int statement = body.children;
        if (statement == 0) return 0;
        int last = statement;
        while (N(last).next != 0) last = N(last).next;
        if (N(last) is not { kind: NodeKind.Return, left: not 0, next: 0 }) return 0;
        for (; statement != last; statement = N(statement).next)
            if (N(statement).kind != NodeKind.Variable) return 0;
        return N(last).left;
    }

    void PlanReturnedRecordClosureCaptureCandidates(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Owner(int id)
        {
            for (; id != 0; id = Parents.at(id))
                if (N(id).kind == NodeKind.Function) return id;
            return 0;
        }

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        foreach (var factory in RootFunctions.Values)
        {
            if (Captured.Contains(factory.symbol) || WrittenFunctions.Contains(factory.symbol) ||
                ReturnedClosureFactories.ContainsKey(factory.symbol) || factory.internal_continuation) continue;
            int creation = ReturnedClosureValue(factory, c);
            if (creation == 0 || N(creation) is not
                { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } value ||
                get_symbol(value.symbol, c).function != value.left ||
                N(value.left) is not { kind: NodeKind.Function, symbol: not 0, type: not 0 } closure ||
                get_type(closure.type, c).kind != TypeKind.Number) continue;

            int factoryBody = get_symbol(factory.symbol, c).function;
            var captureSymbols = names.Where(group => group.Any(read => Owner(read) == value.left) &&
                declarations[group.Key].Any(entry => Owner(entry.Key) == factoryBody &&
                    entry.Value.Storage.type != 0 && get_type(entry.Value.Storage.type, c).kind == TypeKind.Shape))
                .Select(group => group.Key).ToArray();
            if (captureSymbols.Length != 1 || declarations[captureSymbols[0]].Count() != 1) continue;
            int captureSymbol = captureSymbols[0];
            var (declaration, binding) = declarations[captureSymbol].Single();
            bool captureSource = binding.IsParameter
                ? !binding.Source.constant && OrdinaryForwardingParameter(binding.Source)
                : !binding.IsVar && binding.Source is { kind: NodeKind.Variable, constant: true, left: not 0,
                    right: 0, third: 0, fourth: 0 } && TopLevelVariable(declaration, factoryBody, factory.left);
            if (!captureSource) continue;

            bool closedCapture = names[captureSymbol].Any(read => Owner(read) == value.left) &&
                names[captureSymbol].All(read =>
            {
                int parent = Parents.at(read);
                if (Owner(read) != value.left || N(parent) is not
                    { kind: NodeKind.Property, left: var receiver, right: 0, third: 0, fourth: 0, children: 0 } ||
                    receiver != read) return false;
                int assignment = Parents.at(parent);
                return N(assignment) is not { kind: NodeKind.Assign, left: var target } || target != parent;
            });
            if (!closedCapture) continue;
            if (binding.IsParameter) ReturnedClosureRecordCaptureCandidates.Add(captureSymbol);
            ReturnedClosureRecordCaptures.Add(factory.symbol, captureSymbol);
        }

        bool TopLevelVariable(int declaration, int function, int body)
        {
            if (Owner(declaration) != function) return false;
            int statement = declaration;
            while (statement != 0 && Parents.at(statement) != body) statement = Parents.at(statement);
            return statement != 0 && Parents.at(statement) == body && N(statement).kind == NodeKind.Variable;
        }
    }

    void PlanReturnedRecordClosures(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Owner(int id)
        {
            for (; id != 0; id = Parents.at(id))
                if (N(id).kind == NodeKind.Function) return id;
            return 0;
        }

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var functions = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        bool NumericParameter(Node parameter) => parameter.kind == NodeKind.Variable && parameter.type != 0 &&
            OrdinaryForwardingParameter(parameter) && get_type(parameter.type, c).kind == TypeKind.Number;
        bool DirectCall(int call, int target)
        {
            if (call == 0 || N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } node || node.left != target)
                return false;
            for (int argument = node.children; argument != 0; argument = N(argument).next)
                if (N(argument).kind == NodeKind.Spread) return false;
            return true;
        }
        bool CaptureUsesStayInClosure(int symbol, int closure)
        {
            foreach (int read in names[symbol])
            {
                int parent = Parents.at(read);
                if (parent == 0 || N(parent) is not { kind: NodeKind.Property, left: var receiver } ||
                    receiver != read) return false;
                int owner = Owner(read);
                if (owner == 0 || N(owner).symbol != closure) return false;
                int write = Parents.at(parent);
                if (N(write) is { kind: NodeKind.Assign, left: var target } && target == parent) return false;
            }
            return true;
        }

        MlirPlainClasses.Field[] CapturedRecordLayout(int symbol)
        {
            if (PlainClasses.LocalInstances.TryGetValue(symbol, out var localLayout)) return localLayout;
            if (!Declarations.TryGetValue(symbol, out var binding) ||
                binding.Source is not { kind: NodeKind.Variable, left: not 0 }) return null;
            var initializer = N(binding.Source.left);
            if (initializer is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } ||
                N(initializer.left) is not { kind: NodeKind.Name, symbol: not 0 } callee) return null;
            int factory = callee.symbol;
            if (ModuleFunctionAliases.TryGetValue(factory, out var alias)) factory = alias.symbol;
            return PlainClasses.RecordResults.GetValueOrDefault(factory);
        }

        string LiteralBytes(int id)
        {
            var escaped = new StringBuilder();
            for (int i = 0; i < text_size(id, c); i++) escaped.Append('\\').Append(text_byte(id, i, c).ToString("X2"));
            return escaped.ToString();
        }
        string CaptureRecordType(MlirPlainClasses.Field[] layout)
        {
            if (PlainClasses.LinkedClassLayouts.TryGetValue(layout, out int linkedClass))
                return MlirPlainClasses.LinkedClassStorage(linkedClass);
            if (layout.Any(field => field.MethodSymbol != 0 || field.Nested != null || field.Alternative != null ||
                field.CallbackSignature.symbol != 0 || field.StoredClosure != 0 || field.RowLayout != null ||
                field.ArraySlot != 0 || field.Optional || field.OwnKeyFlag != 0 ||
                field.Storage is not ("f64" or "!tsnet.number" or "i1" or "!tsnet.optional_boolean" or
                    "!tsnet.string" or "!tsnet.optional_string"))) return null;
            return "!tsnet.clr_record<{" + string.Join(", ", layout.Where(field => field.MethodSymbol == 0)
                .OrderBy(field => field.Name).Select(field => $"\"{LiteralBytes(field.Name)}\" = {field.Storage}")) + "}>";
        }

        foreach (var factory in RootFunctions.Values)
        {
            if (ReturnedClosureFactories.ContainsKey(factory.symbol) || factory.internal_continuation ||
                !ReturnedClosureRecordCaptures.TryGetValue(factory.symbol, out int captureSymbol)) continue;
            var layout = CapturedRecordLayout(captureSymbol);
            if (layout == null) continue;
            int creation = ReturnedClosureValue(factory, c);
            if (creation == 0 || N(creation) is not
                { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } value ||
                functions[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                N(value.left) is not { kind: NodeKind.Function, symbol: not 0, type: not 0 } closure ||
                get_type(closure.type, c).kind != TypeKind.Number ||
                get_symbol(value.symbol, c).function != value.left ||
                !CaptureUsesStayInClosure(captureSymbol, closure.symbol)) continue;

            int expression = MlirPlainClasses.SoleReturn(closure, c);
            if (expression == 0) continue;
            var closureParameters = new List<int>();
            bool validClosureParameters = true;
            for (int id = closure.children; id != 0; id = N(id).next)
            {
                var parameter = N(id);
                if (!NumericParameter(parameter))
                {
                    validClosureParameters = false;
                    break;
                }
                closureParameters.Add(parameter.symbol);
            }
            if (!validClosureParameters) continue;

            int captureRead = 0;
            var capturedNumberWrites = new Dictionary<int, MlirPlainClasses.Field>();
            bool RecordNumberUse(int id)
            {
                var update = N(id);
                if (update is { kind: NodeKind.Update, token: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    (is_text(get_token(update.token, c).text, text_increment, c) ||
                        is_text(get_token(update.token, c).text, text_decrement, c)))
                {
                    var target = N(update.left);
                    if (target is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } updateProperty &&
                        N(updateProperty.left) is { kind: NodeKind.Name } updateReceiver && updateReceiver.symbol == captureSymbol)
                    {
                        var matchingFields = layout.Where(field => field.Name == updateProperty.name).Take(2).ToArray();
                        if (matchingFields.Length == 1 && matchingFields[0].Storage is "f64" or "!tsnet.number")
                        {
                            captureRead = updateProperty.left;
                            capturedNumberWrites[id] = matchingFields[0];
                            return true;
                        }
                    }
                    return false;
                }
                if (N(id) is { kind: NodeKind.Property, left: not 0 } property &&
                    N(property.left) is { kind: NodeKind.Name } receiver && receiver.symbol == captureSymbol &&
                    PlainClasses.Reads.TryGetValue(id, out var field) && field.Storage == "f64")
                {
                    captureRead = property.left;
                    return true;
                }
                if (N(id) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: 0 } call ||
                    N(call.left) is not { kind: NodeKind.Property, left: not 0 } member ||
                    N(member.left) is not { kind: NodeKind.Name } instance || instance.symbol != captureSymbol) return false;
                int method = PlainClasses.Calls.GetValueOrDefault(id);
                if (method == 0)
                {
                    var closureObjects = PlainClasses.ClosureObjects.Values.Where(value =>
                        ReferenceEquals(value.Layout, layout)).Take(2).ToArray();
                    if (closureObjects.Length == 1 && closureObjects[0].Methods != null &&
                        closureObjects[0].Methods.TryGetValue(member.name, out var implementation))
                        method = implementation.symbol;
                    if (method == 0 || PlainClasses.Calls.TryGetValue(id, out int existing) && existing != method)
                        return false;
                }
                if (!PlainClasses.ClosureMethods.TryGetValue(method, out var owner) ||
                    !ReferenceEquals(owner.Layout, layout) ||
                    get_type(N(get_symbol(method, c).function).type, c).kind != TypeKind.Number ||
                    N(get_symbol(method, c).function).children != 0) return false;
                PlainClasses.Calls.TryAdd(id, method);
                captureRead = member.left;
                return true;
            }
            int budget = 64;
            if (!scalar_numeric_expression(expression, id => RecordNumberUse(id) ||
                N(id) is { kind: NodeKind.Name } name && closureParameters.Contains(name.symbol), c, ref budget) || captureRead == 0)
                continue;
            string captureStorage = CaptureRecordType(layout);
            if (captureStorage == null) continue;

            var calls = new List<int>();
            var bindings = new List<int>();
            bool CollectUses(int reference)
            {
                int call = Parents.at(reference);
                if (!DirectCall(call, reference)) return false;
                int consumer = Parents.at(call);
                if (DirectCall(consumer, call))
                {
                    calls.Add(consumer);
                    return true;
                }
                if (!Declarations.TryGetValue(consumer, out var binding) || binding.IsVar || binding.IsParameter ||
                    binding.Source.kind != NodeKind.Variable || binding.Source.left != call || binding.Source.fourth != 0 ||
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

            if (capturedNumberWrites.Any(write => PlainClasses.Writes.TryGetValue(write.Key, out var existing) &&
                    !ReferenceEquals(existing, write.Value))) continue;
            foreach (var (write, field) in capturedNumberWrites) PlainClasses.Writes.TryAdd(write, field);

            ReturnedClosureFactories.Add(factory.symbol, closure.symbol);
            foreach (int binding in bindings) ReturnedClosureBindings.Add(binding, closure.symbol);
            foreach (int call in calls) ReturnedClosureCalls.Add(call, closure.symbol);
            TypedClosures.Add(closure.symbol, new(expression, captureRead, closureParameters.FirstOrDefault(),
                DirectCalls: true, RecordCaptureStorage: captureStorage,
                AdditionalParameters: closureParameters.Skip(1).ToArray()));
            Captured.Remove(captureSymbol);
        }
    }
}
