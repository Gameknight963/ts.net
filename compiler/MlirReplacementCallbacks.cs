using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, Node> ReplacementCallbacks = [];
    internal readonly Dictionary<int, string> RegexCallbackScalars = [];
    internal readonly HashSet<int> RegexCallbackParameters = [];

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

        bool IsStringCallback(int arrow, out Node function, out int arity)
        {
            int functionId = N(arrow).left;
            function = N(functionId);
            arity = 0;
            if (Parent(functionId) != arrow || incoming[functionId] != 1 ||
                function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0, internal_continuation: false } ||
                !StringType(function) || PlainClasses.ClosureMethods.ContainsKey(function.symbol)) return false;
            for (int id = function.children; id != 0; id = N(id).next)
            {
                var parameter = N(id);
                if (arity == 3 || parameter.constant || !OrdinaryForwardingParameter(parameter) ||
                    parameter.type == 0) return false;
                var kind = get_type(parameter.type, c).kind;
                var expected = arity == 1 ? TypeKind.Number : TypeKind.String;
                if (kind != expected && !(arity != 0 && kind is TypeKind.Any or TypeKind.Unknown)) return false;
                if (arity != 0 && !SafeScalarUses(parameter.symbol, number: arity == 1)) return false;
                arity++;
            }
            return arity != 0;
        }

        int ConstInitializer(Node reference)
        {
            if (reference.kind != NodeKind.Name || declarations[reference.symbol].Count() != 1) return 0;
            var binding = declarations[reference.symbol].Single().Value;
            return !binding.IsVar && !binding.IsParameter && binding.Source is
                { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } ? binding.Source.left : 0;
        }

        bool CaptureFreePattern(int id)
        {
            // Resolve only immutable references to the exact literal, not
            // arbitrary expressions with the same record layout.
            var visited = new HashSet<int>();
            while (id != 0 && visited.Add(id))
            {
                var node = N(id);
                if (RegExpConstructions.Contains(id))
                {
                    var pattern = N(node.children);
                    if (pattern.kind != NodeKind.String) return false;
                    int text = get_token(pattern.token, c).text;
                    for (int i = 0; i < text_size(text, c); i++)
                        if (text_byte(text, i, c) == '(') return false;
                    return true;
                }
                if (PlainClasses.Reads.TryGetValue(id, out var field) && field.Storage == RegExpStorage)
                {
                    int literal = ConstInitializer(N(node.left));
                    if (!PlainClasses.RecordLiterals.TryGetValue(literal, out var fields) ||
                        PlainClasses.RecordInitializers.TryGetValue(literal, out var steps) &&
                            steps.Any(step => step.SpreadSource != 0)) return false;
                    var matching = fields.Where(candidate => candidate.Name == field.Name).ToArray();
                    if (matching.Length != 1) return false;
                    id = matching[0].Initializer;
                }
                else id = ConstInitializer(node);
            }
            return false;
        }

        bool SupportsReplacementAt(int use, int arity) =>
            IsReplacementOperand(use) && (arity == 1 || CaptureFreePattern(N(Parent(use)).children));

        void RecordScalars(Node callback, int arity)
        {
            for (int id = callback.children; id != 0; id = N(id).next)
                RegexCallbackParameters.Add(N(id).symbol);
            if (arity == 1) return;
            var offset = N(N(callback.children).next);
            RegexCallbackScalars.Add(offset.symbol, "f64");
            if (arity == 3) RegexCallbackScalars.Add(N(offset.next).symbol, "!tsnet.string");

            int function = get_symbol(callback.symbol, c).function;
            foreach (var (declaration, binding) in Declarations)
            {
                var local = binding.Source;
                if (binding.IsVar || binding.IsParameter || Captured.Contains(local.symbol) ||
                    declarations[local.symbol].Count() != 1 || Owner(declaration) != function ||
                    local is not { kind: NodeKind.Variable, type: not 0, left: not 0, right: 0, third: 0, fourth: 0 } ||
                    get_type(local.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                    N(local.left) is not { kind: NodeKind.Name } initializer ||
                    !RegexCallbackScalars.TryGetValue(initializer.symbol, out string storage)) continue;
                if (SafeScalarUses(local.symbol, number: storage == "f64"))
                    RegexCallbackScalars.Add(local.symbol, storage);
            }
        }

        bool SafeScalarUses(int symbol, bool number) => !Captured.Contains(symbol) &&
            names[symbol].All(read => incoming[read] == 1 &&
                (MlirPlainClasses.ReadOnlyUse(read, c, Parents) || number && IsCounterUpdate(read)));

        bool IsCounterUpdate(int read)
        {
            int parent = Parent(read);
            var update = N(parent);
            return parent != 0 && incoming[parent] == 1 && update is
                { kind: NodeKind.Update, right: 0, third: 0, fourth: 0, children: 0 } && update.left == read &&
                (Text(get_token(update.token, c).text, "++") || Text(get_token(update.token, c).text, "--"));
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
                TypedCallbackBindings.ContainsKey(source.symbol) || !IsStringCallback(id, out var callback, out int arity) ||
                TypedCallbackTargets.Contains(callback.symbol) || TypedClosures.ContainsKey(callback.symbol) ||
                LoopClosureSnapshots.ContainsKey(callback.symbol)) continue;
            var uses = names[source.symbol].ToArray();
            if (uses.Length == 0 || !uses.All(use => SupportsReplacementAt(use, arity))) continue;

            RecordScalars(callback, arity);
            TypedCallbackBindings.Add(source.symbol, callback);
            TypedCallbackTargets.Add(callback.symbol);
            StaticCallbacks.Add(source.symbol);
            Captured.Remove(source.symbol);
            foreach (int use in uses) ReplacementCallbacks.Add(use, callback);
        }

        foreach (int id in arrows)
        {
            if (!IsStringCallback(id, out var function, out int arity) || !SupportsReplacementAt(id, arity)) continue;
            int invocation = Parent(id);
            int functionId = N(id).left;
            int owner = Owner(invocation);
            var fields = FindCaptures(invocation, owner, functionId);
            if (fields == null) continue;
            RecordScalars(function, arity);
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
