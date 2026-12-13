using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

// Split the input callback from the local options object before typed lowering.
// The original body remains available for ordinary compatibility compilation.
internal sealed partial class MlirCallbackOptionsLowering(Compiler compiler, MlirCallbackOptionsLowering.Formal[] witnesses)
    : IDisposable
{
    readonly Store<Node> originalNodes = compiler.node_store;
    readonly Store<Symbol> originalSymbols = compiler.symbol_store;
    readonly ClassFieldPlan originalFields = compiler.ClassFields;
    readonly List<Formal> addedWitnesses = [];

    internal sealed record Formal(int Function, int Declaration, int[] Calls, int[] Actuals);
    [Flags]
    enum CallbackInputs { Unknown = 0, Present = 1, Absent = 2 }
    sealed record Routing(int Parameter, int Local, int Branch, int EmptyOptions, HashSet<int> Removed,
        CallbackInputs Inputs = CallbackInputs.Unknown);

    internal static MlirCallbackOptionsLowering TryCreate(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var methods = captures.PlainClasses.ClassMethodCalls.Select(call => captures.PlainClasses.Calls[call])
            .Distinct().Where(HasRoutingPrologue).ToHashSet();
        if (methods.Count == 0) return null;
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return null;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var definitions = captures.Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var formals = FindFormals(c, captures, names, incoming);
        var plans = formals.Values.Where(formal => methods.Contains(formal.Function))
            .Select(FindRouting).OfType<Routing>().ToArray();
        if (plans.Length == 0) return null;

        var forwarded = formals.Values.Where(formal => ReadOnlyFormal(formal))
            .ToDictionary(formal => N(formal.Declaration).symbol);
        var known = new Dictionary<int, CallbackInputs>();
        bool changed;
        do
        {
            changed = false;
            foreach (var formal in forwarded.Values)
            {
                if (known.ContainsKey(formal.Declaration)) continue;
                var inputs = CollectInputs(formal);
                // A forwarded object default replaces undefined with an object.
                if (inputs == CallbackInputs.Unknown ||
                    inputs.HasFlag(CallbackInputs.Absent) && N(formal.Declaration).left != 0) continue;
                known.Add(formal.Declaration, inputs);
                changed = true;
            }
        } while (changed);
        bool? exposesPrototype = null;
        var simplePlans = plans.Select(plan => plan with { Inputs = CollectInputs(formals[plan.Parameter]) })
            .Where(plan => plan.Inputs.HasFlag(CallbackInputs.Present) &&
                (!plan.Inputs.HasFlag(CallbackInputs.Absent) || CanSkipObjectArm(N(plan.Branch).third))).ToArray();
        if (simplePlans.Length == 0)
            return TrySplitObjectOptions(c, captures, formals, plans, names, incoming);

        var used = new Dictionary<int, Formal>();
        var pending = new Stack<int>(simplePlans.Select(plan => plan.Parameter));
        while (pending.TryPop(out int id))
        {
            var formal = formals[id];
            if (!used.TryAdd(id, formal)) continue;
            foreach (int actual in formal.Actuals)
                if (N(actual) is { kind: NodeKind.Name } name && forwarded.TryGetValue(name.symbol, out var source))
                    pending.Push(source.Declaration);
        }

        bool HasRoutingPrologue(int symbol)
        {
            var body = N(N(get_symbol(symbol, c).function).left);
            var local = N(body.children);
            var branch = N(local.next);
            return body.kind == NodeKind.Block && local.kind == NodeKind.Variable && branch.kind == NodeKind.If &&
                N(branch.left) is { kind: NodeKind.Binary } test && N(test.left).kind == NodeKind.TypeOf;
        }

        var lowering = new MlirCallbackOptionsLowering(c, used.Values.ToArray());
        c.node_store = c.node_store.Copy();
        c.ClassFields = null;
        try
        {
            foreach (var plan in simplePlans)
            {
                var parameter = N(plan.Parameter);
                var local = N(plan.Local);
                c.node_store.put(plan.Parameter, parameter with
                {
                    symbol = local.symbol, name = local.name, type = local.type, token = local.token,
                    left = 0, constant = plan.Inputs.HasFlag(CallbackInputs.Absent)
                });
                c.node_store.put(plan.Local, local with
                {
                    symbol = parameter.symbol, name = parameter.name, type = parameter.type,
                    left = plan.EmptyOptions, next = N(plan.Branch).next, constant = true
                });
                foreach (int id in plan.Removed)
                    c.node_store.put(id, new Node { kind = NodeKind.Block, token = N(id).token });
            }
            return lowering;
        }
        catch
        {
            lowering.Dispose();
            throw;
        }

        Routing FindRouting(Formal formal)
        {
            if (!captures.PlainClasses.Methods.Contains(formal.Function) ||
                captures.PlainClasses.Constructors.Contains(formal.Function)) return null;
            int owner = get_symbol(formal.Function, c).function;
            var function = N(owner);
            var parameter = N(formal.Declaration);
            if (function.fourth == 0 || N(function.fourth).name != 0 || N(function.fourth).constant ||
                !MlirCapturePlan.EmptyOptionDefault(parameter, c) ||
                definitions[parameter.symbol].Count() != 1 ||
                N(function.left) is not { kind: NodeKind.Block, children: not 0 } body) return null;
            var local = N(body.children);
            if (local is not { kind: NodeKind.Variable, symbol: not 0, constant: false, next: not 0,
                    right: 0, third: 0, fourth: 0, children: 0 } ||
                !MlirCapturePlan.PureCallbackUndefined(local.left, c) ||
                definitions[local.symbol].Count() != 1 || incoming[body.children] != 1 ||
                HasArrayHint(formal.Declaration) || HasArrayHint(body.children)) return null;
            if (MlirPlainClasses.FindCallbackFirstRouting(c, local.next, parameter.symbol, local.symbol, incoming)
                is not {} route || !ObjectArm(N(local.next).third, parameter.symbol, local.symbol)) return null;
            var empty = N(route.EmptyOptions);
            if (empty is not { left: 0, right: 0, third: 0, fourth: 0, children: 0, next: 0, constant: false })
                return null;
            var removed = new HashSet<int>();
            if (!Collect(local.next, function.left) || !Collect(parameter.left, formal.Declaration) ||
                !Collect(local.left, body.children) || !removed.Remove(route.EmptyOptions)) return null;
            if (names[parameter.symbol].Concat(names[local.symbol]).Any(read => !removed.Contains(read) &&
                (!captures.BindingPrecedes(local.next, read, incoming, c) ||
                 !MlirPlainClasses.ReadOnlyUse(read, c, captures.Parents)))) return null;
            return new(formal.Declaration, body.children, local.next, route.EmptyOptions, removed);

            bool Collect(int id, int parent)
            {
                if (id == 0) return true;
                var node = N(id);
                // Store-wide analyses also see detached nodes. Only clear nodes
                // owned by this prologue, following sibling links in child lists.
                if (incoming[id] != 1 || captures.Parents.at(id) != parent || !removed.Add(id) ||
                    node.kind is not (NodeKind.If or NodeKind.Block or NodeKind.Expression or
                        NodeKind.Sequence or NodeKind.Assign or NodeKind.Binary or NodeKind.TypeOf or
                        NodeKind.HasProperty or NodeKind.Property or NodeKind.Name or
                        NodeKind.String or NodeKind.Object or NodeKind.Undefined)) return false;
                if (!Collect(node.left, id) || !Collect(node.right, id) || !Collect(node.third, id) ||
                    !Collect(node.fourth, id)) return false;
                foreach (int child in MlirPlainClasses.CallbackNodes(c, node.children))
                    if (!Collect(child, id)) return false;
                return true;
            }
        }

        bool HasArrayHint(int id) => c.ArrayParameterHints.ContainsKey(id) ||
            c.ScalarArrayParameterHints.ContainsKey(id) || c.RecordArrayPropertyHints.Contains(id);

        bool ObjectArm(int id, int options, int callback)
        {
            if (id == 0) return true;
            if (N(id) is not { kind: NodeKind.If, third: 0, fourth: 0, children: 0, next: 0 } arm ||
                N(arm.left) is not { kind: NodeKind.HasProperty, third: 0, fourth: 0, children: 0, constant: false } test ||
                N(test.left) is not { kind: NodeKind.String } key || N(test.right).symbol != options ||
                N(test.right).kind != NodeKind.Name) return false;
            var statement = N(arm.right);
            if (statement.kind == NodeKind.Block) statement = N(statement.children);
            var write = N(statement.left);
            var read = N(write.right);
            return statement is { kind: NodeKind.Expression, next: 0 } &&
                MlirCapturePlan.PlainAssignment(write, c) && N(write.left).kind == NodeKind.Name &&
                N(write.left).symbol == callback &&
                read is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } &&
                N(read.left).kind == NodeKind.Name && N(read.left).symbol == options &&
                same(get_token(key.token, c).text, read.name, c);
        }

        bool ReadOnlyFormal(Formal formal)
        {
            var parameter = N(formal.Declaration);
            return definitions[parameter.symbol].Count() == 1 && names[parameter.symbol].All(read =>
                incoming[read] == 1 && MlirPlainClasses.ReadOnlyUse(read, c, captures.Parents));
        }

        bool CanSkipObjectArm(int arm)
        {
            if (arm == 0) return true;
            var key = N(N(N(arm).left).left);
            return !MlirPlainClasses.InheritedObjectProperty(get_token(key.token, c).text, c) &&
                !(exposesPrototype ??= MlirCapturePlan.MayExposeObjectPrototype(c));
        }

        CallbackInputs CollectInputs(Formal formal)
        {
            var result = CallbackInputs.Unknown;
            foreach (int actual in formal.Actuals)
            {
                var input = Input(actual);
                if (input == CallbackInputs.Unknown) return input;
                result |= input;
            }
            return result;
        }

        CallbackInputs Input(int id)
        {
            if (id == 0) return CallbackInputs.Absent;
            if (incoming[id] != 1) return CallbackInputs.Unknown;
            if (MlirCapturePlan.PureCallbackUndefined(id, c)) return CallbackInputs.Absent;
            var value = N(id);
            if (value.symbol == 0 || value.right != 0 || value.third != 0 ||
                value.fourth != 0 || value.children != 0) return CallbackInputs.Unknown;
            if (value.kind == NodeKind.FunctionValue)
                return !value.constant && value.left != 0 && N(value.left).kind == NodeKind.Function &&
                    N(value.left).symbol == value.symbol ? CallbackInputs.Present : CallbackInputs.Unknown;
            if (value.kind != NodeKind.Name || value.left != 0) return CallbackInputs.Unknown;
            return forwarded.TryGetValue(value.symbol, out var formal)
                ? known.GetValueOrDefault(formal.Declaration)
                : captures.RootFunctions.ContainsKey(value.symbol) && !captures.WrittenFunctions.Contains(value.symbol) &&
                    !definitions.Contains(value.symbol) ? CallbackInputs.Present : CallbackInputs.Unknown;
        }
    }

    internal bool PreservesCalls(MlirCapturePlan captures)
    {
        var names = Enumerable.Range(1, compiler.node_store.count())
            .Where(id => get_node(id, compiler).kind == NodeKind.Name).ToLookup(id => get_node(id, compiler).symbol);
        var formals = FindFormals(compiler, captures, names, MlirPlainClasses.RecordIncomingEdges(compiler));
        return witnesses.Concat(addedWitnesses).All(formal => formals.TryGetValue(formal.Declaration, out var rebuilt) &&
            rebuilt.Function == formal.Function && rebuilt.Calls.SequenceEqual(formal.Calls) &&
            rebuilt.Actuals.SequenceEqual(formal.Actuals));
    }

    static Dictionary<int, Formal> FindFormals(Compiler c, MlirCapturePlan captures, ILookup<int, int> names,
        int[] incoming)
    {
        Node N(int id) => get_node(id, c);
        var values = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
            .ToLookup(id => N(id).symbol);
        bool EmptyDefault(Node parameter) => MlirCapturePlan.EmptyOptionDefault(parameter, c);
        var formals = new Dictionary<int, Formal>();
        foreach (var site in Roots().Concat(captures.PlainClasses.ClosedClassCallSites(c, captures, names, incoming)))
        {
            int ordinal = 0;
            foreach (int parameter in MlirPlainClasses.CallbackNodes(c, site.Function.children))
            {
                int position = ordinal++;
                if (!formals.TryAdd(parameter, new(site.Function.symbol, parameter, site.Calls,
                        site.Arguments.Select(arguments => arguments[position]).ToArray()))) return [];
            }
        }
        return formals;

        IEnumerable<MlirPlainClasses.RootCallSites> Roots()
        {
            // The original plan may have installed a fallback frame for all
            // root functions. Prove their uses directly in that case too.
            foreach (var (symbol, function) in captures.RootFunctions)
            {
                if (function.right != 0 || function.fourth != 0 || function.internal_continuation ||
                    captures.WrittenFunctions.Contains(symbol) || values.Contains(symbol)) continue;
                var references = captures.PlainClasses.FixedFunctionFieldReferences.GetValueOrDefault(symbol);
                if (MlirPlainClasses.OrdinaryCallSites(c, captures, symbol, function, names, incoming,
                    canOmit: EmptyDefault, supportsDefault: EmptyDefault, references: references) is {} sites) yield return sites;
            }
        }
    }

    public void Dispose()
    {
        compiler.node_store = originalNodes;
        compiler.symbol_store = originalSymbols;
        compiler.ClassFields = originalFields;
    }
}
