using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, int> RecordClosureCalls = [];

    sealed record RecordClosure(Node Factory, Node Function, int Creation,
        int[] State, int[] Bindings, int[] Calls, int[] StoredValues,
        int FactoryBinding, LocalArrow DirectFactory);

    Dictionary<int, RecordClosure> FindRecordClosures(Compiler c,
        MlirPlainClasses.RootCallSites[] roots, ILookup<int, int> names, ILookup<int, int> functionValues,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, HashSet<int> module, int[] incoming,
        Dictionary<int, int> localFactories = null)
    {
        bool mutableScalars = localFactories != null;
        var closures = new Dictionary<int, RecordClosure>();
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => id == 0 ? 0 : Parents.at(id);
        IEnumerable<int> List(int id)
        {
            for (; id != 0; id = N(id).next) yield return id;
        }
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }
        var namesByOwner = localFactories is { Count: > 0 }
            ? names.SelectMany(group => group).ToLookup(Owner) : null;

        foreach (var factorySites in roots)
        {
            var (factory, sites, _) = factorySites;
            if (N(factory.left) is not { kind: NodeKind.Block } body ||
                PlainClasses.RecordResults.ContainsKey(factory.symbol) || declarations.Contains(factory.symbol)) continue;
            var statements = List(body.children).ToArray();
            if (statements.Length == 0 || !statements.Take(statements.Length - 1).All(id =>
                LocalDeclaration(id) && (mutableScalars || N(id).constant))) continue;
            var exit = N(statements[^1]);
            int creation = exit.left;
            if (exit.kind != NodeKind.Return || N(creation) is not { kind: NodeKind.FunctionValue, left: not 0,
                    right: 0, third: 0, fourth: 0, children: 0, constant: false } value || incoming[creation] != 1 ||
                functionValues[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                value.left != get_symbol(value.symbol, c).function || Parent(value.left) != creation) continue;
            var function = N(value.left);
            var parameters = List(function.children).Select(N).ToArray();
            if (function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0,
                    internal_continuation: false } || function.symbol != value.symbol ||
                PlainClasses.Methods.Contains(function.symbol) ||
                mutableScalars && (TypedClosures.ContainsKey(function.symbol) ||
                    function.type == 0 || ScalarClosureStorage(function, c) == null ||
                    !is_text(get_token(value.token, c).text, "arrow function", c)) ||
                parameters.Any(p => !OrdinaryForwardingParameter(p) || p.type == 0 ||
                    ScalarClosureStorage(p, c) == null && (!mutableScalars || !ReadOnlyRowParameter(p)))) continue;

            int factoryId = get_symbol(factory.symbol, c).function;
            var state = List(factory.children).Concat(statements.Take(statements.Length - 1))
                .Where(id => Captured.Contains(N(id).symbol)).ToArray();
            if (state.Length == 0 || state.Select(id => N(id).name).Distinct().Count() != state.Length ||
                mutableScalars && (!state.Any(id => LocalDeclaration(id) && !N(id).constant) ||
                    !state.All(id => ScalarClosureStorage(N(id), c) != null)) ||
                !state.All(ValidCapture)) continue;

            int factoryDeclaration = localFactories?.GetValueOrDefault(factory.symbol) ?? 0;
            LocalArrow directFactory = null;
            if (factoryDeclaration != 0)
            {
                int outer = Owner(factoryDeclaration);
                if (!sites.All(call => Follows(factoryDeclaration, call))) continue;
                var oldCaptures = LocalArrowFunctions.GetValueOrDefault(factory.symbol)?.Captures ?? [];
                var forwarded = new List<Node>(oldCaptures);
                var fields = new List<int>(state);
                bool valid = true;
                foreach (int symbol in namesByOwner[factoryId].Concat(namesByOwner[value.left])
                    .Select(read => N(read).symbol).Distinct())
                {
                    if (!Captured.Contains(symbol) || !declarations.Contains(symbol)) continue;
                    var group = declarations[symbol];
                    if (group.Count() != 1) { valid = false; break; }
                    var (id, declared) = group.Single();
                    if (Owner(id) != outer) continue;
                    if (declared.IsVar || ScalarClosureStorage(declared.Storage, c) == null ||
                        (declared.IsParameter ? !OrdinaryForwardingParameter(declared.Source) :
                            !declared.Source.constant || !LocalDeclaration(id) || !sites.All(call => Follows(id, call))) ||
                        names[symbol].Any(read => incoming[read] != 1 || WritesBinding(read, allowWrite: false) ||
                            !declared.IsParameter && Owner(read) == outer && !Follows(id, read) ||
                            Owner(read) != outer && Owner(read) != factoryId && Owner(read) != value.left))
                    {
                        valid = false;
                        break;
                    }
                    if (forwarded.All(binding => binding.symbol != symbol)) forwarded.Add(declared.Storage);
                    if (names[symbol].Any(read => Owner(read) == value.left)) fields.Add(id);
                }
                if (!valid || fields.Select(id => N(id).name).Distinct().Count() != fields.Count) continue;
                state = fields.ToArray();
                directFactory = new(factorySites, forwarded.ToArray());
            }

            var calls = new HashSet<int>();
            var bindings = new HashSet<int>();
            var storedValues = new HashSet<int>();
            var uses = new Queue<int>(sites);
            bool closed = true;
            while (uses.TryDequeue(out int id))
            {
                int parent = Parent(id);
                var consumer = N(parent);
                if (incoming[id] != 1 || consumer.left != id) { closed = false; break; }
                if (consumer is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } && incoming[parent] == 1)
                {
                    var actuals = List(consumer.children).Select(N).ToArray();
                    if (actuals.Length != parameters.Length || actuals.Any(arg => arg.kind == NodeKind.Spread) ||
                        !calls.Add(parent)) { closed = false; break; }
                    continue;
                }
                if (!mutableScalars && consumer.kind == NodeKind.Property && N(Parent(parent)).kind == NodeKind.Object &&
                    incoming[parent] == 1 && storedValues.Add(id)) continue;
                if (!consumer.constant || !LocalDeclaration(parent) || !bindings.Add(parent) ||
                    PlainClasses.Instances.ContainsKey(consumer.symbol) || PlainClasses.LocalInstances.ContainsKey(consumer.symbol))
                { closed = false; break; }
                var binding = Declarations[parent];
                if (!module.Contains(parent) && (binding.Scope == 0 || Captured.Contains(consumer.symbol) ||
                    !names[consumer.symbol].All(read => Follows(parent, read)))) { closed = false; break; }
                foreach (int read in names[consumer.symbol]) uses.Enqueue(read);
            }
            if (closed && (calls.Count != 0 || storedValues.Count != 0))
                closures.Add(function.symbol, new(factory, function, creation,
                    state, bindings.ToArray(), calls.ToArray(), storedValues.ToArray(),
                    N(factoryDeclaration).symbol, directFactory));

            bool ValidCapture(int id)
            {
                var binding = N(id);
                if (binding.name == 0 || declarations[binding.symbol].Count() != 1) return false;
                bool parameter = Declarations.TryGetValue(id, out var declaration) && declaration.IsParameter;
                bool usedByClosure = false;
                foreach (int read in names[binding.symbol])
                {
                    int scope = Owner(read);
                    bool allowWrite = mutableScalars && !parameter && !binding.constant && scope == value.left;
                    if (incoming[read] != 1 || WritesBinding(read, allowWrite)) return false;
                    if (scope == value.left) usedByClosure = true;
                    else if (scope != factoryId || !parameter && !Follows(id, read)) return false;
                }
                return usedByClosure;
            }

            bool ReadOnlyRowParameter(Node parameter) =>
                HasStringArrayElements(parameter, c) && declarations[parameter.symbol].Count() == 1 &&
                !Captured.Contains(parameter.symbol) && !TypedArrayBindings.ContainsKey(parameter.symbol) &&
                names[parameter.symbol].All(read =>
                {
                    var use = N(Parent(read));
                    return incoming[read] == 1 && Owner(read) == value.left && use.left == read &&
                        (use.kind == NodeKind.Index && N(use.right).type != 0 &&
                            get_type(N(use.right).type, c).kind == TypeKind.Number ||
                         use.kind == NodeKind.Property && is_text(use.name, "length", c)) &&
                        MlirPlainClasses.ReadOnlyUse(read, c, Parents);
                });
        }
        return closures;

        bool LocalDeclaration(int id) => N(id) is { kind: NodeKind.Variable, left: not 0,
                right: 0, third: 0, fourth: 0 } node && declarations[node.symbol].Count() == 1 &&
            Declarations.TryGetValue(id, out var binding) && !binding.IsVar && !binding.IsParameter;

        bool Follows(int declaration, int read)
        {
            int block = Parent(declaration);
            if (N(block).kind != NodeKind.Block || incoming[block] != 1 ||
                incoming[declaration] != 1 || Owner(declaration) != Owner(read)) return false;
            int statement = read;
            while (statement != 0 && Parent(statement) != block)
            {
                if (incoming[statement] != 1) return false;
                statement = Parent(statement);
            }
            return statement != 0 && incoming[statement] == 1 && List(N(declaration).next).Contains(statement);
        }

        bool WritesBinding(int read, bool allowWrite)
        {
            bool bindingTarget = true;
            for (int child = read, outer = Parent(read); outer != 0; child = outer, outer = Parent(outer))
            {
                var node = N(outer);
                if (node.kind == NodeKind.Function) break;
                if (node.kind is NodeKind.Property or NodeKind.Index) bindingTarget = false;
                if (node.kind == NodeKind.Destructure || bindingTarget && node.left == child &&
                    (node.kind is NodeKind.ForOf or NodeKind.ForIn ||
                        !allowWrite && node.kind is (NodeKind.Assign or NodeKind.Update))) return true;
            }
            return false;
        }
    }

    static string ScalarClosureStorage(Node binding, Compiler c) => binding.type == 0 ? null :
        get_type(binding.type, c).kind switch
        {
            TypeKind.Number => "!tsnet.number",
            TypeKind.Boolean => "!tsnet.optional_boolean",
            TypeKind.String => "!tsnet.optional_string",
            _ => null
        };

    void PlanMutableReturnedClosures(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        bool HasMutableState(Node factory) => factory.left != 0 && N(factory.left).kind == NodeKind.Block &&
            HasCapturedLocal(N(factory.left).children);
        bool HasCapturedLocal(int statement)
        {
            for (; statement != 0; statement = N(statement).next)
                if (N(statement) is { kind: NodeKind.Variable, constant: false } local &&
                    Captured.Contains(local.symbol)) return true;
            return false;
        }
        var nested = Declarations.Where(entry => entry.Value is { Scope: > 0, IsParameter: false, IsVar: false,
                Source: { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } source } &&
            N(source.left) is { kind: NodeKind.FunctionValue, left: not 0 } value && HasMutableState(N(value.left))).ToArray();
        if (nested.Length == 0 && !RootFunctions.Values.Any(HasMutableState) &&
            !ModuleArrows.Values.Any(arrow => HasMutableState(arrow.Function)))
            return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functions = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var roots = MlirPlainClasses.FindRootCallSites(c, this, names, functions, incoming)
            .Where(arrow => HasMutableState(arrow.Function)).ToList();
        var localFactories = new Dictionary<int, int>();
        foreach (var (id, declaration) in nested)
        {
            var binding = declaration.Source;
            var value = N(binding.left);
            var factory = N(value.left);
            int outer = Parents.at(id);
            while (outer != 0 && N(outer).kind != NodeKind.Function) outer = Parents.at(outer);
            if (outer == 0 || N(outer) is { right: not 0 } or { fourth: not 0 } or { internal_continuation: true } ||
                Captured.Contains(binding.symbol) || declarations[binding.symbol].Count() != 1 ||
                value is not { symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                incoming[binding.left] != 1 || Parents.at(binding.left) != id ||
                functions[factory.symbol].Count() != 1 || names.Contains(factory.symbol) ||
                factory.symbol != value.symbol || get_symbol(factory.symbol, c).function != value.left ||
                Parents.at(value.left) != binding.left ||
                factory is not { kind: NodeKind.Function, constant: false, right: 0, fourth: 0, internal_continuation: false } ||
                factory.third != 0 && !is_text(get_token(N(factory.third).token, c).text, "function prototype", c) ||
                MlirPlainClasses.OrdinaryCallSites(c, this, binding.symbol, factory, names, incoming) is not {} sites ||
                sites.Calls.Length == 0) continue;
            localFactories.Add(factory.symbol, id);
            roots.Add(sites);
        }
        foreach (var closure in FindRecordClosures(c, roots.ToArray(), names, functions, declarations, module, incoming,
            localFactories).Values)
        {
            if (closure.Bindings.Any(id => PlainClasses.Instances.ContainsKey(N(id).symbol) ||
                PlainClasses.LocalInstances.ContainsKey(N(id).symbol))) continue;
            var state = closure.State.Select(N).ToDictionary(binding => binding.symbol,
                binding => new MlirPlainClasses.Field(binding.name, 0, ScalarClosureStorage(binding, c)));
            SelectRecordClosure(closure, state, module, c);
            if (closure.DirectFactory is {} directFactory)
            {
                SelectDirectLocalFunction(closure.FactoryBinding, directFactory);
                Captured.ExceptWith(directFactory.Captures.Select(binding => binding.symbol));
            }
            for (int id = closure.Function.children; id != 0; id = N(id).next)
            {
                var parameter = N(id);
                if (!HasStringArrayElements(parameter, c)) continue;
                TypedArrayBindings.Add(parameter.symbol, StringArrayStorage);
                NullableStringRowBindings.Add(parameter.symbol);
            }
        }
    }

    void SelectRecordClosure(RecordClosure closure, Dictionary<int, MlirPlainClasses.Field> state,
        HashSet<int> module, Compiler c)
    {
        var layout = state.Values.ToArray();
        var captured = new MlirPlainClasses.ClosureObject(null, state, layout);
        PlainClasses.ClosureObjects.Add(closure.Creation, captured);
        PlainClasses.ClosureMethods.Add(closure.Function.symbol, captured);
        PlainClasses.Methods.Add(closure.Function.symbol);
        PlainClasses.RecordResults.Add(closure.Factory.symbol, layout);
        Captured.ExceptWith(state.Keys);
        foreach (int declaration in closure.Bindings)
        {
            int symbol = get_node(declaration, c).symbol;
            (module.Contains(declaration) ? PlainClasses.Instances : PlainClasses.LocalInstances).Add(symbol, layout);
            Captured.Remove(symbol);
        }
        foreach (int call in closure.Calls) RecordClosureCalls.Add(call, closure.Function.symbol);
    }
}
