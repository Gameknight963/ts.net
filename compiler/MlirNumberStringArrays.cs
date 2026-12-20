using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string NumberStringArrayStorage = "!tsnet.number_string_array";
    internal const string RawNumberStringArrayStorage = "memref<?x!tsnet.primitive_value>";
    internal readonly HashSet<int> NumberStringArrayLiterals = [];
    internal readonly HashSet<int> RawNumberStringArrayLiterals = [];
    internal readonly HashSet<int> HoistedRawNumberStringArrayLiterals = [];
    internal readonly HashSet<int> NumberStringIterations = [];
    internal readonly HashSet<int> NumberStringIterationBindings = [];
    internal readonly HashSet<int> NumberStringPrimitivePushes = [];
    readonly Dictionary<int, int> numberStringArrayCalls = [];
    readonly Dictionary<int, int[]> numberStringArrayReturnSources = [];
    readonly Dictionary<int, int[]> mixedClosureArguments = [];

    internal static bool IsNumberStringArrayLiteral(int id, Compiler c) =>
        get_node(id, c) is { kind: NodeKind.Array } literal &&
        MlirPlainClasses.CallbackNodes(c, literal.children).All(item =>
        {
            var value = get_node(item, c);
            return value.kind == NodeKind.Undefined ||
                value.kind != NodeKind.Spread && value.type != 0 &&
                get_type(value.type, c).kind is TypeKind.Number or TypeKind.String;
        });

    internal bool IsNumberStringArrayExpression(int id, Compiler c) => NumberStringArraySource(id, c) != default;

    bool IsClosedMixedArrayArgument(int id, Compiler c, int[] incoming) => id != 0 && incoming[id] == 1 &&
        (IsNumberStringArrayExpression(id, c) ||
            get_node(id, c) is { kind: NodeKind.Array, left: 0, right: 0, third: 0, fourth: 0 } &&
            !NumericArrayLiterals.Contains(id) && !StringArrayLiterals.Contains(id) &&
            !PlainClasses.ListLiterals.ContainsKey(id) && !PlainClasses.TupleLiterals.ContainsKey(id) &&
            IsNumberStringArrayLiteral(id, c));

    internal bool IsNumberStringIndexedRead(Node node, Compiler c)
    {
        if (node is not { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0 } ||
            !IsNumberStringArrayExpression(node.left, c)) return false;
        var key = get_node(node.right, c);
        return key.kind == NodeKind.Undefined || key.type != 0 && get_type(key.type, c).kind == TypeKind.Number;
    }

    void PlanNumberStringArrayResults(Compiler c)
    {
        if (NumberStringArrayLiterals.Count == 0 && c.ContextualNumberStringArrays.Count == 0) return;
        const int invalidSource = -1;
        const int concreteSource = 0;
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(ReturnOwner);
        var aliases = Declarations.Values.GroupBy(binding => binding.Storage.symbol).Where(group => group.Count() == 1)
            .Select(group => group.Single())
            .Where(binding => !binding.IsVar && !binding.IsParameter &&
                binding.Source is { kind: NodeKind.Variable, constant: true, left: not 0, fourth: 0, type: not 0 } source &&
                get_type(source.type, c).kind == TypeKind.Array &&
                !Captured.Contains(source.symbol) && !BindingAlreadyTyped(source.symbol) &&
                !PlainClasses.Lists.ContainsKey(source.symbol))
            .ToDictionary(binding => binding.Source.symbol, binding => binding.Source.left);
        var results = new Dictionary<int, (int[] Returns, int[] Calls)>();
        foreach (var sites in MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming)
            .Concat(LocalArrowFunctions.Values.Select(arrow => arrow.Sites)).DistinctBy(sites => sites.Function.symbol))
        {
            var function = sites.Function;
            if (function.type == 0 || get_type(function.type, c).kind != TypeKind.Array ||
                OwnedArrayReturns.ContainsKey(function.symbol) || PlainClasses.ErasedFunctions.Contains(function.symbol) ||
                PlainClasses.RecordResults.ContainsKey(function.symbol) || PlainClasses.ListResults.ContainsKey(function.symbol))
                continue;
            var expressions = MlirPlainClasses.RecordReturnExpressions(function, c, this, returns, incoming);
            if (expressions.Length != 0) results.Add(function.symbol, (expressions, sites.Calls));
        }

        var calls = results.SelectMany(result => result.Value.Calls.Select(call => (call, result.Key)))
            .ToDictionary(entry => entry.call, entry => entry.Key);
        var sources = new Dictionary<int, (int Symbol, int Literal)[]>();
        foreach (var (symbol, initializer) in aliases) sources.Add(symbol, [FindSource(initializer)]);
        foreach (var (symbol, result) in results) sources.Add(symbol, result.Returns.Select(FindSource).ToArray());

        // Reject unsupported inputs, then keep only cycles that can reach a
        // concrete mixed array. All producers of a selected value must survive.
        var users = sources.SelectMany(entry => entry.Value.Where(source => source.Symbol > 0)
            .Select(source => (Producer: source.Symbol, User: entry.Key))).ToLookup(edge => edge.Producer, edge => edge.User);
        RemoveWithUsers(sources.Where(entry => entry.Value.Any(source => source.Symbol == invalidSource)).Select(entry => entry.Key));
        var reachable = sources.Where(entry => entry.Value.Any(source => source.Symbol == concreteSource))
            .Select(entry => entry.Key).ToHashSet();
        var pending = new Queue<int>(reachable);
        while (pending.TryDequeue(out int symbol))
            foreach (int user in users[symbol])
                if (sources.ContainsKey(user) && reachable.Add(user)) pending.Enqueue(user);
        RemoveWithUsers(sources.Keys.Where(symbol => !reachable.Contains(symbol)));

        foreach (var (symbol, inputs) in sources)
        {
            if (results.TryGetValue(symbol, out var result))
            {
                OwnedArrayReturns.Add(symbol, NumberStringArrayStorage);
                foreach (int call in result.Calls) numberStringArrayCalls.Add(call, symbol);
                numberStringArrayReturnSources.Add(symbol, result.Returns);
            }
            else TypedArrayBindings.Add(symbol, NumberStringArrayStorage);
            foreach (var input in inputs)
                if (input.Literal != 0) NumberStringArrayLiterals.Add(input.Literal);
        }

        (int Symbol, int Literal) FindSource(int id)
        {
            if (IsNumberStringArrayExpression(id, c)) return (concreteSource, 0);
            for (int receiver; (receiver = MethodReceiver(N(id), "slice", c)) != 0;) id = receiver;
            if (N(id) is { kind: NodeKind.Name } name && aliases.ContainsKey(name.symbol)) return (name.symbol, 0);
            if (calls.TryGetValue(id, out int symbol)) return (symbol, 0);
            if (c.ContextualNumberStringArrays.Contains(id) && incoming[id] == 1 &&
                !NumericArrayLiterals.Contains(id) && !StringArrayLiterals.Contains(id) &&
                !PlainClasses.ListLiterals.ContainsKey(id) && !PlainClasses.TupleLiterals.ContainsKey(id) &&
                IsNumberStringArrayLiteral(id, c)) return (concreteSource, id);
            return (invalidSource, 0);
        }

        void RemoveWithUsers(IEnumerable<int> rejected)
        {
            var queue = new Queue<int>(rejected);
            while (queue.TryDequeue(out int symbol))
                if (sources.Remove(symbol))
                    foreach (int user in users[symbol]) queue.Enqueue(user);
        }

        int ReturnOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }
    }

    int FindNumberStringArrayPush(int argument, Compiler c, int[] incoming)
    {
        int id = Parents.at(argument);
        if (id == 0 || incoming[argument] != 1 || incoming[id] != 1 ||
            get_node(argument, c).next != 0 ||
            get_node(id, c) is not { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0 } call ||
            call.children != argument || incoming[call.left] != 1 ||
            get_node(call.left, c) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0 } member ||
            !is_text(member.name, "push", c) || !IsNumberStringArrayExpression(member.left, c)) return 0;
        return id;
    }

    (int Symbol, int Literal) NumberStringArraySource(int id, Compiler c)
    {
        while (id != 0)
        {
            var node = get_node(id, c);
            if (NumberStringArrayLiterals.Contains(id)) return (0, id);
            if (numberStringArrayCalls.TryGetValue(id, out int symbol)) return (symbol, 0);
            if (PlainClasses.ExposedMixedArrayReads.TryGetValue(id, out symbol)) return (symbol, 0);
            if (node.kind == NodeKind.Name && TypedArrayBindings.GetValueOrDefault(node.symbol) == NumberStringArrayStorage)
                return (node.symbol, 0);
            id = MethodReceiver(node, "slice", c);
        }
        return default;
    }

    HashSet<(int Symbol, int Literal)> FindWidenedMixedArrays(Compiler c)
    {
        if (NumberStringPrimitivePushes.Count == 0) return [];
        Node N(int id) => get_node(id, c);
        var edges = new List<((int Symbol, int Literal) From, (int Symbol, int Literal) To)>();
        foreach (var binding in Declarations.Values)
            if (!binding.IsParameter && TypedArrayBindings.GetValueOrDefault(binding.Source.symbol) == NumberStringArrayStorage)
                Link(binding.Source.symbol, binding.Source.left);
        foreach (var (symbol, expressions) in numberStringArrayReturnSources)
            foreach (int expression in expressions) Link(symbol, expression);
        foreach (var (symbol, arguments) in mixedClosureArguments)
            foreach (int argument in arguments) Link(symbol, argument);

        // A stored value is visible through aliases. A slice can copy the
        // wider tags too, so both sides use the wider domain if either does.
        var adjacent = edges.ToLookup(edge => edge.From, edge => edge.To);
        var widened = NumberStringPrimitivePushes.Select(push =>
            NumberStringArraySource(N(N(push).left).left, c)).ToHashSet();
        if (adjacent.Contains(default)) widened.Add(default);
        var pending = new Queue<(int Symbol, int Literal)>(widened);
        while (pending.TryDequeue(out var array))
            foreach (var alias in adjacent[array])
                if (widened.Add(alias)) pending.Enqueue(alias);
        return widened;

        void Link(int symbol, int expression)
        {
            var from = (symbol, 0);
            var to = NumberStringArraySource(expression, c);
            edges.Add((from, to));
            edges.Add((to, from));
        }
    }

    void PlanMixedArrayMethodParameters(Compiler c)
    {
        if (PlainClasses.ClosedClosureObjectMethods.Count == 0) return;
        var calls = PlainClasses.Calls.Concat(PlainClasses.SiblingClosureCalls)
            .Select(call => (Call: call.Key, Method: call.Value))
            .Concat(PlainClasses.ConditionalClosureCalls.SelectMany(call => new[]
            {
                (Call: call.Key, Method: call.Value.WhenTrue.symbol),
                (Call: call.Key, Method: call.Value.WhenFalse.symbol)
            }))
            .Where(call => PlainClasses.ClosedClosureObjectMethods.Contains(call.Method))
            .ToLookup(call => call.Method, call => call.Call);
        if (calls.Count == 0) return;

        Node N(int id) => get_node(id, c);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        var candidates = new List<(int Symbol, int[] Actuals)>();
        foreach (var method in calls)
        {
            var function = N(get_symbol(method.Key, c).function);
            var arguments = method.Distinct().Select(call => MlirPlainClasses.CallbackNodes(c, N(call).children).ToArray()).ToArray();
            var parameters = MlirPlainClasses.CallbackNodes(c, function.children).Select(N).ToArray();
            for (int i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                int symbol = parameter.symbol;
                if (!OrdinaryForwardingParameter(parameter) || parameter.type == 0 ||
                    get_type(parameter.type, c).kind != TypeKind.Array ||
                    Captured.Contains(symbol) || BindingAlreadyTyped(symbol) ||
                    !names[symbol].All(read => incoming[read] == 1 &&
                        MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true))) continue;
                int[] actuals = arguments.Select(args => i < args.Length ? args[i] : 0).ToArray();
                candidates.Add((symbol, actuals));
            }
        }

        // A direct sibling call can forward a parameter whose callers already supply mixed arrays.
        bool changed;
        do
        {
            changed = false;
            for (int i = candidates.Count - 1; i >= 0; i--)
            {
                var (symbol, actuals) = candidates[i];
                if (!actuals.All(actual => IsClosedMixedArrayArgument(actual, c, incoming))) continue;
                TypedArrayBindings.Add(symbol, NumberStringArrayStorage);
                mixedClosureArguments.Add(symbol, actuals);
                foreach (int actual in actuals)
                    if (N(actual).kind == NodeKind.Array) NumberStringArrayLiterals.Add(actual);
                candidates.RemoveAt(i);
                changed = true;
            }
        } while (changed && candidates.Count != 0);
    }

    void PlanNumberStringArrayIterations(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var loops = ids.Where(id => N(id) is
            { kind: NodeKind.ForOf, constant: true, left: not 0, right: not 0, third: 0 }).ToArray();
        if (loops.Length == 0) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var targets = new Dictionary<int, int>();
        foreach (int id in loops)
        {
            var loop = N(id);
            if (incoming[loop.right] != 1 || incoming[loop.left] != 1) continue;
            int declaration = N(loop.left).kind == NodeKind.Block ? N(loop.left).children : loop.left;
            if (incoming[declaration] != 1 ||
                N(declaration) is not { kind: NodeKind.Variable, symbol: not 0, right: 0, third: 0,
                    fourth: 0, children: 0, next: 0 } target ||
                Captured.Contains(target.symbol) || BindingAlreadyTyped(target.symbol) ||
                declarations[target.symbol].Count() != 1 ||
                !Declarations.TryGetValue(declaration, out var binding) || binding.Scope != id || binding.IsVar ||
                !names[target.symbol].All(read => MlirPlainClasses.ReadOnlyUse(read, c, Parents))) continue;
            targets.Add(id, target.symbol);
        }
        if (targets.Count == 0) return;

        var formalSources = new Dictionary<int, int[]>();
        var rawEligibleParameters = new Dictionary<int, int>();
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        foreach (var sites in MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming)
            .DistinctBy(sites => sites.Function.symbol))
        {
            int position = 0;
            foreach (int id in MlirPlainClasses.CallbackNodes(c, sites.Function.children))
            {
                var parameter = N(id);
                int symbol = parameter.symbol;
                int slot = position++;
                if (parameter.constant || parameter.type == 0 ||
                    get_type(parameter.type, c).kind != TypeKind.Array || Captured.Contains(symbol) ||
                    BindingAlreadyTyped(symbol) || !names[symbol].Any() || !names[symbol].All(read =>
                        targets.ContainsKey(Parents.at(read)) && N(Parents.at(read)).right == read))
                    continue;
                int[] arguments = sites.Arguments.Select(actuals => actuals[slot]).ToArray();
                if (!arguments.All(CompatibleArgument)) continue;
                formalSources.Add(symbol, arguments);
                if (parameter is { kind: NodeKind.Variable, left: 0, right: 0, third: 0, fourth: 0 })
                    rawEligibleParameters.Add(symbol, get_symbol(sites.Function.symbol, c).function);
            }
        }

        var widened = FindWidenedMixedArrays(c);
        bool MayContainOtherPrimitives(int source)
        {
            if (widened.Count == 0) return false;
            if (N(source) is { kind: NodeKind.Name } name && formalSources.TryGetValue(name.symbol, out var arguments))
                return arguments.Any(argument => IsNumberStringArrayExpression(argument, c) &&
                    widened.Contains(NumberStringArraySource(argument, c)));
            return widened.Contains(NumberStringArraySource(source, c));
        }
        var candidates = new Dictionary<int, (int Symbol, MlirPlainClasses.PrimitiveUse Uses)>();
        var indexAliases = new Dictionary<int, (int Symbol, int[] Comparisons)>();
        foreach (var (id, symbol) in targets)
        {
            bool widenedSource = MayContainOtherPrimitives(N(id).right);
            if (widenedSource)
                foreach (int read in names[symbol]) FindPrimitiveIndexAlias(read, symbol);
            if (MlirPlainClasses.PrimitiveCallbackReads(symbol, names[symbol], c, this, incoming,
                numberOrString: !widenedSource, allowRawRead: widenedSource ? indexAliases.ContainsKey : null) is {} uses)
                candidates.Add(id, (symbol, uses));
        }

        foreach (var (symbol, arguments) in formalSources)
        {
            if (!names[symbol].All(read => candidates.ContainsKey(Parents.at(read)))) continue;
            TypedArrayBindings.Add(symbol, NumberStringArrayStorage);
            foreach (int argument in arguments)
                if (N(argument).kind == NodeKind.Array) NumberStringArrayLiterals.Add(argument);
        }

        foreach (var (id, (symbol, uses)) in candidates)
        {
            if (!IsNumberStringArrayExpression(N(id).right, c)) continue;
            NumberStringIterations.Add(id);
            NumberStringIterationBindings.Add(symbol);
            foreach (var (read, type) in uses.Reads) PrimitiveReads.Add(read, (type, uses.MayBeUndefined));
            PrimitiveMissingComparisons.UnionWith(uses.MissingComparisons);
            foreach (int read in names[symbol])
                if (!uses.Reads.ContainsKey(read) && indexAliases.TryGetValue(read, out var alias))
                {
                    PrimitiveIndexLocals.Add(alias.Symbol);
                    PrimitiveNumericComparisonReads.UnionWith(alias.Comparisons);
                }
        }

        var argumentUses = ids.Where(id => N(id).kind == NodeKind.Arguments).ToArray();
        foreach (var (symbol, arguments) in formalSources)
        {
            if (!rawEligibleParameters.TryGetValue(symbol, out int callee) ||
                TypedArrayBindings.GetValueOrDefault(symbol) != NumberStringArrayStorage ||
                !arguments.All(argument => argument != 0 && incoming[argument] == 1 &&
                    N(argument).kind == NodeKind.Array && NumberStringArrayLiterals.Contains(argument)) ||
                !names[symbol].Any() || !names[symbol].All(read =>
                    NumberStringIterations.Contains(Parents.at(read)) && N(Parents.at(read)).right == read))
                continue;
            TypedArrayBindings[symbol] = RawNumberStringArrayStorage;
            RawNumberStringArrayLiterals.UnionWith(arguments);
            bool canObserveArguments = argumentUses.Any(id =>
            {
                for (int current = id; current != 0; current = Parents.at(current))
                    if (current == callee) return true;
                return false;
            });
            if (!canObserveArguments)
                foreach (int argument in arguments)
                    if (MlirPlainClasses.CallbackNodes(c, N(argument).children).All(item =>
                        N(item) is { kind: NodeKind.Number or NodeKind.String, left: 0, right: 0,
                            third: 0, fourth: 0, children: 0 }))
                        HoistedRawNumberStringArrayLiterals.Add(argument);
        }

        void FindPrimitiveIndexAlias(int read, int loopSymbol)
        {
            int assertion = Parents.at(read);
            if (assertion == 0 || incoming[assertion] != 1 ||
                N(assertion) is not { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0, type: not 0 } cast ||
                cast.left != read || get_type(cast.type, c).kind != TypeKind.Number ||
                !is_text(get_token(cast.token, c).text, "as", c))
                return;
            // The positive number test and the negative string test both
            // exclude strings. They do not prove that the value is a number.
            if (MlirPlainClasses.TypeOfGuardedRead(read, loopSymbol, c, Parents, incoming, numberOrString: true) != TypeKind.Number)
                return;
            int declaration = Parents.at(assertion);
            if (declaration == 0 || !Declarations.TryGetValue(declaration, out var binding) ||
                binding is not { IsParameter: false, IsVar: false, Scope: > 0 } ||
                binding.Source is not { kind: NodeKind.Variable, constant: true, symbol: not 0, fourth: 0, type: not 0 } local ||
                local.left != assertion || get_type(local.type, c).kind != TypeKind.Number ||
                Captured.Contains(local.symbol) || BindingAlreadyTyped(local.symbol) || declarations[local.symbol].Count() != 1)
                return;
            var comparisons = new List<int>();
            bool usedAsIndex = false;
            foreach (int reference in names[local.symbol])
            {
                if (!BindingPrecedes(declaration, reference, incoming, c)) return;
                int consumer = Parents.at(reference);
                var use = N(consumer);
                if (use is { kind: NodeKind.Index } && use.right == reference && PlainClasses.NullableListReads.Contains(consumer))
                {
                    usedAsIndex = true;
                    continue;
                }
                if (use is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                    (use.left != reference && use.right != reference)) return;
                int op = get_token(use.token, c).text;
                if (!is_text(op, "<", c) && !is_text(op, "<=", c) && !is_text(op, ">", c) && !is_text(op, ">=", c))
                    return;
                int other = use.left == reference ? use.right : use.left;
                if (incoming[other] != 1 || N(other).type == 0 || get_type(N(other).type, c).kind != TypeKind.Number)
                    return;
                comparisons.Add(reference);
            }
            if (usedAsIndex) indexAliases.Add(read, (local.symbol, comparisons.ToArray()));
        }

        bool CompatibleArgument(int id) => IsClosedMixedArrayArgument(id, c, incoming);
    }
}

internal sealed partial class MlirFrontend
{
    const string NumberStringArrayStorage = MlirCapturePlan.NumberStringArrayStorage;

    void DeclareNumberStringArrays()
    {
        if (!NoDynamic) return;
        module.AppendLine("""
          func.func private @__tsnet_new_number_string_array(f64) -> !tsnet.number_string_array
          func.func private @__tsnet_number_string_array_length(!tsnet.number_string_array) -> f64
          func.func private @__tsnet_number_string_write_number(!tsnet.number_string_array, !tsnet.number, !tsnet.number)
          func.func private @__tsnet_number_string_write_string(!tsnet.number_string_array, !tsnet.number, !tsnet.optional_string)
          func.func private @__tsnet_number_string_push_number(!tsnet.number_string_array, !tsnet.number) -> f64
          func.func private @__tsnet_number_string_push_string(!tsnet.number_string_array, !tsnet.optional_string) -> f64
          func.func private @__tsnet_number_string_discard_pop(!tsnet.number_string_array)
          func.func private @__tsnet_number_string_update(!tsnet.number_string_array, !tsnet.number, i1, i1) -> f64
          func.func private @__tsnet_number_string_typeof(!tsnet.number_string_array, !tsnet.number) -> !tsnet.string
          func.func private @__tsnet_number_string_read_value(!tsnet.number_string_array, !tsnet.number) -> !tsnet.primitive_value
        """);
        if (captures.NumberStringArrayLiterals.Count != 0)
            module.AppendLine("  func.func private @__tsnet_slice_number_string_array(!tsnet.number_string_array, !tsnet.number, !tsnet.number) -> !tsnet.number_string_array");
        if (captures.NumberStringPrimitivePushes.Count != 0)
            module.AppendLine("  func.func private @__tsnet_number_string_push_primitive(!tsnet.number_string_array, !tsnet.primitive_value) -> f64");
        if (captures.NumberStringIterations.Count != 0)
            module.AppendLine("  func.func private @__tsnet_number_string_read_iteration(!tsnet.number_string_array, f64) -> !tsnet.primitive_value");
    }

    static void BindNumberStringArrays(Dictionary<string, MlirExternalBinding> bindings)
    {
        foreach (var (name, method) in new (string, string)[]
        {
            ("new_number_string_array", "Create"), ("number_string_array_length", "Length"),
            ("slice_number_string_array", "Slice"),
            ("number_string_write_number", "WriteNumber"), ("number_string_write_string", "WriteString"),
            ("number_string_push_number", "PushNumber"), ("number_string_push_string", "PushString"),
            ("number_string_push_primitive", "PushPrimitive"),
            ("number_string_discard_pop", "DiscardPop"), ("number_string_update", "Update"), ("number_string_typeof", "TypeOf"),
            ("number_string_read_iteration", "ReadIteration"), ("number_string_read_value", "ReadValue")
        })
            bindings.Add($"__tsnet_{name}", new("Tsnet.Runtime", "", "TypedNumberStringArray", method));
    }

    sealed partial class Body
    {
        readonly Dictionary<int, Value> rawNumberStringValues = [];

        void HoistRawNumberStringArrays()
        {
            foreach (int id in owner.captures.HoistedRawNumberStringArrayLiterals.Order())
                if (scalar_owner(id, owner.captures.Parents, C) == FunctionId)
                    rawNumberStringValues.Add(id, NewRawNumberStringLiteral(N(id)));
        }

        Value NewRawNumberStringLiteral(Node node)
        {
            var items = MlirPlainClasses.CallbackNodes(C, node.children).ToArray();
            var raw = NewRawNumberStringArray(items.Length);
            for (int index = 0; index < items.Length; index++)
            {
                int item = items[index];
                if (N(item).kind == NodeKind.Undefined && owner.Op(N(item)) == "hole") continue;
                var value = PrimitiveArgument(item);
                var offset = Instruction($"arith.constant {index} : index", "index");
                Line($"memref.store {value.Name}, {raw.Name}[{offset.Name}] : {raw.Type}");
            }
            return raw;
        }

        bool TryNumberStringArrayOperation(int id, Node node, bool discardResult, out Value result)
        {
            result = default;
            if (owner.captures.NumberStringArrayLiterals.Count == 0) return false;
            if (owner.captures.NumberStringArrayLiterals.Contains(id))
            {
                var items = MlirPlainClasses.CallbackNodes(C, node.children).ToArray();
                if (owner.captures.RawNumberStringArrayLiterals.Contains(id))
                {
                    result = rawNumberStringValues.TryGetValue(id, out var hoisted)
                        ? hoisted : NewRawNumberStringLiteral(node);
                    return true;
                }
                result = Call("__tsnet_new_number_string_array", NumberStringArrayStorage, Constant(items.Length));
                for (int index = 0; index < items.Length; index++)
                {
                    int item = items[index];
                    if (N(item).kind == NodeKind.Undefined && owner.Op(N(item)) == "hole") continue;
                    StoreNumberStringElement(result, Pack(Constant(index)), NumberStringElement(item, node));
                }
                return true;
            }

            if (node is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0 } &&
                NumberStringArrayExpression(node.left) && owner.Text(node.name) == "length")
            {
                result = Call("__tsnet_number_string_array_length", "f64", Expression(node.left));
                return true;
            }
            if (node is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } &&
                N(node.left) is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0 } method &&
                NumberStringArrayExpression(method.left))
            {
                if (owner.Text(method.name) == "slice")
                {
                    var array = Expression(method.left);
                    var (start, end) = BoundedArguments(node.children, node, exactNumbers: true);
                    result = Call("__tsnet_slice_number_string_array", NumberStringArrayStorage, array, start, end);
                    return true;
                }
                if (owner.Text(method.name) == "push" &&
                    N(node.children) is { kind: not NodeKind.Spread, next: 0 })
                {
                    var array = Expression(method.left);
                    if (node.children == 0)
                        result = Call("__tsnet_number_string_array_length", "f64", array);
                    else if (owner.captures.NumberStringPrimitivePushes.Contains(id))
                        result = Call("__tsnet_number_string_push_primitive", "f64", array, Expression(node.children));
                    else
                    {
                        var value = NumberStringElement(node.children, node);
                        string runtimeName = value.Type == "f64" ? "__tsnet_number_string_push_number" : "__tsnet_number_string_push_string";
                        result = Call(runtimeName, "f64", array, Pack(value));
                    }
                    return true;
                }
                if (owner.Text(method.name) == "pop" && node.children == 0 && discardResult)
                {
                    Effect("__tsnet_number_string_discard_pop", Expression(method.left));
                    result = new("", "void");
                    return true;
                }
                return false;
            }
            if (owner.captures.IsNumberStringIndexedRead(node, C))
            {
                var array = Expression(node.left);
                var index = Pack(OptionalNumberOperand(node.right, node));
                result = Call("__tsnet_number_string_read_value", PrimitiveValueStorage, array, index);
                return true;
            }
            if (node.kind is not (NodeKind.Assign or NodeKind.Update or NodeKind.TypeOf)) return false;
            var target = N(node.left);
            if (target.kind == NodeKind.Assert) target = N(target.left);
            if (target is not { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0 } ||
                !NumberStringArrayExpression(target.left)) return false;
            if (node.kind == NodeKind.Assign && owner.Op(node) != "=") return false;

            var receiver = Expression(target.left);
            var indexValue = N(target.right);
            if (indexValue.kind != NodeKind.Undefined &&
                (indexValue.type == 0 || get_type(indexValue.type, C).kind != TypeKind.Number))
                throw RejectTyped(indexValue, "Mixed array indices require a numeric value");
            var key = Pack(OptionalNumberOperand(target.right, target));
            if (node.kind == NodeKind.TypeOf)
                result = Call("__tsnet_number_string_typeof", "!tsnet.string", receiver, key);
            else if (node.kind == NodeKind.Update)
                result = Call("__tsnet_number_string_update", "f64", receiver, key,
                    Boolean(owner.Op(node) == "++"), Boolean(node.constant));
            else
            {
                result = NumberStringElement(node.right, node);
                StoreNumberStringElement(receiver, key, result);
            }
            return true;
        }

        bool NumberStringArrayExpression(int id) => owner.captures.IsNumberStringArrayExpression(id, C);

        Value NumberStringElement(int id, Node source)
        {
            var value = N(id).kind == NodeKind.Undefined ? OptionalNumberOperand(id, source) : Expression(id);
            if (value.Type is not ("f64" or "!tsnet.string") || value.Addition != null)
                throw RejectTyped(source, "Mixed array elements require a number or string");
            return value;
        }

        void StoreNumberStringElement(Value array, Value key, Value value) =>
            Effect(value.Type == "f64" ? "__tsnet_number_string_write_number" : "__tsnet_number_string_write_string",
                array, key, Pack(value));

        Value NewRawNumberStringArray(int length)
        {
            var size = Instruction($"arith.constant {length} : index", "index");
            return Instruction($"memref.alloc({size.Name}) : {MlirCapturePlan.RawNumberStringArrayStorage}",
                MlirCapturePlan.RawNumberStringArrayStorage);
        }

        Value RawNumberStringArraySize(Value array)
        {
            var zero = Instruction("arith.constant 0 : index", "index");
            var size = Instruction($"memref.dim {array.Name}, {zero.Name} : {array.Type}", "index");
            return Instruction($"arith.index_cast {size.Name} : index to i32", "i32");
        }

        Value RawNumberStringArrayRead(Value array, string index)
        {
            var offset = Instruction($"arith.index_cast {index} : i32 to index", "index");
            return Instruction($"memref.load {array.Name}[{offset.Name}] : {array.Type}", PrimitiveValueStorage);
        }
    }
}
