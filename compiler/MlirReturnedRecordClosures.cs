using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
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
        foreach (var factory in RootFunctions.Values)
        {
            if (Captured.Contains(factory.symbol) || WrittenFunctions.Contains(factory.symbol) ||
                ReturnedClosureFactories.ContainsKey(factory.symbol) || factory.children == 0 ||
                factory.internal_continuation ||
                N(factory.children) is not { next: 0, type: not 0 } parameter ||
                get_type(parameter.type, c).kind != TypeKind.Shape || !OrdinaryForwardingParameter(parameter)) continue;
            int creation = MlirPlainClasses.SoleReturn(factory, c);
            if (creation == 0 || N(creation) is not
                { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } value ||
                get_symbol(value.symbol, c).function != value.left ||
                N(value.left) is not { kind: NodeKind.Function, symbol: not 0, type: not 0 } closure ||
                get_type(closure.type, c).kind != TypeKind.Number ||
                !names[parameter.symbol].Any(read => Owner(read) == value.left)) continue;

            bool closedCapture = names[parameter.symbol].All(read =>
            {
                int parent = Parents.at(read);
                if (Owner(read) != value.left || N(parent) is not
                    { kind: NodeKind.Property, left: var receiver, right: 0, third: 0, fourth: 0, children: 0 } ||
                    receiver != read) return false;
                int assignment = Parents.at(parent);
                return N(assignment) is not { kind: NodeKind.Assign, left: var target } || target != parent;
            });
            if (closedCapture) ReturnedClosureRecordCaptureCandidates.Add(parameter.symbol);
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
            if (ReturnedClosureFactories.ContainsKey(factory.symbol) || factory.children == 0 ||
                factory.internal_continuation ||
                N(factory.children) is not { next: 0, type: not 0 } captureParameter ||
                !ReturnedClosureRecordCaptureCandidates.Contains(captureParameter.symbol) ||
                !PlainClasses.LocalInstances.TryGetValue(captureParameter.symbol, out var layout)) continue;
            int creation = MlirPlainClasses.SoleReturn(factory, c);
            if (creation == 0 || N(creation) is not
                { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } value ||
                functions[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                N(value.left) is not { kind: NodeKind.Function, symbol: not 0, type: not 0 } closure ||
                get_type(closure.type, c).kind != TypeKind.Number ||
                get_symbol(value.symbol, c).function != value.left ||
                !CaptureUsesStayInClosure(captureParameter.symbol, closure.symbol)) continue;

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
            bool RecordNumberRead(int id)
            {
                if (N(id) is not { kind: NodeKind.Property, left: not 0 } property ||
                    N(property.left) is not { kind: NodeKind.Name } receiver || receiver.symbol != captureParameter.symbol ||
                    !PlainClasses.Reads.TryGetValue(id, out var field) || field.Storage != "f64") return false;
                captureRead = property.left;
                return true;
            }
            int budget = 64;
            if (!scalar_numeric_expression(expression, id => RecordNumberRead(id) ||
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

            ReturnedClosureFactories.Add(factory.symbol, closure.symbol);
            foreach (int binding in bindings) ReturnedClosureBindings.Add(binding, closure.symbol);
            foreach (int call in calls) ReturnedClosureCalls.Add(call, closure.symbol);
            TypedClosures.Add(closure.symbol, new(expression, captureRead, closureParameters.FirstOrDefault(),
                DirectCalls: true, RecordCaptureStorage: captureStorage,
                AdditionalParameters: closureParameters.Skip(1).ToArray()));
            Captured.Remove(captureParameter.symbol);
        }
    }
}
