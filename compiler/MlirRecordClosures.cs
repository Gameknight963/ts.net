using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, int> RecordClosureCalls = [];
    internal readonly HashSet<int> VoidRecordClosures = [];

    sealed record RecordClosure(Node Factory, Node Function, int Creation,
        int[] State, int[] Bindings, int[] Calls, int[] StoredValues,
        Dictionary<int, LocalArrow> DirectFunctions, int[] DeferredArguments, Dictionary<int, int> Origins,
        int[] SelfCalls);

    sealed record InactiveWrapper(int[] Creations, int[] Bindings, int[] Calls);

    sealed record LocalRecordFactory(int Declaration, int Owner, int[] EntryCalls,
        Dictionary<int, MlirPlainClasses.RootCallSites> Siblings);

    readonly record struct ConditionalClosure(int Condition, int Parameter, Node Otherwise, int Creation,
        int[] State = null, Dictionary<int, string> ParameterStorage = null);
    readonly record struct AbsentClosure(int Choice, int Parameter, int DeadArm);
    sealed record OuterCapture(Node Binding, int Owner, bool Primary, bool Alternate, MlirPlainClasses.Field Field);
    sealed record SnapshotSupplier(Node Function, Node Array, int Declaration);

    Dictionary<int, RecordClosure> FindRecordClosures(Compiler c,
        MlirPlainClasses.RootCallSites[] roots, ILookup<int, int> names, ILookup<int, int> functionValues,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, HashSet<int> module, int[] incoming,
        Dictionary<int, LocalRecordFactory> localFactories = null,
        Dictionary<int, ConditionalClosure> conditionalClosures = null,
        IReadOnlySet<int> liftedFactories = null,
        Dictionary<int, OuterCapture[]> wrapperCaptures = null,
        Dictionary<int, AbsentClosure> absentClosures = null)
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
            int factoryId = get_symbol(factory.symbol, c).function;
            bool lifted = liftedFactories?.Contains(factory.symbol) == true;
            var statements = List(body.children).SelectMany(id =>
                mutableScalars && IsDeclaratorGroup(id, incoming, c) ? List(N(id).children) : [id]).ToArray();
            if (statements.Length == 0 || !statements.Take(statements.Length - 1).All(id =>
                LocalDeclaration(id) && (mutableScalars || N(id).constant))) continue;
            var exit = N(statements[^1]);
            if (exit.kind != NodeKind.Return) continue;
            int creation = exit.left;
            int otherwiseId = 0;
            ConditionalClosure conditional = default;
            AbsentClosure absent = default;
            if (absentClosures != null)
            {
                if (N(creation) is not { kind: NodeKind.Conditional, fourth: 0 } branch || incoming[creation] != 1 ||
                    N(branch.left) is not { kind: NodeKind.Name } condition || incoming[branch.left] != 1 ||
                    !List(factory.children).Any(id => N(id).symbol == condition.symbol &&
                        MlirPlainClasses.OptionalRecordCandidate(N(id), c)) ||
                    !ClosureArm(branch.right, out _) ||
                    !names[condition.symbol].All(read => read == branch.left || Inside(read, branch.right))) continue;
                absent = new(creation, condition.symbol, branch.right);
                creation = branch.third;
            }
            if (conditionalClosures != null && N(creation) is { kind: NodeKind.Conditional } choice)
            {
                var condition = N(choice.left);
                if (incoming[creation] != 1 || choice.fourth != 0 ||
                    condition.kind != NodeKind.Name ||
                    !List(factory.children).Any(id => N(id).symbol == condition.symbol &&
                        MlirPlainClasses.OptionalRecordCandidate(N(id), c)) ||
                    !ClosureArm(choice.third, out var otherwise)) continue;
                otherwiseId = get_symbol(otherwise.symbol, c).function;
                namesByOwner ??= names.SelectMany(group => group).ToLookup(Owner);
                if (!lifted && namesByOwner[otherwiseId].Any(read => declarations[N(read).symbol].Any(entry =>
                    entry.Value.Scope != 0 && Owner(entry.Key) != otherwiseId && Owner(entry.Key) != factoryId))) continue;
                conditional = new(creation, condition.symbol, otherwise, choice.third);
                creation = choice.right;
            }
            if (!ClosureArm(creation, out var function)) continue;
            var value = N(creation);
            // A lifted factory's own capture list excludes references from its returned arrows.
            var deferredArguments = new HashSet<int>();
            OuterCapture[] fromParent = lifted && absentClosures == null
                ? PlanOuterCaptures(factoryId, sites, value.left, otherwiseId, deferredArguments) : [];
            if (fromParent == null) continue;
            if (absentClosures != null && names.SelectMany(group => group).Any(read =>
                Inside(read, value.left) && declarations[N(read).symbol].Any(entry =>
                    entry.Value.Scope != 0 && !Inside(entry.Key, value.left)))) continue;
            var parameters = List(function.children).Select(N).ToArray();
            if (mutableScalars && (TypedClosures.ContainsKey(function.symbol) ||
                    function.type == 0 || ScalarClosureStorage(function, c) == null) ||
                parameters.Any(p => !OrdinaryForwardingParameter(p) || p.type == 0 ||
                    ScalarClosureStorage(p, c) == null && (!mutableScalars || !ReadOnlyRowParameter(p)) &&
                    (conditional.Otherwise.symbol == 0 || get_type(p.type, c).kind != TypeKind.Any))) continue;

            var selfCalls = new List<int>();
            if (mutableScalars && !is_text(get_token(value.token, c).text, "arrow function", c))
            {
                if (!function.constant || function.third == 0 ||
                    !is_text(get_token(N(function.third).token, c).text, "function prototype", c) ||
                    !names[function.symbol].All(DirectSelfCall)) continue;
            }
            else if (function.third != 0 || names.Contains(function.symbol)) continue;

            int[] state = absentClosures != null ? [] : List(factory.children).Concat(statements.Take(statements.Length - 1))
                .Where(id => Captured.Contains(N(id).symbol)).ToArray();
            bool isLocalFactory = localFactories?.ContainsKey(factory.symbol) == true;
            // A local factory can close over caller-owned values; its fields are added below.
            if ((absentClosures == null && state.Length == 0 && !isLocalFactory) ||
                state.Select(id => N(id).name).Distinct().Count() != state.Length ||
                mutableScalars && !state.All(id => ScalarClosureStorage(N(id), c) != null) ||
                !state.All(ValidCapture)) continue;
            if (otherwiseId != 0)
            {
                conditional = conditional with
                {
                    State = state.Where(id => ReadBy(id, otherwiseId)).ToArray()
                };
                state = state.Where(id => ReadBy(id, value.left)).ToArray();
            }

            Dictionary<int, LocalArrow> directFunctions = null;
            var sharedCells = new Dictionary<int, MlirPlainClasses.Field>();
            if (localFactories?.GetValueOrDefault(factory.symbol) is {} local)
            {
                int outer = local.Owner;
                int bindingSymbol = N(local.Declaration).symbol;
                if (!local.EntryCalls.All(call => Follows(local.Declaration, call))) continue;
                var oldCaptures = LocalArrowFunctions.GetValueOrDefault(factory.symbol)?.Captures ?? [];
                var forwarded = new List<Node>(oldCaptures);
                var fields = new List<int>(state);
                var siblingCaptures = local.Siblings.ToDictionary(
                    pair => get_symbol(pair.Value.Function.symbol, c).function,
                    pair => new List<Node>(LocalArrowFunctions.GetValueOrDefault(pair.Value.Function.symbol)?.Captures ?? []));
                if (siblingCaptures.Count != 0 && forwarded.Concat(siblingCaptures.Values.SelectMany(nodes => nodes))
                    .Any(node => LocalArrowCells.ContainsKey(node.symbol) || ScalarClosureStorage(node, c) == null))
                    continue;
                var groupOwners = siblingCaptures.Keys.ToHashSet();
                groupOwners.Add(factoryId);
                groupOwners.Add(value.left);
                groupOwners.Add(outer);
                bool valid = true;
                foreach (int symbol in groupOwners.Where(id => id != outer).SelectMany(id => namesByOwner[id])
                    .Select(read => N(read).symbol).Where(symbol => symbol != bindingSymbol).Distinct())
                {
                    if (siblingCaptures.Count == 0 && !Captured.Contains(symbol) || !declarations.Contains(symbol)) continue;
                    var group = declarations[symbol];
                    if (group.Count() != 1) { valid = false; break; }
                    var (id, declared) = group.Single();
                    if (Owner(id) != outer) continue;
                    string scalarStorage = ScalarClosureStorage(declared.Storage, c);
                    var record = PlainClasses.LocalInstances.GetValueOrDefault(symbol);
                    bool sharedScalar = !declared.IsParameter && !declared.Source.constant &&
                        (scalarStorage is "!tsnet.number" or "!tsnet.optional_boolean");
                    if (declared.IsVar || scalarStorage == null && record == null ||
                        (declared.IsParameter ? !OrdinaryForwardingParameter(declared.Source) :
                            !LocalDeclaration(id) || !local.EntryCalls.All(call => Follows(id, call)) ||
                            !declared.Source.constant && !sharedScalar) ||
                        names[symbol].Any(read => incoming[read] != 1 || WritesBinding(read, allowWrite: sharedScalar) ||
                            !declared.IsParameter && Owner(read) == outer && !Follows(id, read) ||
                            !groupOwners.Contains(Owner(read))))
                    {
                        valid = false;
                        break;
                    }
                    if (sharedScalar)
                        sharedCells.TryAdd(symbol, new(declared.Storage.name, 0, scalarStorage));
                    var readers = names[symbol].Select(Owner).ToHashSet();
                    if (readers.Contains(factoryId) || readers.Contains(value.left)) forwarded.Add(declared.Storage);
                    if (readers.Contains(value.left)) fields.Add(id);
                    foreach (var (caller, captures) in siblingCaptures)
                        if (readers.Contains(caller)) captures.Add(declared.Storage);
                }
                if (!valid || fields.Count == 0 || fields.Select(id => N(id).name).Distinct().Count() != fields.Count) continue;
                state = fields.ToArray();
                directFunctions = new() { [bindingSymbol] = new(factorySites, forwarded.DistinctBy(node => node.symbol).ToArray()) };
                foreach (var (binding, sibling) in local.Siblings)
                {
                    int caller = get_symbol(sibling.Function.symbol, c).function;
                    if (!sibling.Calls.All(call => Follows(declarations[binding].Single().Key, call)))
                    {
                        valid = false;
                        break;
                    }
                    directFunctions.Add(binding, new(sibling,
                        siblingCaptures[caller].Concat(forwarded).DistinctBy(node => node.symbol).ToArray()));
                }
                if (!valid) continue;
            }

            var calls = new HashSet<int>();
            var bindings = new HashSet<int>();
            var storedValues = new HashSet<int>();
            Dictionary<int, int> origins = conditional.Otherwise.symbol != 0 ? [] : null;
            var uses = new Queue<(int Use, int Origin)>(sites.Select(site => (site, site)));
            bool closed = true;
            while (uses.TryDequeue(out var use))
            {
                var (id, origin) = use;
                int parent = Parent(id);
                var consumer = N(parent);
                if (incoming[id] != 1 || consumer.left != id) { closed = false; break; }
                if (consumer is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } && incoming[parent] == 1)
                {
                    var actuals = List(consumer.children).Select(N).ToArray();
                    bool exactArity = absentClosures == null ||
                        !is_text(get_token(value.token, c).text, "arrow function", c);
                    if (actuals.Length < parameters.Length || exactArity && actuals.Length != parameters.Length ||
                        actuals.Any(arg => arg.kind == NodeKind.Spread) ||
                        !calls.Add(parent)) { closed = false; break; }
                    origins?.Add(parent, origin);
                    continue;
                }
                if (!mutableScalars && consumer.kind == NodeKind.Property && N(Parent(parent)).kind == NodeKind.Object &&
                    incoming[parent] == 1 && storedValues.Add(id)) continue;
                if (!LocalDeclaration(parent) || !bindings.Add(parent) ||
                    PlainClasses.Instances.ContainsKey(consumer.symbol) || PlainClasses.LocalInstances.ContainsKey(consumer.symbol))
                { closed = false; break; }
                var binding = Declarations[parent];
                bool helperCapture = Captured.Contains(consumer.symbol) && consumer.constant &&
                    (conditional.Otherwise.symbol != 0 || absentClosures != null) &&
                    localArrowReaders.ContainsKey(consumer.symbol);
                if (module.Contains(parent) ? !consumer.constant : binding.Scope == 0 ||
                    Captured.Contains(consumer.symbol) && !helperCapture ||
                    !names[consumer.symbol].All(read => Follows(parent, read) ||
                        helperCapture && (Owner(read) == Owner(parent)
                            ? BindingPrecedes(parent, read, incoming, c) : DirectConsumer(read))))
                { closed = false; break; }
                origins?.Add(parent, origin);
                foreach (int read in names[consumer.symbol]) uses.Enqueue((read, origin));
            }
            if (closed && (calls.Count != 0 || storedValues.Count != 0))
            {
                foreach (var (symbol, cell) in sharedCells) LocalArrowCells.TryAdd(symbol, cell);
                closures.Add(function.symbol, new(factory, function, creation,
                    state, bindings.ToArray(), calls.ToArray(), storedValues.ToArray(), directFunctions,
                    deferredArguments.ToArray(), origins, selfCalls.ToArray()));
                if (conditional.Otherwise.symbol != 0) conditionalClosures.Add(function.symbol, conditional);
                if (absentClosures != null) absentClosures.Add(function.symbol, absent);
                if (fromParent.Length != 0) wrapperCaptures.Add(function.symbol, fromParent);
            }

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
                    if (scope == value.left || otherwiseId != 0 && scope == otherwiseId) usedByClosure = true;
                    else if (scope != factoryId || !parameter &&
                        !(mutableScalars ? BindingPrecedes(id, read, incoming, c) : Follows(id, read))) return false;
                }
                return usedByClosure;
            }

            bool ReadBy(int declaration, int function) => names[N(declaration).symbol].Any(read => Owner(read) == function);

            bool DirectSelfCall(int read)
            {
                if (!DirectConsumer(read) || Owner(read) != value.left ||
                    !InsideFunctionBody(read, value.left, incoming, c)) return false;
                var arguments = List(N(Parent(read)).children).ToArray();
                if (arguments.Length != parameters.Length || arguments.Any(id => N(id).kind == NodeKind.Spread))
                    return false;
                selfCalls.Add(Parent(read));
                return true;
            }

            bool DirectConsumer(int read)
            {
                int call = Parent(read);
                return incoming[read] == 1 && incoming[call] == 1 &&
                    N(call) is { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } invocation &&
                    invocation.left == read;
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

        OuterCapture[] PlanOuterCaptures(int factory, int[] sites, int primary, int alternate,
            HashSet<int> deferredArguments)
        {
            int enclosing = Owner(Parent(factory));
            var used = new Dictionary<int, (int Declaration, bool Primary, bool Alternate)>();
            if (!AddArm(primary, true) || alternate != 0 && !AddArm(alternate, false)) return null;
            var captures = new List<OuterCapture>();
            foreach (var (symbol, use) in used)
            {
                var binding = Declarations[use.Declaration];
                bool parameter = binding.IsParameter;
                if (binding.IsVar || binding.Storage.name == 0 || OmittedParameters.Contains(symbol) ||
                    (parameter ? !OrdinaryForwardingParameter(binding.Source) :
                        !LocalDeclaration(use.Declaration) ||
                        sites.Any(site => !BindingPrecedes(use.Declaration, site, incoming, c))) ||
                    names[symbol].Any(read => incoming[read] != 1 || WritesBinding(read, allowWrite: true) ||
                        !parameter && Owner(read) == enclosing && !BindingPrecedes(use.Declaration, read, incoming, c)))
                    return null;

                string storage = ScalarClosureStorage(binding.Storage, c);
                var record = PlainClasses.LocalInstances.GetValueOrDefault(symbol);
                bool mutable = names[symbol].Any(read => WritesBinding(read, allowWrite: false));
                MlirPlainClasses.Field field;
                int name = binding.Storage.name;
                if (mutable)
                {
                    int block = Parent(use.Declaration), body = N(enclosing).left;
                    if (parameter || binding.Source.constant || storage is not ("!tsnet.number" or "!tsnet.optional_boolean") ||
                        block != body && (Parent(block) != body || !IsDeclaratorGroup(block, incoming, c))) return null;
                    var cell = new MlirPlainClasses.Field(name, 0, storage);
                    field = new(name, 0, "!tsnet.clr_record", Nested: [cell], SharedCell: true);
                }
                else if (storage != null) field = new(name, 0, storage);
                else if (record != null) field = new(name, 0, "!tsnet.clr_record", Nested: record);
                else return null;
                captures.Add(new(binding.Storage, enclosing, use.Primary, use.Alternate, field));
            }
            return captures.ToArray();

            bool AddArm(int arm, bool primaryArm)
            {
                foreach (var group in names)
                foreach (int read in group)
                {
                    if (!Inside(read, arm) || !declarations.Contains(group.Key)) continue;
                    foreach (var (id, binding) in declarations[group.Key])
                    {
                        if (binding.Scope == 0 || Owner(id) == factory || Inside(id, arm)) continue;
                        if (Owner(read) != arm && TryDeferArrow(read, arm)) continue;
                        if (Owner(id) != enclosing || Owner(read) != arm || declarations[group.Key].Count() != 1)
                            return false;
                        var existing = used.GetValueOrDefault(group.Key);
                        used[group.Key] = (id, primaryArm || existing.Primary, !primaryArm || existing.Alternate);
                    }
                }
                return true;
            }

            bool TryDeferArrow(int read, int arm)
            {
                for (int id = read; id != arm && id != 0; id = Parent(id))
                {
                    if (incoming[id] != 1) return false;
                    int parent = Parent(id);
                    if (N(parent) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call ||
                        N(call.left) is not { kind: NodeKind.Name } callback ||
                        !List(N(factory).children).Any(parameter => N(parameter).symbol == callback.symbol) ||
                        !List(call.children).Contains(id) || !ClosureArm(id, out _) ||
                        !is_text(get_token(N(id).token, c).text, "arrow function", c)) continue;
                    deferredArguments.Add(id);
                    return true;
                }
                return false;
            }
        }

        bool Inside(int id, int region)
        {
            while (id != 0 && id != region) id = Parent(id);
            return id == region;
        }

        bool ClosureArm(int creation, out Node function)
        {
            function = default;
            if (N(creation) is not { kind: NodeKind.FunctionValue, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } value || incoming[creation] != 1 ||
                functionValues[value.symbol].Count() != 1 || !mutableScalars && names.Contains(value.symbol) ||
                value.left != get_symbol(value.symbol, c).function || Parent(value.left) != creation) return false;
            function = N(value.left);
            return function is { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0,
                internal_continuation: false } && function.symbol == value.symbol &&
                (mutableScalars || function.third == 0) &&
                !PlainClasses.Methods.Contains(function.symbol);
        }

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

    void PlanReturnedCallbackWrappers(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var capturedReads = ids.Where(id => N(id) is { kind: NodeKind.Name } name &&
                Captured.Contains(name.symbol))
            .ToLookup(Owner);
        var functionsWithThis = ids.Where(id => N(id).kind == NodeKind.ResolveThis).Select(Owner).ToHashSet();
        bool hasInlineCallbackCaptures = ids.Any(id => N(id) is
                { kind: NodeKind.FunctionValue, left: not 0 } value &&
            N(Parents.at(id)).kind == NodeKind.Call && capturedReads.Contains(value.left));
        bool hasTypedRecordCallbacks = PlainClasses.RecordLiterals.Values.Any(fields =>
            fields.Any(field => field.CallbackSignature.symbol != 0));
        if (!hasTypedRecordCallbacks && !hasInlineCallbackCaptures &&
            !Declarations.Values.Any(binding => binding.IsParameter && Captured.Contains(binding.Storage.symbol) &&
            get_type(binding.Storage.type, c).kind is TypeKind.Any or TypeKind.Unknown or TypeKind.Shape or
                TypeKind.RecordUnion or TypeKind.Array) && PlainClasses.RequiredPrimitiveRecordParameters.Count == 0) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c)))
        {
            if (PlainClasses.RequiredPrimitiveRecordParameters.Count != 0)
                throw new MlirTypedRejectionException(
                    "Dynamic code is disabled. A primitive record field needs a closed typed callback producer.");
            return;
        }
        ILookup<int, int> referencesByFunction = null;
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var localSites = LocalArrowFunctions.Values.Where(arrow => arrow.Captures.Length == 0)
            .Select(arrow => arrow.Sites).ToArray();
        var liftedFactories = localSites.Select(sites => sites.Function.symbol).ToHashSet();
        var roots = MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming)
            .Concat(localSites).DistinctBy(sites => sites.Function.symbol).ToArray();
        var conditionalClosures = new Dictionary<int, ConditionalClosure>();
        var wrapperCaptures = new Dictionary<int, OuterCapture[]>();
        var closures = FindRecordClosures(c, roots, names, values, declarations, module, incoming,
            conditionalClosures: conditionalClosures, liftedFactories: liftedFactories, wrapperCaptures: wrapperCaptures).Values
            .Where(closure => closure.StoredValues.Length == 0 && closure.Calls.Length != 0 &&
                closure.State.Any(id => Declarations[id].IsParameter && ScalarClosureStorage(N(id), c) == null))
            .ToArray();
        var absentClosures = new Dictionary<int, AbsentClosure>();
        var fallbacks = FindRecordClosures(c, roots, names, values, declarations, module, incoming,
            absentClosures: absentClosures).Values.Where(closure => closure.StoredValues.Length == 0 && closure.Calls.Length != 0)
            .ToArray();
        if (closures.Length == 0 && fallbacks.Length == 0 && !hasTypedRecordCallbacks && !hasInlineCallbackCaptures &&
            PlainClasses.RequiredPrimitiveRecordParameters.Count == 0) return;
        var sitesByFactory = roots.ToDictionary(sites => sites.Function.symbol);
        var suppliers = new Dictionary<int, SnapshotSupplier>();
        foreach (var closure in closures)
            foreach (int argument in closure.DeferredArguments)
                if (DescribeSupplier(closure, argument) is { } supplier) suppliers.TryAdd(argument, supplier);
        var supplierArguments = suppliers.Keys.ToHashSet();
        var primitiveArguments = new HashSet<int>();
        foreach (var closure in closures)
        {
            if (!conditionalClosures.ContainsKey(closure.Function.symbol)) continue;
            var inputs = closure.Calls.Select(call =>
                MlirPlainClasses.CallbackNodes(c, N(call).children).ToArray()).ToArray();
            int position = 0;
            foreach (int parameterId in MlirPlainClasses.CallbackNodes(c, closure.Function.children))
            {
                var parameter = N(parameterId);
                int index = position++;
                if (parameter.type == 0 || get_type(parameter.type, c).kind != TypeKind.Any ||
                    declarations[parameter.symbol].Count() != 1 || Captured.Contains(parameter.symbol) ||
                    !names[parameter.symbol].All(read => incoming[read] == 1 &&
                        N(Parents.at(read)) is { kind: NodeKind.Call } call && call.left != read &&
                        MlirPlainClasses.CallbackNodes(c, call.children).Contains(read))) continue;
                var kinds = inputs.Select(site => index < site.Length ? PrimitiveProducer(site[index]) : null).Distinct().ToArray();
                if (kinds.Length > 1 && !kinds.Contains(null)) primitiveArguments.Add(parameter.symbol);
            }
        }
        var inspectors = new Dictionary<int, (int[] Inputs, MlirPlainClasses.PrimitiveUse Uses)>();
        var inspectorInputs = new Dictionary<int, int>();
        var requestedInspectors = new HashSet<int>();
        var primitiveHelperFormals = new Dictionary<int, int>();
        var storedPrimitives = PlainClasses.PrimitiveRecordInputs.Select(id => N(id).symbol).ToHashSet();
        foreach (var helper in ProvisionalVisitorHelpers.Values)
        {
            var sites = helper.Arrow.Sites;
            int index = 0;
            foreach (int id in MlirPlainClasses.CallbackNodes(c, sites.Function.children))
            {
                var formal = N(id);
                int position = index++;
                if (!storedPrimitives.Contains(formal.symbol) || Captured.Contains(formal.symbol) ||
                    !OrdinaryForwardingParameter(formal) || sites.Arguments.Any(args =>
                        position >= args.Length || args[position] == 0 || incoming[args[position]] != 1) ||
                    MlirPlainClasses.PrimitiveCallbackReads(formal.symbol, names[formal.symbol], c, this, incoming) is not {} uses)
                    continue;
                var inputs = sites.Arguments.Select(args => args[position]).ToArray();
                inspectors.Add(formal.symbol, (inputs, uses));
                primitiveHelperFormals.Add(formal.symbol, sites.Function.symbol);
                requestedInspectors.Add(formal.symbol);
                foreach (int input in inputs) inspectorInputs.Add(input, formal.symbol);
            }
        }
        if (primitiveArguments.Count != 0)
        {
            foreach (var sites in roots)
            {
                var function = sites.Function;
                if (!RootFunctions.ContainsKey(function.symbol) || function.children == 0 ||
                    ScalarClosureStorage(function, c) == null) continue;
                var formal = N(function.children);
                if (formal.next != 0 || formal.constant || !OrdinaryForwardingParameter(formal) ||
                    formal.type == 0 || get_type(formal.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                    Captured.Contains(formal.symbol) || declarations[formal.symbol].Count() != 1 ||
                    BindingAlreadyTyped(formal.symbol) ||
                    sites.Arguments.Any(args => args.Length != 1 || args[0] == 0 || incoming[args[0]] != 1) ||
                    MlirPlainClasses.PrimitiveCallbackReads(formal.symbol, names[formal.symbol], c, this, incoming) is not {} uses)
                    continue;
                var inputs = sites.Arguments.Select(args => args[0]).ToArray();
                inspectors.Add(formal.symbol, (inputs, uses));
                foreach (int input in inputs) inspectorInputs.Add(input, formal.symbol);
            }
        }
        var factories = closures.Select(closure => closure.Factory.symbol).ToHashSet();
        var parameters = closures.SelectMany(closure => closure.State)
            .Where(id => Declarations[id].IsParameter).Select(id => N(id).symbol).ToHashSet();
        parameters.UnionWith(fallbacks.Select(closure => absentClosures[closure.Function.symbol].Parameter));
        var guardedCreations = conditionalClosures.ToDictionary(entry => entry.Value.Parameter,
            entry => (entry.Value.Condition, get_symbol(entry.Key, c).function));
        var discardedReturns = closures.Where(closure => ScalarClosureStorage(closure.Function, c) == null &&
            closure.Calls.All(call => MlirPlainClasses.IsDiscardedExpression(call, c, this, incoming)))
            .Select(closure => get_symbol(closure.Function.symbol, c).function).ToHashSet();
        var adopted = new Dictionary<int, (OuterCapture Capture, HashSet<int> Readers)>();
        var erasedOwners = new HashSet<int>();
        var provenPrimitiveCallbackParameters = new HashSet<int>();
        PlanWrappers();
        var recordRoots = MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming,
                canOmit: MlirPlainClasses.OrdinaryDefaultParameter, supportsDefault: MlirPlainClasses.OrdinaryDefaultParameter)
            .Concat(localSites).DistinctBy(sites => sites.Function.symbol);
        foreach (var record in PlainClasses.FindCallbackFieldRecords(c, this, roots, recordRoots, names, incoming, parameters))
            PlanWrappers(record);
        foreach (var (parameter, target) in PlainClasses.RequiredPrimitiveRecordParameters)
            if (!provenPrimitiveCallbackParameters.Contains(parameter) ||
                ClosedScalarParameters.GetValueOrDefault(parameter) != PrimitiveValueStorage ||
                !TypedCallbackTargets.Contains(target))
                throw new MlirTypedRejectionException(
                    "Dynamic code is disabled. A primitive record field needs a closed typed callback producer.");
        foreach (int inspector in requestedInspectors)
            if (ClosedScalarParameters.ContainsKey(inspector) || BindingAlreadyTyped(inspector) ||
                primitiveHelperFormals.TryGetValue(inspector, out int helper) && !LocalArrowFunctions.ContainsKey(helper) ||
                inspectors[inspector].Inputs.Any(id => PrimitiveProducer(id) == null &&
                    (N(id).kind != NodeKind.Name ||
                        ClosedScalarParameters.GetValueOrDefault(N(id).symbol) != PrimitiveValueStorage)))
                throw new MlirTypedRejectionException(
                    "Dynamic code is disabled. A primitive inspection helper has a call that can receive a general value.");
        foreach (int inspector in requestedInspectors) SelectPrimitiveParameter(inspector, inspectors[inspector].Uses);
        var released = new List<int>();
        if (erasedOwners.Count != 0)
            Captured.RemoveWhere(symbol =>
            {
                if (!names[symbol].Any(read => erasedOwners.Contains(Owner(read))))
                    return declarations[symbol].Count() == 1 && erasedOwners.Contains(Owner(declarations[symbol].Single().Key));
                int owner = declarations[symbol].Count() == 1 ? Owner(declarations[symbol].Single().Key) : 0;
                if (!names[symbol].All(read => owner != 0 && Owner(read) == owner || erasedOwners.Contains(Owner(read))))
                    return false;
                if (owner != 0 && !erasedOwners.Contains(owner)) released.Add(symbol);
                return true;
            });
        var directCandidates = adopted.Count == 0 ? null :
            localArrowCandidates.Values.ToLookup(arrow => arrow.Sites.Function.symbol);
        foreach (var (symbol, entry) in adopted)
        {
            var (capture, readers) = entry;
            var remaining = names[symbol].Select(Owner).Where(scope =>
                    scope != capture.Owner && !readers.Contains(scope) && !erasedOwners.Contains(scope))
                .Select(scope => N(scope).symbol).Where(function =>
                    !LocalArrowFunctions.TryGetValue(function, out var direct) ||
                    !direct.Captures.Any(binding => binding.symbol == symbol)).ToHashSet();
            if (remaining.Count != 0)
            {
                // Keep the record capture pending until the remaining direct helpers are selected.
                if (!capture.Field.SharedCell && (LocalRecordCaptures.Contains(symbol) ||
                    capture.Field.Storage == NumberStringArrayStorage) &&
                    remaining.All(function => directCandidates[function].Count() == 1 &&
                        directCandidates[function].Single().Captures.Any(binding => binding.symbol == symbol)))
                    localArrowReaders[symbol] = remaining;
                Captured.Add(symbol);
                continue;
            }
            if (capture.Field.SharedCell && !LocalArrowCells.TryAdd(symbol, capture.Field.Nested[0]) &&
                LocalArrowCells[symbol] != capture.Field.Nested[0])
            {
                Captured.Add(symbol);
                continue;
            }
            Captured.Remove(symbol);
        }
        foreach (int symbol in released)
            if (!Captured.Contains(symbol)) SelectReleasedArray(symbol);
        if (erasedOwners.Count != 0 && localArrowScalarArrayCandidates.Count != 0)
        {
            var arrowsByBody = localArrowCandidates.Values.ToDictionary(arrow => get_symbol(arrow.Sites.Function.symbol, c).function);
            foreach (int symbol in localArrowScalarArrayCandidates.Keys)
            {
                if (!Captured.Contains(symbol) || !names[symbol].Any(read => erasedOwners.Contains(Owner(read)))) continue;
                int declaringOwner = Owner(declarations[symbol].Single().Key);
                if (erasedOwners.Contains(declaringOwner)) continue;
                TrySetLocalArrowReaders(symbol,
                    names[symbol].Select(Owner).Where(reader => reader != declaringOwner && !erasedOwners.Contains(reader)),
                    arrowsByBody, c);
            }
        }

        string PrimitiveProducer(int id)
        {
            if (incoming[id] != 1) return null;
            var node = N(id);
            if (node.kind == NodeKind.Null && node.left == 0) return "null";
            if (node.kind == NodeKind.Undefined) return "undefined";
            return ScalarClosureStorage(node, c);
        }

        SnapshotSupplier DescribeSupplier(RecordClosure closure, int id)
        {
            var value = N(id);
            var function = N(value.left);
            if (function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0,
                    fourth: 0, children: 0, internal_continuation: false } || incoming[id] != 1 ||
                function.symbol != value.symbol || !is_text(get_token(value.token, c).text, "arrow function", c))
                return null;
            var body = N(function.left);
            var exit = body.kind == NodeKind.Block ? N(body.children) : body;
            if (exit is not { kind: NodeKind.Return, left: not 0, next: 0 } || N(exit.left).children != 0) return null;
            int receiver = MethodReceiver(N(exit.left), "slice", c);
            if (receiver == 0 || incoming[N(exit.left).left] != 1 || incoming[receiver] != 1 ||
                N(receiver) is not { kind: NodeKind.Name } name ||
                declarations[name.symbol].Count() != 1) return null;
            var declaration = declarations[name.symbol].Single();
            int factory = get_symbol(closure.Factory.symbol, c).function;
            if (Owner(declaration.Key) == 0 || Owner(declaration.Key) != Owner(Parents.at(factory)) ||
                declaration.Value is not { IsParameter: false, IsVar: false, Source:
                    { kind: NodeKind.Variable, constant: true, left: not 0, fourth: 0 } array } ||
                !c.NumberStringArrayLiteralHints.Contains(declaration.Key) || !IsNumberStringArrayLiteral(array.left, c) ||
                TypedArrayBindings.TryGetValue(array.symbol, out string arrayStorage) && arrayStorage != NumberStringArrayStorage ||
                !sitesByFactory[closure.Factory.symbol].Calls.All(site => BindingPrecedes(declaration.Key, site, incoming, c)))
                return null;
            return new(function, array, declaration.Key);
        }

        OuterCapture[] ParentCaptures(RecordClosure closure, IEnumerable<MlirPlainClasses.CallbackGroup> groups)
        {
            var parent = wrapperCaptures.GetValueOrDefault(closure.Function.symbol) ?? [];
            var arrays = groups.SelectMany(group => group.SupplierParameters?.Values ?? Enumerable.Empty<int>())
                .Select(argument => suppliers[argument]).DistinctBy(supplier => supplier.Array.symbol)
                .Where(supplier => !parent.Any(capture => capture.Binding.symbol == supplier.Array.symbol));
            return [..parent, ..arrays.Select(supplier => new OuterCapture(supplier.Array, Owner(supplier.Declaration),
                true, false, new(supplier.Array.name, 0, NumberStringArrayStorage)))];
        }

        void SelectReleasedArray(int symbol)
        {
            var (declaration, binding) = declarations[symbol].Single();
            if (binding.IsParameter || binding.IsVar || binding.Scope == 0 ||
                binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0, fourth: 0, type: not 0 } array ||
                BindingAlreadyTyped(symbol) || PlainClasses.Lists.ContainsKey(symbol) ||
                LocalArrowCells.ContainsKey(symbol) || incoming[array.left] != 1) return;
            if (c.NumberStringArrayLiteralHints.Contains(declaration) && IsNumberStringArrayLiteral(array.left, c))
            {
                NumberStringArrayLiterals.Add(array.left);
                TypedArrayBindings.Add(symbol, NumberStringArrayStorage);
                return;
            }
            var type = get_type(array.type, c);
            if (type is not { kind: TypeKind.Array, element: not 0 }) return;
            var element = get_type(type.element, c).kind;
            // The early array pass skipped this binding while its nested reader was still live.
            if (SelectScalarArrayLiteral(array.left, element, c))
                TypedArrayBindings.Add(symbol, element == TypeKind.Number ? NumericArrayStorage : StringArrayStorage);
        }

        void PlanWrappers(MlirPlainClasses.CallbackFieldRecord record = null)
        {
            if (record != null && (BindingAlreadyTyped(record.Parameter) || RegExpBindings.Contains(record.Parameter) ||
                ByteRecordBindings.Contains(record.Parameter) || PlainClasses.TupleMaps.ContainsKey(record.Parameter) ||
                record.Bindings.Keys.Any(symbol => BindingAlreadyTyped(symbol) || RegExpBindings.Contains(symbol) ||
                    ByteRecordBindings.Contains(symbol) || PlainClasses.TupleMaps.ContainsKey(symbol) ||
                    PlainClasses.Lists.ContainsKey(symbol) || PlainClasses.NestedRowBindings.ContainsKey(symbol)) ||
                record.Literals.Keys.Any(id => PlainClasses.RecordLiterals.ContainsKey(id) || PlainClasses.RecordInitializers.ContainsKey(id)))) return;
            var fieldParameters = record?.Reads.Values.Select(read => read.CallbackParameter).ToHashSet();
            var fieldActuals = record?.Actuals();
            var candidates = record == null ? closures : closures.Where(closure =>
                closure.State.Any(id => fieldParameters.Contains(N(id).symbol))).ToArray();
            var candidateFactories = record == null ? factories :
                candidates.Select(closure => closure.Factory.symbol).ToHashSet();
            var routedScalars = record == null ? null : FindRoutedScalars(candidates, fieldActuals);
            var callbacks = MlirPlainClasses.FindCallbacks(c, this, names, values, incoming, module,
                roots.Where(root => candidateFactories.Contains(root.Function.symbol)), closureCaptures: parameters,
                guardedCreations: guardedCreations, discardedReturns: discardedReturns, callbackFieldActuals: fieldActuals,
                suppliers: supplierArguments, primitiveArguments: primitiveArguments, routedScalars: routedScalars,
                inspectorInputs: inspectorInputs)
                .Where(group => parameters.Contains(group.Parameter) && group.Targets.All(target =>
                    (group.ReturnsVoid || ScalarClosureStorage(target, c) != null ||
                        group.UndefinedBooleanTargets?.Contains(target.symbol) == true) &&
                    MlirPlainClasses.CallbackNodes(c, target.children).All(id => ScalarClosureStorage(N(id), c) != null ||
                        group.SupplierParameters?.ContainsKey(N(id).symbol) == true ||
                        group.PrimitiveParameters?.ContainsKey(N(id).symbol) == true)))
                .ToDictionary(group => group.Parameter);
            var pending = new List<(RecordClosure Closure, Dictionary<int, MlirPlainClasses.Field> State,
                List<MlirPlainClasses.CallbackGroup> Groups, ConditionalClosure Conditional, bool ReturnsVoid, int[] DeadOwners,
                InactiveWrapper Inactive)>();
            foreach (var closure in candidates)
            {
                var inactive = record == null ? null : PlanInactiveOrigins(closure, fieldActuals);
                var active = inactive == null ? closure : closure with
                {
                    Calls = closure.Calls.Except(inactive.Calls).ToArray(),
                    Bindings = closure.Bindings.Except(inactive.Bindings).ToArray()
                };
                if (PlanClosure(active, callbacks) is not {} plan) continue;
                if (record == null) Publish(active, plan.State, plan.Groups, plan.Conditional, plan.ReturnsVoid, plan.DeadOwners);
                else pending.Add((active, plan.State, plan.Groups, plan.Conditional, plan.ReturnsVoid, plan.DeadOwners, inactive));
            }
            var pendingAbsent = new List<(RecordClosure Closure, AbsentClosure Choice, int[] ExplicitUndefined,
                int[] DeadOwners, bool ReturnsVoid)>();
            foreach (var fallback in fallbacks)
            {
                var choice = absentClosures[fallback.Function.symbol];
                if (record != null && !fieldParameters.Contains(choice.Parameter)) continue;
                if (PlanAbsent(fallback, choice, fieldActuals) is not {} plan) continue;
                if (record == null)
                    PublishAbsent(fallback, choice, plan.ExplicitUndefined, plan.DeadOwners, plan.ReturnsVoid);
                else pendingAbsent.Add((fallback, choice, plan.ExplicitUndefined, plan.DeadOwners, plan.ReturnsVoid));
            }
            if (record == null)
            {
                var directCallbackGroups = hasInlineCallbackCaptures
                    ? MlirPlainClasses.FindCallbacks(c, this, names, values, incoming, module, roots,
                        includeTypedTargets: true).ToArray()
                    : [];
                var boundReceiverTargets = SelectBoundReceiverCallbacks(directCallbackGroups);
                var directCallbackState = PlanInlineVisitorState(directCallbackGroups, out var directVisitorStates);
                PublishVisitorStates(directVisitorStates);
                var selectedTargets = directVisitorStates.SelectMany(state => state.Targets)
                    .Concat(directCallbackState.SelectMany(state => state.Targets))
                    .Concat(boundReceiverTargets).ToHashSet();
                foreach (var group in directCallbackGroups.Where(group =>
                    group.Targets.Any(target => selectedTargets.Contains(target.symbol))))
                    DirectCallbackCalls.ExceptWith(group.Calls);
                foreach (var (symbol, receiver, targets, helpers) in directCallbackState)
                {
                    if (!receiver.ListReceiver) LocalArrowCells.Add(symbol, receiver.State[symbol]);
                    Captured.Remove(symbol);
                    foreach (int target in targets)
                    {
                        CallbackReceiverBindings.Add(target, symbol);
                        PlainClasses.ClosureMethods.Add(target, receiver);
                        PlainClasses.Methods.Add(target);
                    }
                    foreach (int helper in helpers)
                    {
                        var arrow = ProvisionalVisitorHelpers[helper].Arrow;
                        SelectDirectLocalFunction(helper, arrow);
                        MarkVoidDirectArrow(arrow.Sites, c);
                        Captured.Remove(helper);
                    }
                }
                return;
            }

            // The record layout and every wrapper reading it share the same delegate ABI.
            var groups = pending.SelectMany(plan => plan.Groups).ToArray();
            var callbackState = PlanInlineVisitorState(groups, out var visitorStates);
            var absent = pendingAbsent.Select(plan => plan.Choice.Parameter).ToHashSet();
            var proved = groups.Where(group => group.Projection is { RequiresDelegate: true })
                .Select(group => group.Parameter).ToHashSet();
            proved.UnionWith(absent);
            var symbols = pending.SelectMany(plan =>
                    new[] { plan.Closure.Factory.symbol, plan.Closure.Function.symbol, plan.Conditional.Otherwise.symbol }
                        .Concat(plan.Closure.Bindings.Select(id => N(id).symbol))
                        .Concat(plan.Inactive?.Bindings.Select(id => N(id).symbol) ?? Enumerable.Empty<int>())
                        .Concat(plan.Conditional.ParameterStorage?.Keys ?? Enumerable.Empty<int>())
                        .Concat(plan.DeadOwners.Select(id => N(id).symbol)))
                .Concat(groups.SelectMany(group => new[] { group.Parameter, group.Projection?.Alias ?? 0 }
                    .Concat(group.Targets.Select(target => target.symbol))
                    .Concat(group.Bindings.Keys)
                    .Concat(group.BooleanResults?.Values ?? Enumerable.Empty<int>())
                    .Concat(group.SupplierParameters?.Keys ?? Enumerable.Empty<int>())
                    .Concat(group.PrimitiveParameters?.Keys ?? Enumerable.Empty<int>())
                    .Concat(group.SupplierParameters?.Values.Distinct().Select(id => suppliers[id].Function.symbol)
                        ?? Enumerable.Empty<int>())
                    .Concat(group.Projection?.Options.Keys ?? Enumerable.Empty<int>())))
                .Concat(pendingAbsent.SelectMany(plan =>
                    new[] { plan.Closure.Factory.symbol, plan.Closure.Function.symbol, plan.Choice.Parameter }
                        .Concat(plan.Closure.Bindings.Select(id => N(id).symbol))
                        .Concat(plan.DeadOwners.Select(id => N(id).symbol))))
                .Concat(record.Bindings.Keys).Append(record.Parameter)
                .Concat(callbackState.SelectMany(entry => entry.Helpers.SelectMany(helper =>
                    new[] { helper, ProvisionalVisitorHelpers[helper].Arrow.Sites.Function.symbol }).Append(entry.Symbol)))
                .Concat(visitorStates.SelectMany(entry => entry.Receiver.State.Keys.Concat(entry.Helpers.SelectMany(helper =>
                    new[] { helper, ProvisionalVisitorHelpers[helper].Arrow.Sites.Function.symbol }))));
            var expressions = pending.SelectMany(plan => plan.Closure.Calls.Concat(plan.Closure.DeferredArguments)
                    .Concat(plan.Inactive?.Calls ?? []).Concat(plan.Inactive?.Creations ?? []))
                .Concat(groups.SelectMany(group => group.Calls
                    .Concat(group.Projection?.Values.Keys ?? Enumerable.Empty<int>())
                    .Concat(group.SupplierParameters?.Keys.SelectMany(symbol => names[symbol].Select(Parents.at))
                        ?? Enumerable.Empty<int>())
                    .Concat(group.NamedArguments?.Keys ?? Enumerable.Empty<int>())))
                .Concat(pendingAbsent.SelectMany(plan => plan.Closure.Calls.Concat(plan.ExplicitUndefined)))
                .Concat(record.Reads.Keys)
                .Concat(callbackState.SelectMany(entry => entry.Helpers.SelectMany(helper =>
                    ProvisionalVisitorHelpers[helper].Arrow.Sites.Calls)))
                .Concat(visitorStates.SelectMany(entry => entry.Helpers.SelectMany(helper =>
                    ProvisionalVisitorHelpers[helper].Arrow.Sites.Calls)));
            if (!fieldParameters.IsSubsetOf(proved) || !UniqueClaims(symbols) || !UniqueClaims(expressions))
                return;
            PublishVisitorStates(visitorStates);
            foreach (var (symbol, receiver, targets, helpers) in callbackState)
            {
                if (!receiver.ListReceiver) LocalArrowCells.Add(symbol, receiver.State[symbol]);
                Captured.Remove(symbol);
                foreach (int target in targets)
                {
                    CallbackReceiverBindings.Add(target, symbol);
                    PlainClasses.ClosureMethods.Add(target, receiver);
                    PlainClasses.Methods.Add(target);
                }
                foreach (int helper in helpers)
                {
                    var arrow = ProvisionalVisitorHelpers[helper].Arrow;
                    SelectDirectLocalFunction(helper, arrow);
                    MarkVoidDirectArrow(arrow.Sites, c);
                    Captured.Remove(helper);
                }
            }
            record.Select(PlainClasses, callbacks, absent);
            Captured.ExceptWith(record.Bindings.Where(binding => binding.Value).Select(binding => binding.Key));
            foreach (var plan in pending)
            {
                Publish(plan.Closure, plan.State, plan.Groups, plan.Conditional, plan.ReturnsVoid, plan.DeadOwners);
                if (plan.Inactive != null) PublishInactive(plan.Inactive);
            }
            foreach (var plan in pendingAbsent)
                PublishAbsent(plan.Closure, plan.Choice, plan.ExplicitUndefined, plan.DeadOwners, plan.ReturnsVoid);

            static bool UniqueClaims(IEnumerable<int> claims)
            {
                var seen = new HashSet<int>();
                return claims.All(id => id == 0 || seen.Add(id));
            }
        }

        void PublishVisitorStates((int Enclosing, MlirPlainClasses.ClosureObject Receiver,
            int[] Targets, int[] Helpers)[] states)
        {
            foreach (var (enclosing, receiver, targets, helpers) in states)
            {
                VisitorStates.Add(enclosing, receiver);
                foreach (var (symbol, field) in receiver.State)
                {
                    VisitorStateFields.Add(symbol, field);
                    pendingVisitorThrowTokens.Remove(symbol);
                    if (field.Storage == NumberStringArrayStorage &&
                        !PlainClasses.PendingMixedArrayCaptures.Remove(symbol))
                    {
                        TypedArrayBindings.Add(symbol, NumberStringArrayStorage);
                        NumberStringArrayLiterals.Add(declarations[symbol].Single().Value.Source.left);
                    }
                    Captured.Remove(symbol);
                }
                foreach (int target in targets)
                {
                    VisitorStateCallbacks.Add(target);
                    PlainClasses.ClosureMethods.Add(target, receiver);
                    PlainClasses.Methods.Add(target);
                }
                foreach (int helper in helpers)
                {
                    var arrow = ProvisionalVisitorHelpers[helper].Arrow;
                    int target = arrow.Sites.Function.symbol;
                    PlainClasses.ClosureMethods.Add(target, receiver);
                    PlainClasses.Methods.Add(target);
                    SelectDirectLocalFunction(helper, arrow with { Captures = [], UsesVisitorState = true });
                    MarkVoidDirectArrow(arrow.Sites, c);
                    Captured.Remove(helper);
                }
            }
        }

        (int Symbol, MlirPlainClasses.ClosureObject Receiver, int[] Targets, int[] Helpers)[] PlanInlineVisitorState(
            MlirPlainClasses.CallbackGroup[] groups,
            out (int Enclosing, MlirPlainClasses.ClosureObject Receiver, int[] Targets, int[] Helpers)[] visitorStates)
        {
            visitorStates = [];
            if (groups.Length == 0 && !hasTypedRecordCallbacks) return [];
            referencesByFunction ??= names.SelectMany(group => group).ToLookup(Owner);
            bool hasEval = names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c));
            bool exposesPrototype = MayExposeObjectPrototype(c);
            var candidates = new List<(int Symbol, int Function, int Target, int[] Helpers)>();
            var visitorTargets = new List<(int Enclosing, int Function, int Target, int Creation, int[] Symbols, int[] Helpers)>();
            foreach (var field in PlainClasses.RecordLiterals.Values.SelectMany(layout => layout)
                .Where(field => field.CallbackSignature.symbol != 0).DistinctBy(field => field.Initializer))
            {
                int target = field.CallbackSignature.symbol;
                if (!TypedCallbackTargets.Contains(target) || values[target].Count() != 1 ||
                    PlainClasses.Methods.Contains(target) || PlainClasses.ClosureMethods.ContainsKey(target) ||
                    CallbackReceiverBindings.ContainsKey(target)) continue;
                int creation = values[target].Single();
                if (creation != field.Initializer) continue;
                int function = N(creation).left;
                int enclosing = Owner(creation);
                var outerSymbols = referencesByFunction[function].Select(read => N(read).symbol).Distinct()
                    .Where(symbol => declarations[symbol].Any(declaration =>
                        declaration.Value.Scope != 0 && Owner(declaration.Key) != function)).ToArray();
                var helpers = outerSymbols.Where(ProvisionalVisitorHelpers.ContainsKey).ToArray();
                if (helpers.Any(helper => !ProvisionalVisitorHelpers[helper].Callers.Contains(function))) continue;
                var stateSymbols = outerSymbols.Except(helpers).Concat(helpers.SelectMany(helper =>
                    ProvisionalVisitorHelpers[helper].Arrow.Captures.Select(capture => capture.symbol))).Distinct().ToArray();
                if (stateSymbols.Length != 0 && enclosing != 0 &&
                    InlineVisitorCreation(function, enclosing, c, incoming) == creation)
                    visitorTargets.Add((enclosing, function, target, creation, stateSymbols, helpers));
            }
            foreach (var group in groups)
            {
                bool projected = group.Projection is { RequiresDelegate: true };
                if (group.Projection != null && !projected) continue;
                foreach (var target in group.Targets)
                {
                    if (values[target.symbol].Count() != 1 || PlainClasses.Methods.Contains(target.symbol) ||
                        PlainClasses.ClosureMethods.ContainsKey(target.symbol) ||
                        CallbackReceiverBindings.ContainsKey(target.symbol)) continue;
                    int creation = values[target.symbol].Single();
                    if (projected ? !group.Projection.Values.ContainsKey(creation) :
                        !InlineCallbackArgument(group.Parameter, creation)) continue;
                    int function = N(creation).left;
                    int enclosing = Owner(creation);
                    var outerSymbols = referencesByFunction[function].Select(read => N(read).symbol).Distinct()
                        .Where(symbol => declarations[symbol].Any(declaration =>
                            declaration.Value.Scope != 0 && Owner(declaration.Key) != function)).ToArray();
                    var helpers = outerSymbols.Where(ProvisionalVisitorHelpers.ContainsKey).ToArray();
                    if (helpers.Any(helper => !ProvisionalVisitorHelpers[helper].Callers.Contains(function))) continue;
                    var stateSymbols = outerSymbols.Except(helpers).Concat(helpers.SelectMany(helper =>
                        ProvisionalVisitorHelpers[helper].Arrow.Captures.Select(capture => capture.symbol))).Distinct().ToArray();
                    if (stateSymbols.Length != 0 && enclosing != 0 &&
                        (InlineVisitorCreation(function, enclosing, c, incoming) == creation ||
                            !projected && InlineCallbackArgument(group.Parameter, creation)))
                    {
                        visitorTargets.Add((enclosing, function, target.symbol, creation, stateSymbols, helpers));
                    }
                    if (stateSymbols.Length != 1 || declarations[stateSymbols[0]].Count() != 1) continue;
                    int symbol = stateSymbols[0];
                    var (declaration, binding) = declarations[symbol].Single();
                    bool recordCapture = PlainClasses.ProvisionalVisitorRecordCaptures.TryGetValue(symbol, out var readers) &&
                        readers.Contains(function);
                    bool typedArrayCapture = CapturedNumericArray(symbol, declaration, binding);
                    bool listCapture = binding.Source.constant && PlainClasses.Lists.ContainsKey(symbol) &&
                        InlineVisitorCreation(function, enclosing, c, incoming) == creation && helpers.Length == 0;
                    bool mutableCapture = !binding.Source.constant && (recordCapture ||
                        !BindingAlreadyTyped(symbol) &&
                        ScalarClosureStorage(binding.Storage, c) is ("!tsnet.number" or "!tsnet.optional_boolean"));
                    if (!Captured.Contains(symbol) || enclosing == 0 || Owner(declaration) != enclosing ||
                        binding.IsParameter && (!listCapture || !PlainClasses.DefaultRecordParameters.Contains(symbol)) ||
                        binding.IsVar || binding.Source is not
                            { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } ||
                        LocalArrowCells.ContainsKey(symbol) || !listCapture && !mutableCapture && !typedArrayCapture ||
                        !CaptureReady(declaration, binding, enclosing, creation)) continue;
                    int block = Parents.at(declaration), body = N(enclosing).left;
                    if (!binding.IsParameter && block != body &&
                        (Parents.at(block) != body || !IsDeclaratorGroup(block, incoming, c))) continue;
                    candidates.Add((symbol, function, target.symbol, helpers));
                }
            }
            var selected = new List<(int Enclosing, MlirPlainClasses.ClosureObject Receiver, int[] Targets, int[] Helpers)>();
            var sharedSymbols = new HashSet<int>();
            // One receiver per invocation. Only bindings with that lifetime can share its fields.
            foreach (var cohort in visitorTargets.GroupBy(target => target.Enclosing))
            {
                int enclosing = cohort.Key;
                int owner = N(enclosing).symbol;
                if (owner == 0 || VisitorStates.ContainsKey(owner)) continue;
                var helperBindings = cohort.SelectMany(target => target.Helpers).Distinct().ToArray();
                var helpers = helperBindings.Select(binding => ProvisionalVisitorHelpers[binding]).ToArray();
                var callers = cohort.Select(target => target.Function).ToHashSet();
                if (helpers.Any(helper => !helper.Callers.IsSubsetOf(callers) ||
                    LocalArrowFunctions.ContainsKey(helper.Arrow.Sites.Function.symbol) ||
                    PlainClasses.Methods.Contains(helper.Arrow.Sites.Function.symbol) ||
                    PlainClasses.ClosureMethods.ContainsKey(helper.Arrow.Sites.Function.symbol) ||
                    helper.Arrow.Sites.Calls.Any(LocalArrowCalls.ContainsKey))) continue;
                var symbols = cohort.SelectMany(target => target.Symbols).ToHashSet();
                var fields = new Dictionary<int, MlirPlainClasses.Field>();
                foreach (int symbol in symbols)
                {
                    var pending = PlainClasses.PendingMixedArrayCaptures.GetValueOrDefault(symbol);
                    var recordReaders = PlainClasses.ProvisionalVisitorRecordCaptures.GetValueOrDefault(symbol);
                    var recordLayout = recordReaders == null ? null : PlainClasses.LocalInstances.GetValueOrDefault(symbol);
                    var listLayout = PlainClasses.Lists.GetValueOrDefault(symbol);
                    var (declaration, binding) = declarations[symbol].Single();
                    var readers = cohort.Where(target => target.Symbols.Contains(symbol)).ToArray();
                    bool listCapture = listLayout != null && binding.Source.constant && !binding.IsParameter &&
                        !binding.IsVar && helpers.Length == 0 && readers.Length != 0 && readers.All(target =>
                            InlineVisitorCreation(target.Function, enclosing, c, incoming) == target.Creation);
                    string capturedArrayStorage = CapturedNumericArray(symbol, declaration, binding)
                        ? NumericArrayStorage : null;
                    if (!Captured.Contains(symbol) || declarations[symbol].Count() != 1 ||
                        BindingAlreadyTyped(symbol) && pending == null && recordLayout == null && listLayout == null &&
                            capturedArrayStorage == null ||
                        LocalArrowCells.ContainsKey(symbol)) break;
                    if (Owner(declaration) != enclosing || binding.IsVar) break;
                    string storage = ScalarClosureStorage(binding.Storage, c);
                    if (binding.IsParameter)
                    {
                        if (!OrdinaryForwardingParameter(binding.Source) &&
                            (listLayout == null || !PlainClasses.DefaultRecordParameters.Contains(symbol))) break;
                        if (listLayout != null) storage = "!tsnet.clr_record_list";
                    }
                    else
                    {
                        if (binding.Source is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 }) break;
                        int block = Parents.at(declaration), body = N(enclosing).left;
                        if (block != body && (Parents.at(block) != body || !IsDeclaratorGroup(block, incoming, c))) break;
                        if (storage == null && (pending != null ? TypedArrayBindings.GetValueOrDefault(symbol) == NumberStringArrayStorage :
                            IsMixedVisitorArray(symbol, declaration, binding.Source)))
                            storage = NumberStringArrayStorage;
                        if (storage == null && capturedArrayStorage != null) storage = capturedArrayStorage;
                        if (storage == null && listCapture)
                            storage = "!tsnet.clr_record_list";
                        if (pendingVisitorThrowTokens.Contains(symbol)) storage = ErrorStorage;
                        if (recordLayout != null) storage = "!tsnet.clr_record";
                    }
                    if (storage == null) break;
                    if (readers.Any(target => !CaptureReady(declaration, binding, enclosing, target.Creation))) break;
                    var readerBodies = readers.Select(target => target.Function).ToHashSet();
                    readerBodies.UnionWith(helpers.Where(helper => helper.Arrow.Captures.Any(capture => capture.symbol == symbol))
                        .Select(helper => get_symbol(helper.Arrow.Sites.Function.symbol, c).function));
                    if (recordLayout != null && !readerBodies.SetEquals(recordReaders)) break;
                    if (pending != null)
                    {
                        if (!readerBodies.SetEquals(pending.Visitors)) break;
                        readerBodies.UnionWith(pending.Methods);
                    }
                    if (!names[symbol].All(read => incoming[read] == 1 && (readerBodies.Contains(Owner(read)) ||
                        Owner(read) == enclosing && CaptureReady(declaration, binding, enclosing, read)))) break;
                    fields.Add(symbol, new(binding.Storage.name, 0, storage, Nested: recordLayout,
                        RowLayout: listLayout));
                }
                if (fields.Count != symbols.Count || fields.Values.Select(field => field.Name).Distinct().Count() != fields.Count)
                {
                    continue;
                }
                if (helperBindings.Length == 0 && cohort.Select(target => target.Target).Distinct().Count() == 1 &&
                    cohort.All(target => target.Symbols.Length == 1) &&
                    fields.Values.All(field => field.Storage is not
                        (NumberStringArrayStorage or ErrorStorage or "!tsnet.clr_record_list")))
                    continue;
                foreach (int symbol in symbols.Where(symbol => fields[symbol].Storage == NumericArrayStorage &&
                    !TypedArrayBindings.ContainsKey(symbol)))
                {
                    int initializer = declarations[symbol].Single().Value.Source.left;
                    NumericArrayLiterals.Add(initializer);
                    TypedArrayBindings.Add(symbol, NumericArrayStorage);
                }
                selected.Add((owner, new(null, fields, fields.Values.ToArray()),
                    cohort.Select(target => target.Target).Distinct().ToArray(), helperBindings));
                sharedSymbols.UnionWith(symbols);
            }
            visitorStates = selected.ToArray();
            var result = new List<(int, MlirPlainClasses.ClosureObject, int[], int[])>();
            foreach (var group in candidates.Where(candidate => !sharedSymbols.Contains(candidate.Symbol)).GroupBy(candidate => candidate.Symbol))
            {
                int symbol = group.Key;
                var (declaration, binding) = declarations[symbol].Single();
                int enclosing = Owner(declaration);
                var readers = group.Select(candidate => candidate.Function).ToHashSet();
                var helpers = group.SelectMany(candidate => candidate.Helpers).Distinct().ToArray();
                if (helpers.Any(helper =>
                    !ProvisionalVisitorHelpers[helper].Callers.IsSubsetOf(readers) ||
                    LocalArrowFunctions.ContainsKey(ProvisionalVisitorHelpers[helper].Arrow.Sites.Function.symbol) ||
                    ProvisionalVisitorHelpers[helper].Arrow.Sites.Calls.Any(LocalArrowCalls.ContainsKey))) continue;
                readers.UnionWith(helpers.Select(helper =>
                    get_symbol(ProvisionalVisitorHelpers[helper].Arrow.Sites.Function.symbol, c).function));
                if (!names[symbol].All(read => incoming[read] == 1 &&
                    (readers.Contains(Owner(read)) ||
                        Owner(read) == enclosing && CaptureReady(declaration, binding, enclosing, read)))) continue;
                MlirPlainClasses.ClosureObject receiver;
                if (binding.Source.constant)
                    receiver = new(symbol, [], PlainClasses.Lists[symbol], ListReceiver: true);
                else
                {
                    var layout = PlainClasses.ProvisionalVisitorRecordCaptures.ContainsKey(symbol)
                        ? PlainClasses.LocalInstances[symbol] : null;
                    var cell = new MlirPlainClasses.Field(binding.Storage.name, 0,
                        layout == null ? ScalarClosureStorage(binding.Storage, c) : "!tsnet.clr_record", Nested: layout);
                    receiver = new(null, new() { [symbol] = cell }, [cell]);
                }
                result.Add((symbol, receiver, group.Select(candidate => candidate.Target).Distinct().ToArray(), helpers));
            }
            return result.ToArray();

            bool IsMixedVisitorArray(int symbol, int declaration, Node source) =>
                source.constant && incoming[source.left] == 1 &&
                c.NumberStringArrayLiteralHints.Contains(declaration) &&
                IsNumberStringArrayLiteral(source.left, c) &&
                !NumericArrayLiterals.Contains(source.left) && !StringArrayLiterals.Contains(source.left) &&
                !PlainClasses.Lists.ContainsKey(symbol) && !PlainClasses.ListLiterals.ContainsKey(source.left) &&
                !PlainClasses.TupleLiterals.ContainsKey(source.left) &&
                names[symbol].All(read => MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true));

            bool InlineCallbackArgument(int parameter, int creation)
            {
                if (declarations[parameter].Count() != 1) return false;
                var (declaration, binding) = declarations[parameter].Single();
                if (!binding.IsParameter) return false;
                int helper = Owner(declaration);
                if (helper == 0 || N(helper).symbol == 0) return false;
                int function = N(creation).left;
                if (functionsWithThis.Contains(function)) return false;
                var formals = MlirPlainClasses.CallbackNodes(c, N(helper).children).ToArray();
                int position = Array.FindIndex(formals, id => N(id).symbol == parameter);
                if (position < 0) return false;
                int call = Parents.at(creation);
                return N(call) is { kind: NodeKind.Call, left: not 0 } invocation &&
                    N(invocation.left) is { kind: NodeKind.Name } callee && callee.symbol == N(helper).symbol &&
                    Owner(call) == Owner(creation) &&
                    MlirPlainClasses.CallbackNodes(c, invocation.children).ElementAtOrDefault(position) == creation;
            }

            bool CaptureReady(int declaration, MlirLexicalBinding binding, int owner, int site) =>
                binding.IsParameter ? InsideFunctionBody(site, owner, incoming, c) :
                    BindingPrecedes(declaration, site, incoming, c);

            bool CapturedNumericArray(int symbol, int declaration, MlirLexicalBinding binding)
            {
                if (hasEval || exposesPrototype || !binding.Source.constant || binding.IsParameter || binding.IsVar ||
                    binding.Source is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } source ||
                    N(source.left) is not { kind: NodeKind.Array } literal || incoming[source.left] != 1 ||
                    get_type(source.type, c) is not { kind: TypeKind.Array, element: not 0 } arrayType ||
                    get_type(arrayType.element, c).kind != TypeKind.Number ||
                    HasSpread(literal.children)) return false;
                return names[symbol].All(read =>
                {
                    int parent = Parents.at(read);
                    var use = N(parent);
                    if (use.kind == NodeKind.Index && use.left == read && use.right != 0 &&
                        use.third == 0 && use.fourth == 0 &&
                        get_type(N(use.right).type, c).kind == TypeKind.Number)
                        return MlirPlainClasses.ReadOnlyUse(read, c, Parents);
                    if (use.kind != NodeKind.Property || use.left != read || use.right != 0 ||
                        use.third != 0 || use.fourth != 0 || !MlirPlainClasses.ReadOnlyUse(read, c, Parents))
                        return false;
                    if (is_text(use.name, "length", c)) return true;
                    if (!(is_text(use.name, "push", c) || is_text(use.name, "pop", c) ||
                        is_text(use.name, "join", c) || is_text(use.name, "indexOf", c) ||
                        is_text(use.name, "copyWithin", c))) return false;
                    var call = N(Parents.at(parent));
                    return call.kind == NodeKind.Call && call.left == parent && call.right == 0 &&
                        call.third == 0 && call.fourth == 0;
                });
            }

            bool HasSpread(int item)
            {
                for (; item != 0; item = N(item).next)
                    if (N(item).kind == NodeKind.Spread) return true;
                return false;
            }
        }

        HashSet<int> SelectBoundReceiverCallbacks(MlirPlainClasses.CallbackGroup[] groups)
        {
            var selected = new HashSet<int>();
            var nameReferences = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(Owner);
            var plans = new List<(MlirPlainClasses.CallbackGroup Group,
                (Node Target, int Creation, int Owner, int Receiver, int FieldName,
                    MlirPlainClasses.Field[] ReceiverLayout)[] Candidates)>();
            foreach (var group in groups)
            {
                if (group.Projection != null || group.Targets.Length == 0 ||
                    PlainClasses.ClosureMethods.ContainsKey(group.Targets[0].symbol)) continue;
                var candidates = new List<(Node Target, int Creation, int Owner, int Receiver, int FieldName,
                    MlirPlainClasses.Field[] ReceiverLayout)>();
                foreach (var target in group.Targets)
                {
                    if (PlainClasses.Methods.Contains(target.symbol) ||
                        PlainClasses.ClosureMethods.ContainsKey(target.symbol) || values[target.symbol].Count() != 1)
                    {
                        candidates.Clear();
                        break;
                    }
                    int creation = values[target.symbol].Single();
                    if (!is_text(get_token(N(creation).token, c).text, "arrow function", c) ||
                        !IsDirectCallbackArgument(group.Parameter, creation))
                    {
                        candidates.Clear();
                        break;
                    }
                    int owner = Owner(creation);
                    int function = N(creation).left;
                    var thisUses = ids.Where(id => Owner(id) == function && N(id).kind == NodeKind.ResolveThis).ToArray();
                    if (thisUses.Length == 0 || thisUses.Any(id => N(id).constant || N(N(id).left).kind != NodeKind.Name) ||
                        ids.Any(id => Owner(id) == function && N(id).kind is NodeKind.Arguments or NodeKind.SuperBase or NodeKind.SuperCall))
                    {
                        candidates.Clear();
                        break;
                    }
                    int receiver = N(N(thisUses[0]).left).symbol;
                    if (!PlainClasses.Receivers.TryGetValue(receiver, out var receiverLayout) ||
                        declarations[receiver].Count() != 1 || Owner(declarations[receiver].Single().Key) != owner ||
                        !Captured.Contains(receiver))
                    {
                        candidates.Clear();
                        break;
                    }
                    if (thisUses.Any(id => N(N(id).left).symbol != receiver))
                    {
                        candidates.Clear();
                        break;
                    }
                    var outerSymbols = nameReferences[function].Select(read => N(read).symbol).Distinct()
                        .Where(symbol => declarations[symbol].Any(declaration =>
                            declaration.Value.Scope != 0 && Owner(declaration.Key) != function)).ToArray();
                    if (outerSymbols.Length != 1 || outerSymbols[0] != receiver)
                    {
                        candidates.Clear();
                        break;
                    }
                    int fieldName = PlainClasses.Receivers[receiver].FirstOrDefault()?.Name ?? 0;
                    if (fieldName == 0)
                        fieldName = ids.Where(id => Owner(id) == function && N(id) is
                                { kind: NodeKind.Property, left: not 0, name: not 0 } property &&
                            N(property.left) is { kind: NodeKind.ResolveThis, constant: false, left: not 0 } resolve &&
                            N(resolve.left).symbol == receiver)
                            .Select(id => N(id).name).FirstOrDefault();
                    if (fieldName == 0)
                    {
                        candidates.Clear();
                        break;
                    }
                    candidates.Add((target, creation, owner, receiver, fieldName, receiverLayout));
                }
                if (candidates.Count != group.Targets.Length || candidates.Select(candidate => candidate.Owner).Distinct().Count() != 1 ||
                    candidates.Select(candidate => candidate.Receiver).Distinct().Count() != 1) continue;
                plans.Add((group, candidates.ToArray()));
            }
            foreach (var batch in plans.GroupBy(plan =>
                (Owner: plan.Candidates[0].Owner, Receiver: plan.Candidates[0].Receiver)))
            {
                var targets = batch.SelectMany(plan => plan.Candidates).ToArray();
                var callbackFunctions = targets.Select(candidate => get_symbol(candidate.Target.symbol, c).function).ToHashSet();
                if (targets.Select(candidate => candidate.Target.symbol).Distinct().Count() != targets.Length ||
                    names[batch.Key.Receiver].Any(read => Owner(read) != batch.Key.Owner &&
                        !callbackFunctions.Contains(Owner(read)))) continue;
                foreach (var plan in batch)
                {
                    plan.Group.Select(this);
                    foreach (var candidate in plan.Candidates)
                    {
                        var field = new MlirPlainClasses.Field(candidate.FieldName, 0, "!tsnet.clr_record",
                            Nested: candidate.ReceiverLayout);
                        var closure = new MlirPlainClasses.ClosureObject(null,
                            new() { [candidate.Receiver] = field }, [field], DelegateTarget: candidate.Target.symbol);
                        PlainClasses.ClosureObjects.Add(candidate.Creation, closure);
                        PlainClasses.ClosureMethods.Add(candidate.Target.symbol, closure);
                        PlainClasses.Methods.Add(candidate.Target.symbol);
                        TypedCallbackTargets.Add(candidate.Target.symbol);
                        selected.Add(candidate.Target.symbol);
                        if (plan.Group.ReturnsVoid || get_type(candidate.Target.type, c).kind == TypeKind.Void)
                            VoidCallbackTargets.Add(candidate.Target.symbol);
                    }
                }
                Captured.Remove(batch.Key.Receiver);
            }
            return selected;

            bool IsDirectCallbackArgument(int parameter, int creation)
            {
                if (!declarations.Contains(parameter) || declarations[parameter].Count() != 1) return false;
                var (declaration, binding) = declarations[parameter].Single();
                if (!binding.IsParameter) return false;
                int helper = Owner(declaration);
                if (helper == 0 || N(helper).symbol == 0) return false;
                var formals = MlirPlainClasses.CallbackNodes(c, N(helper).children).ToArray();
                int position = Array.FindIndex(formals, id => N(id).symbol == parameter);
                int call = Parents.at(creation);
                return position >= 0 && N(call) is { kind: NodeKind.Call, left: not 0 } invocation &&
                    N(invocation.left) is { kind: NodeKind.Name } callee && callee.symbol == N(helper).symbol &&
                    Owner(call) == Owner(creation) &&
                    MlirPlainClasses.CallbackNodes(c, invocation.children).ElementAtOrDefault(position) == creation;
            }
        }

        Dictionary<(int Argument, int Formal), string> FindRoutedScalars(RecordClosure[] candidates,
            Dictionary<int, int[]> fields)
        {
            var result = new Dictionary<(int, int), string>();
            foreach (var closure in candidates)
            {
                if (closure.Origins == null ||
                    !conditionalClosures.TryGetValue(closure.Function.symbol, out var conditional)) continue;
                var sites = sitesByFactory[closure.Factory.symbol];
                var factoryParameters = MlirPlainClasses.CallbackNodes(c, sites.Function.children).ToArray();
                int callbackPosition = Array.FindIndex(factoryParameters, id => N(id).symbol == conditional.Parameter);
                if (callbackPosition < 0 || sites.Arguments.Any(args =>
                    !fields.ContainsKey(args[callbackPosition]))) continue;
                var originFields = sites.Calls.Select((id, index) => (id, Args: fields[sites.Arguments[index][callbackPosition]]))
                    .ToDictionary(site => site.id, site => site.Args);
                if (!closure.Calls.All(call => originFields.ContainsKey(closure.Origins[call]))) continue;
                var formals = MlirPlainClasses.CallbackNodes(c, closure.Function.children).Select(id => N(id).symbol).ToArray();
                foreach (int call in closure.Calls)
                {
                    var inputs = MlirPlainClasses.CallbackNodes(c, N(call).children).ToArray();
                    for (int position = 0; position < formals.Length; position++)
                    {
                        int formal = formals[position];
                        if (!primitiveArguments.Contains(formal)) continue;
                        string storage = PrimitiveProducer(inputs[position]);
                        foreach (int argument in originFields[closure.Origins[call]])
                        {
                            var key = (argument, formal);
                            if (!result.TryAdd(key, storage) && result[key] != storage) result[key] = null;
                        }
                    }
                }
            }
            return result;
        }

        InactiveWrapper PlanInactiveOrigins(RecordClosure closure, Dictionary<int, int[]> fieldActuals)
        {
            if (closure.Origins == null || !conditionalClosures.TryGetValue(closure.Function.symbol, out var conditional)) return null;
            var factory = closure.Factory;
            if (N(factory.children) is not { next: 0 } parameter || parameter.symbol != conditional.Parameter ||
                N(N(factory.left).children) is not { kind: NodeKind.Return, next: 0 } exit ||
                N(exit.left).kind != NodeKind.Conditional ||
                conditional.Otherwise.children != 0 ||
                !is_text(get_token(N(conditional.Creation).token, c).text, "arrow function", c)) return null;
            var fallback = N(conditional.Otherwise.left);
            if (fallback is not { kind: NodeKind.Block, children: 0 })
            {
                if (fallback.kind == NodeKind.Block) fallback = N(fallback.children);
                if (fallback is not { kind: NodeKind.Return, next: 0 } ||
                    fallback.left != 0 && N(fallback.left).kind is not (NodeKind.Boolean or NodeKind.Number or NodeKind.String))
                    return null;
            }

            var sites = sitesByFactory[factory.symbol];
            var origins = new HashSet<int>();
            for (int index = 0; index < sites.Calls.Length; index++)
            {
                int call = sites.Calls[index], input = sites.Arguments[index][0];
                if (LocalArrowCalls.TryGetValue(call, out var arrow) && arrow.Sites.Function.symbol == factory.symbol &&
                    fieldActuals.TryGetValue(input, out var fields) &&
                    fields.All(field => IsExplicitUndefined(field, c)))
                    origins.Add(call);
            }
            if (origins.Count == 0) return null;
            var calls = closure.Calls.Where(call => origins.Contains(closure.Origins[call])).ToArray();
            var bindings = closure.Bindings.Where(binding => origins.Contains(closure.Origins[binding])).ToArray();
            if (calls.Length == 0 || calls.Length == closure.Calls.Length ||
                calls.Any(call => TypedCallbackCalls.ContainsKey(call) || InactiveWrapperCalls.Contains(call) ||
                    !MlirPlainClasses.IsDiscardedExpression(call, c, this, incoming)) ||
                bindings.Any(binding => module.Contains(binding) || BindingAlreadyTyped(N(binding).symbol) ||
                    ClosedScalarParameters.ContainsKey(N(binding).symbol))) return null;
            return new(origins.ToArray(), bindings, calls);
        }

        void PublishInactive(InactiveWrapper inactive)
        {
            InactiveWrapperCreations.UnionWith(inactive.Creations);
            InactiveWrapperCalls.UnionWith(inactive.Calls);
            foreach (int binding in inactive.Bindings)
            {
                int symbol = N(binding).symbol;
                ClosedScalarParameters.Add(symbol, "i1");
                if (Captured.Contains(symbol)) LocalCallbackCaptures.Add(symbol);
            }
        }

        (int[] ExplicitUndefined, int[] DeadOwners, bool ReturnsVoid)? PlanAbsent(RecordClosure closure,
            AbsentClosure choice, Dictionary<int, int[]> fieldActuals)
        {
            int factory = closure.Factory.symbol, target = closure.Function.symbol;
            if (BindingAlreadyTyped(factory) || BindingAlreadyTyped(choice.Parameter) ||
                PlainClasses.RecordResults.ContainsKey(factory) || PlainClasses.ListResults.ContainsKey(factory) ||
                OwnedArrayReturns.ContainsKey(factory) || ReturnedClosureFactories.ContainsKey(factory) ||
                RegExpReturns.Contains(factory) || ByteRecordReturns.Contains(factory) || ErrorResults.Contains(factory) ||
                TypedCallbackTargets.Contains(target) || TypedClosures.ContainsKey(target) ||
                closure.Bindings.Any(id => BindingAlreadyTyped(N(id).symbol)) ||
                closure.Calls.Any(call => RecordClosureCalls.ContainsKey(call) || TypedCallbackCalls.ContainsKey(call))) return null;
            var sites = sitesByFactory[factory];
            var parameters = MlirPlainClasses.CallbackNodes(c, sites.Function.children).Select(N).ToArray();
            int position = Array.FindIndex(parameters, parameter => parameter.symbol == choice.Parameter);
            if (position < 0) return null;
            var explicitUndefined = new HashSet<int>();
            foreach (var actuals in sites.Arguments)
            {
                int actual = actuals[position];
                if (actual == 0) continue;
                if (fieldActuals?.TryGetValue(actual, out var fields) == true)
                {
                    if (!fields.All(IncludeUndefined)) return null;
                }
                else if (!IncludeUndefined(actual)) return null;
            }
            bool returnsVoid = ScalarClosureStorage(closure.Function, c) == null;
            if (returnsVoid && closure.Calls.Any(call =>
                !MlirPlainClasses.IsDiscardedExpression(call, c, this, incoming))) return null;
            if (DeadFunctions(choice.DeadArm) is not {} dead) return null;
            return (explicitUndefined.ToArray(), dead, returnsVoid);

            bool IncludeUndefined(int id)
            {
                if (incoming[id] != 1 || !IsExplicitUndefined(id, c) || ProjectedCallbackOptionValues.ContainsKey(id)) return false;
                explicitUndefined.Add(id);
                return true;
            }

        }

        int[] DeadFunctions(int root)
        {
            var dead = ids.Where(id => N(id).kind == NodeKind.Function && Inside(id)).ToArray();
            return dead.Length != 0 && dead.Select(N).All(function =>
                !PlainClasses.Methods.Contains(function.symbol) && !TypedCallbackTargets.Contains(function.symbol) &&
                !LocalArrowFunctions.ContainsKey(function.symbol) && !TypedClosures.ContainsKey(function.symbol) &&
                !ReturnedClosureFactories.ContainsKey(function.symbol) && !PlainClasses.ErasedFunctions.Contains(function.symbol) &&
                values[function.symbol].All(Inside) && names[function.symbol].All(Inside)) ? dead : null;

            bool Inside(int id)
            {
                while (id != 0 && id != root && incoming[id] == 1) id = Parents.at(id);
                return id == root;
            }
        }

        void EraseFunctions(int[] dead)
        {
            erasedOwners.UnionWith(dead);
            PlainClasses.ErasedFunctions.UnionWith(dead.Select(id => N(id).symbol));
        }

        void PublishAbsent(RecordClosure closure, AbsentClosure choice, int[] explicitUndefined, int[] deadOwners, bool returnsVoid)
        {
            ProjectedCallbackArguments.Add(choice.Parameter);
            ProjectedCallbackBindings.Add(choice.Parameter);
            foreach (int id in explicitUndefined) ProjectedCallbackOptionValues.Add(id, (default, default));
            AbsentCallbackChoices.Add(choice.Choice);
            EraseFunctions(deadOwners);
            var target = closure.Function;
            TypedCallbackTargets.Add(target.symbol);
            if (returnsVoid) VoidCallbackTargets.Add(target.symbol);
            SelectWrapperConsumers(closure);
        }

        (Dictionary<int, MlirPlainClasses.Field> State, List<MlirPlainClasses.CallbackGroup> Groups,
            ConditionalClosure Conditional, bool ReturnsVoid, int[] DeadOwners)? PlanClosure(RecordClosure closure,
            Dictionary<int, MlirPlainClasses.CallbackGroup> callbacks)
        {
            int function = closure.Function.symbol;
            int owner = get_symbol(function, c).function;
            var conditional = conditionalClosures.GetValueOrDefault(function);
            var otherwise = conditional.Otherwise;
            int factory = closure.Factory.symbol;
            bool returnsVoid = ScalarClosureStorage(closure.Function, c) == null;
            if (returnsVoid && !discardedReturns.Contains(owner)) return null;
            if (closure.Bindings.Any(id => BindingAlreadyTyped(N(id).symbol)) ||
                closure.Calls.Any(call => RecordClosureCalls.ContainsKey(call) || TypedCallbackCalls.ContainsKey(call))) return null;
            if (otherwise.symbol != 0)
            {
                if (TypedCallbackTargets.Contains(function) || TypedCallbackTargets.Contains(otherwise.symbol) ||
                    TypedClosures.ContainsKey(function) || TypedClosures.ContainsKey(otherwise.symbol) ||
                    BindingAlreadyTyped(factory) || OwnedArrayReturns.ContainsKey(factory) ||
                    ReturnedClosureFactories.ContainsKey(factory) || PlainClasses.ListResults.ContainsKey(factory) ||
                    ByteRecordReturns.Contains(factory) || RegExpReturns.Contains(factory) || ErrorResults.Contains(factory) ||
                    conditional.State.Any(id => ScalarClosureStorage(N(id), c) == null) ||
                    !returnsVoid && ScalarClosureStorage(closure.Function, c) != ScalarClosureStorage(otherwise, c)) return null;
            }

            var state = new Dictionary<int, MlirPlainClasses.Field>();
            var groups = new List<MlirPlainClasses.CallbackGroup>();
            foreach (int id in closure.State)
            {
                var binding = N(id);
                if (callbacks.TryGetValue(binding.symbol, out var group) &&
                    names[binding.symbol].All(read => Owner(read) == owner ||
                        conditional.Parameter == binding.symbol && Parents.at(read) == conditional.Condition) &&
                    !group.Targets.Any(target => TypedCallbackTargets.Contains(target.symbol)) &&
                    !group.Bindings.Keys.Any(BindingAlreadyTyped) &&
                    (group.BooleanResults == null ||
                        !group.BooleanResults.Values.Any(symbol => symbol != 0 && BindingAlreadyTyped(symbol))))
                {
                    state.Add(binding.symbol, new(binding.name, 0, group.PresenceOnly ? "i1" : "!tsnet.clr_delegate",
                        CallbackSignature: group.PresenceOnly ? default : group.Targets[0]));
                    groups.Add(group);
                }
                else if (ScalarClosureStorage(binding, c) is {} storage)
                    state.Add(binding.symbol, new(binding.name, 0, storage));
            }
            if (groups.Count == 0 || state.Count != closure.State.Length ||
                groups.SelectMany(group => group.Targets).GroupBy(target => target.symbol).Any(group => group.Count() != 1) ||
                otherwise.symbol != 0 && !groups.Any(group => group.Parameter == conditional.Parameter && group.Projection != null))
                return null;
            if (otherwise.symbol != 0)
            {
                // Inactive callback origins can share a factory with a scalar
                // callback. Only an active consumer can choose the union ABI.
                var activePrimitives = new HashSet<int>();
                foreach (var group in groups.Where(group => group.PrimitiveParameters != null))
                {
                    var formals = MlirPlainClasses.CallbackNodes(c, group.Targets[0].children).Select(N).ToArray();
                    foreach (int call in group.Calls)
                    {
                        var arguments = MlirPlainClasses.CallbackNodes(c, N(call).children).ToArray();
                        for (int index = 0; index < formals.Length; index++)
                            if (group.PrimitiveParameters.ContainsKey(formals[index].symbol))
                                activePrimitives.Add(N(arguments[index]).symbol);
                    }
                }
                if (CallbackParameterStorage(closure, otherwise, conditional.Creation, activePrimitives) is not {} storage)
                    return null;
                conditional = conditional with { ParameterStorage = storage };
            }
            var live = groups.SelectMany(group => group.SupplierParameters?.Values ?? Enumerable.Empty<int>()).ToHashSet();
            if (!live.IsSubsetOf(closure.DeferredArguments) ||
                live.Any(id => PlainClasses.ClosureObjects.ContainsKey(id) ||
                    TypedCallbackTargets.Contains(suppliers[id].Function.symbol) ||
                    OwnedArrayReturns.ContainsKey(suppliers[id].Function.symbol))) return null;
            var parent = ParentCaptures(closure, groups);
            if (live.Any(id => !parent.Any(capture => capture.Binding.symbol == suppliers[id].Array.symbol &&
                capture.Primary && capture.Field.Storage == NumberStringArrayStorage))) return null;
            foreach (var capture in parent)
                if (capture.Primary) state.Add(capture.Binding.symbol, capture.Field);
            var alternateNames = (conditional.State ?? []).Select(id => N(id).name)
                .Concat(parent.Where(capture => capture.Alternate).Select(capture => capture.Field.Name));
            if (state.Values.Select(field => field.Name).Distinct().Count() != state.Count ||
                alternateNames.Distinct().Count() != (conditional.State?.Length ?? 0) + parent.Count(capture => capture.Alternate))
                return null;
            var dead = new HashSet<int>();
            foreach (int argument in closure.DeferredArguments)
            {
                if (live.Contains(argument)) continue;
                int call = Parents.at(argument);
                var group = groups.SingleOrDefault(group => group.Calls.Contains(call));
                if (group == null || !MlirPlainClasses.CallbackNodes(c, N(call).children)
                    .Skip(MlirPlainClasses.CallbackNodes(c, group.Targets[0].children).Count()).Contains(argument) ||
                    DeadFunctions(argument) is not {} functions) return null;
                dead.UnionWith(functions);
            }
            return (state, groups, conditional, returnsVoid, dead.ToArray());
        }

        void Publish(RecordClosure closure, Dictionary<int, MlirPlainClasses.Field> state,
            List<MlirPlainClasses.CallbackGroup> groups, ConditionalClosure conditional, bool returnsVoid, int[] deadOwners)
        {
            foreach (var group in groups) group.Select(this);
            var live = groups.SelectMany(group => group.SupplierParameters?.Values ?? Enumerable.Empty<int>()).ToHashSet();
            IgnoredCallbackArrows.UnionWith(closure.DeferredArguments.Where(id => !live.Contains(id)));
            EraseFunctions(deadOwners);
            var parent = ParentCaptures(closure, groups);
            if (parent.Length != 0)
            {
                var arrow = LocalArrowFunctions[closure.Factory.symbol] with
                {
                    Captures = parent.Select(capture => capture.Binding).ToArray()
                };
                UpdateDirectLocalFunction(arrow);
                foreach (var capture in parent)
                {
                    int symbol = capture.Binding.symbol;
                    if (!adopted.TryGetValue(symbol, out var entry)) adopted.Add(symbol, entry = (capture, []));
                    if (capture.Primary) entry.Readers.Add(get_symbol(closure.Function.symbol, c).function);
                    if (capture.Alternate) entry.Readers.Add(get_symbol(conditional.Otherwise.symbol, c).function);
                }
            }
            foreach (int argument in live)
            {
                var supplier = suppliers[argument];
                int symbol = supplier.Array.symbol;
                var field = parent.Single(capture => capture.Binding.symbol == symbol).Field;
                adopted[symbol].Readers.Add(get_symbol(supplier.Function.symbol, c).function);
                if (TypedArrayBindings.TryAdd(symbol, NumberStringArrayStorage))
                    NumberStringArrayLiterals.Add(supplier.Array.left);
                var supplierState = new Dictionary<int, MlirPlainClasses.Field> { [symbol] = field };
                var captured = new MlirPlainClasses.ClosureObject(null, supplierState, [field],
                    DelegateTarget: supplier.Function.symbol);
                PlainClasses.ClosureObjects.Add(argument, captured);
                PlainClasses.ClosureMethods.Add(supplier.Function.symbol, captured);
                PlainClasses.Methods.Add(supplier.Function.symbol);
                TypedCallbackTargets.Add(supplier.Function.symbol);
                OwnedArrayReturns.Add(supplier.Function.symbol, NumberStringArrayStorage);
                numberStringArrayReturnSources.Add(supplier.Function.symbol, [supplier.Array.left]);
            }
            foreach (var group in groups)
            {
                if (group.PrimitiveParameters != null)
                    foreach (var (parameter, uses) in group.PrimitiveParameters)
                    {
                        SelectPrimitiveParameter(parameter, uses);
                        provenPrimitiveCallbackParameters.Add(parameter);
                        if (uses.Inspectors != null) requestedInspectors.UnionWith(uses.Inspectors);
                    }
                if (group.SupplierParameters == null) continue;
                foreach (var (parameter, argument) in group.SupplierParameters)
                {
                    var target = suppliers[argument].Function;
                    TypedCallbackBindings.Add(parameter, target);
                    foreach (int reference in names[parameter])
                    {
                        int call = Parents.at(reference);
                        TypedCallbackCalls.Add(call, target);
                        numberStringArrayCalls.Add(call, target.symbol);
                    }
                }
            }
            var inherited = parent.Select(capture => capture.Binding.symbol).ToHashSet();
            if (conditional.Otherwise.symbol == 0)
            {
                SelectRecordClosure(closure, state, module, c, inherited);
                if (returnsVoid) VoidRecordClosures.Add(closure.Function.symbol);
                return;
            }
            SelectConditionalClosure(closure, state, conditional, returnsVoid, parent, inherited);
        }

        void SelectPrimitiveParameter(int parameter, MlirPlainClasses.PrimitiveUse uses)
        {
            ClosedScalarParameters.Add(parameter, PrimitiveValueStorage);
            foreach (var (read, type) in uses.Reads) PrimitiveReads.Add(read, (type, uses.MayBeUndefined));
            PrimitiveMissingComparisons.UnionWith(uses.MissingComparisons);
        }

        void SelectConditionalClosure(RecordClosure closure, Dictionary<int, MlirPlainClasses.Field> state,
            ConditionalClosure conditional, bool returnsVoid, OuterCapture[] parent, HashSet<int> inherited)
        {
            var target = closure.Function;
            foreach (var (symbol, storage) in conditional.ParameterStorage) ClosedScalarParameters.Add(symbol, storage);
            var alternateState = conditional.State.Select(N).ToDictionary(binding => binding.symbol,
                binding => new MlirPlainClasses.Field(binding.name, 0, ScalarClosureStorage(binding, c)));
            foreach (var capture in parent)
                if (capture.Alternate) alternateState.Add(capture.Binding.symbol, capture.Field);
            var ignoredParameters = MlirPlainClasses.CallbackNodes(c, target.children)
                .Skip(MlirPlainClasses.CallbackNodes(c, conditional.Otherwise.children).Count()).Select(N).ToArray();
            if (ignoredParameters.Length != 0)
                IgnoredCallbackParameters.Add(conditional.Otherwise.symbol, ignoredParameters);
            SelectArm(closure.Creation, target, state);
            SelectArm(conditional.Creation, conditional.Otherwise, alternateState);
            SelectWrapperConsumers(closure);

            void SelectArm(int creation, Node function, Dictionary<int, MlirPlainClasses.Field> fields)
            {
                TypedCallbackTargets.Add(function.symbol);
                if (returnsVoid) VoidCallbackTargets.Add(function.symbol);
                if (fields.Count == 0) return;
                var captured = new MlirPlainClasses.ClosureObject(null, fields, fields.Values.ToArray(),
                    DelegateTarget: function.symbol);
                PlainClasses.ClosureObjects.Add(creation, captured);
                PlainClasses.ClosureMethods.Add(function.symbol, captured);
                PlainClasses.Methods.Add(function.symbol);
                Captured.ExceptWith(fields.Keys.Where(symbol => !inherited.Contains(symbol)));
            }
        }

        void SelectWrapperConsumers(RecordClosure closure)
        {
            var target = closure.Function;
            TypedCallbackBindings.Add(closure.Factory.symbol, target);
            foreach (int declaration in closure.Bindings)
            {
                int symbol = N(declaration).symbol;
                TypedCallbackBindings.Add(symbol, target);
                if (module.Contains(declaration))
                {
                    StaticCallbacks.Add(symbol);
                    Captured.Remove(symbol);
                }
                else if (Captured.Contains(symbol)) LocalCallbackCaptures.Add(symbol);
            }
            foreach (int call in closure.Calls) TypedCallbackCalls.Add(call, target);
        }

        Dictionary<int, string> CallbackParameterStorage(RecordClosure closure, Node second, int secondCreation,
            HashSet<int> activePrimitives)
        {
            var expected = MlirPlainClasses.CallbackNodes(c, closure.Function.children).Select(N).ToArray();
            var alternative = MlirPlainClasses.CallbackNodes(c, second.children).Select(N).ToArray();
            if (expected.Length > 16 || alternative.Length > expected.Length ||
                (expected.Length != alternative.Length &&
                    !is_text(get_token(N(secondCreation).token, c).text, "arrow function", c)) ||
                expected.Concat(alternative).Any(parameter =>
                    parameter.constant || !OrdinaryForwardingParameter(parameter))) return null;
            var inferred = new Dictionary<int, string>();
            int[][] actuals = null;
            for (int position = 0; position < expected.Length; position++)
            {
                var primary = expected[position];
                var alternate = position < alternative.Length ? alternative[position] : default;
                if (activePrimitives.Contains(primary.symbol))
                {
                    if (alternate.symbol != 0) return null;
                    inferred.Add(primary.symbol, PrimitiveValueStorage);
                    continue;
                }
                string primaryType = ScalarStorage(primary);
                string alternateType = ScalarStorage(alternate);
                if (primaryType == null || alternate.symbol != 0 && alternateType == null)
                {
                    actuals ??= closure.Calls.Select(call =>
                        MlirPlainClasses.CallbackNodes(c, N(call).children).ToArray()).ToArray();
                    string inputType = ScalarStorage(N(actuals[0][position]));
                    if (inputType == null || !actuals.All(args =>
                        incoming[args[position]] == 1 && ScalarStorage(N(args[position])) == inputType) ||
                        !Accept(primary, primaryType, inputType) ||
                        alternate.symbol != 0 && !Accept(alternate, alternateType, inputType)) return null;
                }
                else if (alternate.symbol != 0 && primaryType != alternateType) return null;
            }
            return inferred;

            bool Accept(Node parameter, string declared, string input)
            {
                if (declared != null) return declared == input;
                int symbol = parameter.symbol;
                return parameter.type != 0 && get_type(parameter.type, c).kind == TypeKind.Any &&
                    !Captured.Contains(symbol) && !BindingAlreadyTyped(symbol) &&
                    !ClosedScalarParameters.ContainsKey(symbol) && declarations[symbol].Count() == 1 &&
                    names[symbol].All(read => incoming[read] == 1 && MlirPlainClasses.ReadOnlyUse(read, c, Parents)) &&
                    inferred.TryAdd(symbol, input);
            }

            string ScalarStorage(Node node) => node.type == 0 ? null : get_type(node.type, c).kind switch
            {
                TypeKind.Number => "f64",
                TypeKind.Boolean => "i1",
                TypeKind.String => "!tsnet.string",
                _ => null
            };
        }

        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }
    }

    bool BindingAlreadyTyped(int symbol) =>
        HasStaticBinding(symbol) || StaticCallbacks.Contains(symbol) ||
        CallbackBooleanLocals.Contains(symbol) ||
        TypedCallbackBindings.ContainsKey(symbol) || ProjectedCallbackBindings.Contains(symbol) ||
        ReturnedClosureBindings.ContainsKey(symbol) || TypedArrayBindings.ContainsKey(symbol) ||
        PlainClasses.Instances.ContainsKey(symbol) || PlainClasses.LocalInstances.ContainsKey(symbol) ||
        PlainClasses.LocalRecordChoices.ContainsKey(symbol);

    void PlanMutableReturnedClosures(Compiler c)
    {
        Node N(int id) => get_node(id, c);
        bool HasMutableState(Node factory) => factory.left != 0 && N(factory.left).kind == NodeKind.Block &&
            HasCapturedLocal(N(factory.left).children);
        bool ReturnsClosure(Node factory)
        {
            if (factory.left == 0 || N(factory.left).kind != NodeKind.Block) return false;
            int last = 0;
            for (int statement = N(factory.left).children; statement != 0; statement = N(statement).next)
                last = statement;
            return last != 0 && N(last) is { kind: NodeKind.Return, left: not 0 } exit &&
                N(exit.left) is { kind: NodeKind.FunctionValue, left: not 0 };
        }
        bool HasCapturedLocal(int statement)
        {
            for (; statement != 0; statement = N(statement).next)
            {
                var node = N(statement);
                if (IsCapturedLocal(node)) return true;
                if (node is not { kind: NodeKind.Block, name: 0 }) continue;
                for (int child = node.children; child != 0; child = N(child).next)
                    if (IsCapturedLocal(N(child))) return true;
            }
            return false;
        }
        bool IsCapturedLocal(Node node) => node is { kind: NodeKind.Variable, constant: false } &&
            Captured.Contains(node.symbol);
        MlirPlainClasses.Field ClosureField(Node binding)
        {
            if (LocalArrowCells.TryGetValue(binding.symbol, out var cell))
                return new(binding.name, 0, "!tsnet.clr_record", Nested: [cell], SharedCell: true);
            if (ScalarClosureStorage(binding, c) is { } storage)
                return new(binding.name, 0, storage);
            // A nested CLR record field keeps the original class reference, preserving aliases.
            return PlainClasses.LocalInstances.TryGetValue(binding.symbol, out var record)
                ? new(binding.name, 0, "!tsnet.clr_record", Nested: record) : null;
        }
        var nested = Declarations.Where(entry => entry.Value is { Scope: > 0, IsParameter: false, IsVar: false,
                Source: { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } source } &&
            N(source.left) is { kind: NodeKind.FunctionValue, left: not 0 } value &&
            // Include direct closure factories even when the captured state belongs to their caller.
            (HasMutableState(N(value.left)) || ReturnsClosure(N(value.left)))).ToArray();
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
        var localFactories = new Dictionary<int, LocalRecordFactory>();
        var aliasesByFunction = new Dictionary<int, int[]>();
        foreach (var (id, declaration) in nested)
        {
            var binding = declaration.Source;
            int outer = Owner(id);
            if (!DirectLocalSites(id, outer, out var sites)) continue;
            var entries = new HashSet<int>();
            var siblings = new Dictionary<int, MlirPlainClasses.RootCallSites>();
            bool valid = true;
            foreach (int call in sites.Calls)
            {
                int caller = Owner(call);
                if (caller == outer) { entries.Add(call); continue; }
                if (caller == 0 || Parents.at(caller) == 0) { valid = false; break; }
                int siblingDeclaration = Parents.at(Parents.at(caller));
                int siblingBinding = N(siblingDeclaration).symbol;
                if (siblingBinding == binding.symbol || Captured.Contains(siblingBinding) ||
                    !DirectLocalSites(siblingDeclaration, outer, out var sibling) ||
                    get_symbol(sibling.Function.symbol, c).function != caller ||
                    sibling.Calls.Any(entry => Owner(entry) != outer))
                {
                    valid = false;
                    break;
                }
                siblings.TryAdd(siblingBinding, sibling);
                entries.UnionWith(sibling.Calls);
            }
            if (!valid) continue;
            localFactories.Add(sites.Function.symbol, new(id, outer, entries.ToArray(), siblings));
            roots.Add(sites);
        }
        var planned = FindRecordClosures(c, roots.ToArray(), names, functions, declarations, module, incoming,
            localFactories).Values;
        var directUses = planned.Where(closure => closure.DirectFunctions != null)
            .SelectMany(closure => closure.DirectFunctions.Keys).ToLookup(symbol => symbol);
        foreach (var closure in planned)
        {
            if (closure.DirectFunctions?.Keys.Any(symbol => directUses[symbol].Count() != 1) == true ||
                closure.Bindings.Any(id => PlainClasses.Instances.ContainsKey(N(id).symbol) ||
                PlainClasses.LocalInstances.ContainsKey(N(id).symbol))) continue;
            var state = closure.State.Select(N).ToDictionary(binding => binding.symbol, ClosureField);
            SelectRecordClosure(closure, state, module, c);
            if (closure.DirectFunctions != null)
                foreach (var (binding, direct) in closure.DirectFunctions)
                {
                    if (aliasesByFunction.TryGetValue(binding, out var aliases))
                        localFunctionAliases[binding] = aliases;
                    SelectDirectLocalFunction(binding, direct);
                    Captured.Remove(binding);
                    Captured.ExceptWith(direct.Captures.Select(capture => capture.symbol));
                }
            for (int id = closure.Function.children; id != 0; id = N(id).next)
            {
                var parameter = N(id);
                if (!HasStringArrayElements(parameter, c)) continue;
                TypedArrayBindings.Add(parameter.symbol, StringArrayStorage);
                NullableStringRowBindings.Add(parameter.symbol);
            }
        }

        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }

        bool DirectLocalSites(int id, int outer, out MlirPlainClasses.RootCallSites sites)
        {
            sites = default;
            if (id == 0 || outer == 0 || Owner(id) != outer ||
                N(outer) is { right: not 0 } or { fourth: not 0 } or { internal_continuation: true } ||
                !Declarations.TryGetValue(id, out var declaration) ||
                declaration is not { IsParameter: false, IsVar: false,
                    Source: { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } binding } ||
                declarations[binding.symbol].Count() != 1) return false;
            var value = N(binding.left);
            if (value is not { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } || incoming[binding.left] != 1 || Parents.at(binding.left) != id ||
                functions[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                get_symbol(value.symbol, c).function != value.left || Parents.at(value.left) != binding.left) return false;
            var function = N(value.left);
            if (function is not { kind: NodeKind.Function, constant: false, right: 0, fourth: 0, internal_continuation: false } ||
                function.symbol != value.symbol ||
                function.third != 0 && !is_text(get_token(N(function.third).token, c).text, "function prototype", c) ||
                !LocalFunctionCallReferences(id, binding.symbol, outer, out var references, out var aliases) ||
                MlirPlainClasses.OrdinaryCallSites(c, this, binding.symbol, function, names, incoming,
                    references: references) is not {} direct ||
                direct.Calls.Length == 0) return false;
            aliasesByFunction[binding.symbol] = aliases;
            sites = direct;
            return true;
        }

        bool LocalFunctionCallReferences(int declaration, int binding, int owner,
            out int[] callReferences, out int[] aliasBindings)
        {
            callReferences = [];
            aliasBindings = [];
            var aliases = new HashSet<int>();
            var declarationByBinding = new Dictionary<int, int> { [binding] = declaration };
            var pending = new Queue<int>();
            var seen = new HashSet<int> { binding };
            var calls = new HashSet<int>();
            pending.Enqueue(binding);

            while (pending.TryDequeue(out int currentBinding))
            {
                foreach (int read in names[currentBinding])
                {
                    int parent = Parents.at(read);
                    var use = N(parent);
                    if (use is { kind: NodeKind.Call, left: var target } && target == read)
                    {
                        if (Owner(parent) != owner ||
                            !BindingPrecedes(declarationByBinding[currentBinding], parent, incoming, c)) return false;
                        calls.Add(read);
                        continue;
                    }

                    // A function value can be copied through local const names
                    // only when every copy remains in this function and every
                    // later read is a direct call. Any other use can observe
                    // identity or the value captured before a later write.
                    if (parent == 0 || N(parent) is not
                        { kind: NodeKind.Variable, left: var initializer, right: 0, third: 0, fourth: 0 } source ||
                        initializer != read || N(read) is not { kind: NodeKind.Name, symbol: not 0 } ||
                        !Declarations.TryGetValue(parent, out var alias) ||
                        alias is not { IsParameter: false, IsVar: false, Scope: > 0 } ||
                        !alias.Storage.constant || alias.Storage.symbol == 0 ||
                        alias.Storage.symbol != N(parent).symbol || declarations[alias.Storage.symbol].Count() != 1 ||
                        Owner(parent) != owner || incoming[read] != 1 || incoming[parent] != 1 ||
                        !BindingPrecedes(declarationByBinding[currentBinding], parent, incoming, c) ||
                        !seen.Add(alias.Storage.symbol)) return false;

                    aliases.Add(alias.Storage.symbol);
                    declarationByBinding.Add(alias.Storage.symbol, parent);
                    pending.Enqueue(alias.Storage.symbol);
                }
            }

            if (calls.Count == 0) return false;
            callReferences = calls.Order().ToArray();
            aliasBindings = aliases.ToArray();
            return true;
        }
    }

    void SelectRecordClosure(RecordClosure closure, Dictionary<int, MlirPlainClasses.Field> state,
        HashSet<int> module, Compiler c, IReadOnlySet<int> inherited = null)
    {
        var layout = state.Values.ToArray();
        var captured = new MlirPlainClasses.ClosureObject(null, state, layout);
        PlainClasses.ClosureObjects.Add(closure.Creation, captured);
        PlainClasses.ClosureMethods.Add(closure.Function.symbol, captured);
        PlainClasses.Methods.Add(closure.Function.symbol);
        PlainClasses.RecordResults.Add(closure.Factory.symbol, layout);
        Captured.ExceptWith(state.Keys.Where(symbol => inherited?.Contains(symbol) != true));
        foreach (int declaration in closure.Bindings)
        {
            int symbol = get_node(declaration, c).symbol;
            (module.Contains(declaration) ? PlainClasses.Instances : PlainClasses.LocalInstances).Add(symbol, layout);
            Captured.Remove(symbol);
        }
        foreach (int call in closure.Calls) RecordClosureCalls.Add(call, closure.Function.symbol);
        foreach (int call in closure.SelfCalls) PlainClasses.SiblingClosureCalls.Add(call, closure.Function.symbol);
    }
}
