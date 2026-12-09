using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, Node> ReplacementCallbacks = [];

    void PlanReplacementCallbacks(Compiler c)
    {
        if (RegExpConstructions.Count == 0) return;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }
        bool Text(int id, string value) => is_text(id, value, c);
        bool StringType(Node node) => node.type != 0 && get_type(node.type, c).kind == TypeKind.String;

        var nodes = Enumerable.Range(1, c.node_store.count());
        var arrows = nodes.Where(id => N(id) is { kind: NodeKind.FunctionValue, left: not 0 } node &&
            Text(get_token(node.token, c).text, "arrow function")).ToArray();
        if (arrows.Length == 0) return;
        var names = nodes.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => Text(N(id).name, "eval"))) return;
        var namesByOwner = names.SelectMany(group => group).ToLookup(Owner);
        var declarations = Declarations.ToLookup(pair => pair.Value.Storage.symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var selected = new Dictionary<int, MlirPlainClasses.ClosureObject>();

        bool IsReplacementOperand(int id)
        {
            var call = N(Parent(id));
            return incoming[id] == 1 &&
                call is { kind: NodeKind.Call, children: not 0, right: 0, third: 0, fourth: 0 } &&
                N(call.children).next == id && N(call.left) is
                    { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } member &&
                Text(member.name, "replace") && StringType(N(member.left));
        }

        bool IsStringCallback(int arrow, out Node function)
        {
            int functionId = N(arrow).left;
            function = N(functionId);
            var parameter = N(function.children);
            return Parent(functionId) == arrow && incoming[functionId] == 1 &&
                function is { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0, internal_continuation: false } &&
                StringType(function) && parameter is { kind: NodeKind.Variable, next: 0, constant: false } &&
                OrdinaryForwardingParameter(parameter) && StringType(parameter) &&
                !PlainClasses.ClosureMethods.ContainsKey(function.symbol);
        }

        var moduleDeclarations = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        foreach (int id in arrows)
        {
            int declaration = Parent(id);
            if (!moduleDeclarations.Contains(declaration)) continue;
            var source = N(declaration);
            if (source is not { constant: true, right: 0, third: 0, fourth: 0 } || source.left != id ||
                incoming[id] != 1 || !c.ModuleLocalArrowBindings.Contains(source.symbol) ||
                declarations[source.symbol].Count() != 1 || ModuleArrows.ContainsKey(source.symbol) ||
                TypedCallbackBindings.ContainsKey(source.symbol) || !IsStringCallback(id, out var callback) ||
                TypedCallbackTargets.Contains(callback.symbol) || TypedClosures.ContainsKey(callback.symbol) ||
                LoopClosureSnapshots.ContainsKey(callback.symbol)) continue;
            var uses = names[source.symbol].ToArray();
            if (uses.Length == 0 || !uses.All(IsReplacementOperand)) continue;

            TypedCallbackBindings.Add(source.symbol, callback);
            TypedCallbackTargets.Add(callback.symbol);
            StaticCallbacks.Add(source.symbol);
            Captured.Remove(source.symbol);
            foreach (int use in uses) ReplacementCallbacks.Add(use, callback);
        }

        foreach (int id in arrows)
        {
            if (!IsReplacementOperand(id) || !IsStringCallback(id, out var function)) continue;
            int invocation = Parent(id);
            int functionId = N(id).left;
            int owner = Owner(invocation);
            var fields = FindCaptures(invocation, owner, functionId);
            if (fields == null) continue;
            var closure = new MlirPlainClasses.ClosureObject(null, fields, fields.Values.ToArray());
            ReplacementCallbacks.Add(id, function);
            PlainClasses.Methods.Add(function.symbol);
            if (fields.Count != 0) PlainClasses.ClosureMethods.Add(function.symbol, closure);
            selected.Add(functionId, closure);
        }

        foreach (int symbol in selected.Values.SelectMany(closure => closure.State.Keys).Distinct())
        {
            int owner = Owner(declarations[symbol].Single().Key);
            if (names[symbol].All(read => Owner(read) == owner ||
                selected.TryGetValue(Owner(read), out var closure) && closure.State.ContainsKey(symbol)))
                Captured.Remove(symbol);
        }

        Dictionary<int, MlirPlainClasses.Field> FindCaptures(int call, int owner, int function)
        {
            var fields = new Dictionary<int, MlirPlainClasses.Field>();
            var fieldNames = new HashSet<int>();
            foreach (int symbol in namesByOwner[function].Select(id => N(id).symbol).Distinct())
            {
                var definitions = declarations[symbol];
                if (definitions.Count() == 0) continue;
                if (definitions.Count() != 1) return null;
                var (declaration, binding) = definitions.Single();
                int bindingOwner = Owner(declaration);
                if (bindingOwner == function || bindingOwner == 0 && binding.Scope == 0) continue;
                if (owner == 0 || bindingOwner != owner || binding.IsVar || binding.Storage.type == 0 ||
                    !names[symbol].All(read => incoming[read] == 1 &&
                        MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true))) return null;
                if (binding.IsParameter)
                {
                    int body = N(owner).left;
                    int parent = Parent(call);
                    while (parent != 0 && parent != body && parent != owner) parent = Parent(parent);
                    if (parent != body || !OrdinaryForwardingParameter(binding.Source) ||
                        N(owner).fourth == declaration || N(N(owner).fourth).name != 0) return null;
                }
                else if (binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0,
                    right: 0, third: 0, fourth: 0 } || !BindingPrecedes(declaration, call, incoming, c)) return null;

                string storage = get_type(binding.Storage.type, c).kind switch
                {
                    TypeKind.Number => "!tsnet.number",
                    TypeKind.Boolean => "!tsnet.optional_boolean",
                    TypeKind.String => "!tsnet.optional_string",
                    _ => null
                };
                int name = get_symbol(symbol, c).name;
                if (storage == null || name == 0 || !fieldNames.Add(name)) return null;
                fields.Add(symbol, new(name, 0, storage));
            }
            return fields;
        }
    }
}
