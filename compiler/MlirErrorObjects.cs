using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string ErrorStorage = "!tsnet.error";
    internal readonly HashSet<int> ErrorValues = [];
    internal readonly HashSet<int> ErrorBindings = [];
    internal readonly HashSet<int> ErrorResults = [];

    void PlanErrorObjects(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var constructors = ids.Where(id => IsPlainErrorConstruction(N(id), c)).ToArray();
        if (constructors.Length == 0) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var calls = MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming)
            .Concat(LocalArrowFunctions.Values.Select(arrow => arrow.Sites))
            .GroupBy(group => group.Function.symbol).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Calls);
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(EnclosingFunction);
        var pending = new Queue<int>(constructors);
        var waiting = new HashSet<int>();
        var returnCandidates = new Dictionary<int, int[]>();
        var declarationCounts = Declarations.Values.ToLookup(binding => binding.Storage.symbol);

        // Error is structural in TypeScript. Only a known allocation, or a
        // binding or closed return fed entirely by such allocations, has this ABI.
        while (true)
        {
            while (pending.TryDequeue(out int id))
            {
                if (incoming[id] != 1 || !ErrorValues.Add(id)) continue;
                int parent = Parents.at(id);
                var use = N(parent);
                if (use is { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } &&
                    use.left == id && Declarations.TryGetValue(parent, out var binding) &&
                    !binding.IsVar && !binding.IsParameter && declarationCounts[use.symbol].Count() == 1 &&
                    (binding.Scope != 0 || module.Contains(parent)) &&
                    (!Captured.Contains(use.symbol) || module.Contains(parent)) &&
                    names[use.symbol].All(read => MlirPlainClasses.ReadOnlyUse(read, c, Parents)))
                {
                    if (ErrorBindings.Add(use.symbol))
                        foreach (int read in names[use.symbol]) pending.Enqueue(read);
                }
                else if (use.kind == NodeKind.Return && use.left == id)
                {
                    int function = EnclosingFunction(parent);
                    if (function == 0 || !calls.ContainsKey(N(function).symbol) ||
                        returnCandidates.ContainsKey(function) ||
                        !MlirPlainClasses.AlwaysReturnsOrThrows(N(function).left, c)) continue;
                    var sites = returns[function].Select(site => N(site).left).ToArray();
                    if (sites.Contains(0)) continue;
                    returnCandidates.Add(function, sites);
                    waiting.Add(function);
                }
            }
            foreach (int function in waiting.Where(id => returnCandidates[id].All(ErrorValues.Contains)).ToArray())
            {
                int symbol = N(function).symbol;
                ErrorResults.Add(symbol);
                waiting.Remove(function);
                foreach (int call in calls[symbol]) pending.Enqueue(call);
            }
            if (pending.Count == 0) break;
        }

        int EnclosingFunction(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }
    }

    internal static bool IsPlainErrorConstruction(Node node, Compiler c)
    {
        if (node is not { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0 }) return false;
        var target = get_node(node.left, c);
        return target.kind == NodeKind.BuiltinError && is_text(get_token(target.token, c).text, "Error", c) &&
            (node.children == 0 || get_node(node.children, c) is { kind: not NodeKind.Spread, next: 0 });
    }
}

internal sealed partial class MlirFrontend
{
    const string ErrorStorage = MlirCapturePlan.ErrorStorage;

    void DeclareTypedErrors()
    {
        if (captures.ErrorValues.Count == 0) return;
        module.AppendLine($"  func.func private @__tsnet_typed_error(!tsnet.string, i1) -> {ErrorStorage}");
        module.AppendLine($"  func.func private @__tsnet_error_message({ErrorStorage}) -> !tsnet.string");
        module.AppendLine($"  func.func private @__tsnet_error_equal({ErrorStorage}, {ErrorStorage}) -> i1");
    }

    static void BindTypedErrors(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_typed_error", new("Tsnet.Runtime", "", "TypedError", "Create"));
        bindings.Add("__tsnet_error_message", new("Tsnet.Runtime", "", "TypedError", "ReadMessage"));
        bindings.Add("__tsnet_error_equal", new("Tsnet.Runtime", "", "TypedError", "Equal"));
    }

    sealed partial class Body
    {
        Value ConstructTypedError(Node construct)
        {
            int argument = construct.children;
            if (argument == 0 || N(argument).kind == NodeKind.Undefined)
            {
                if (argument != 0 && N(argument).left != 0) Expression(N(argument).left);
                return Call("__tsnet_typed_error", ErrorStorage, Text(""), Boolean(false));
            }
            var message = Expression(argument);
            if (message.Type != "!tsnet.string")
                throw RejectTyped(construct, "Error message coercion needs the compatibility runtime");
            return Call("__tsnet_typed_error", ErrorStorage, message, Defined(message));
        }
    }
}
