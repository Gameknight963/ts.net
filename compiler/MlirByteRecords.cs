using System.Globalization;
using System.Text;
using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string ByteRecordStorage = "!tsnet.byte_record";
    internal readonly HashSet<int> ByteRecordBindings = [];
    internal readonly HashSet<int> OptionalByteRecordParameters = [];
    internal readonly Dictionary<int, ByteRecordField> ByteRecordFields = [];
    internal readonly HashSet<int> ByteRecordReturns = [];
    internal readonly HashSet<int> ByteRecordCreations = [];
    internal readonly HashSet<int> ByteRecordReads = [];
    internal readonly HashSet<int> ByteRecordWrites = [];
    internal readonly HashSet<int> EnumerableByteRecordCreations = [];
    internal readonly HashSet<int> ByteRecordKeyCalls = [];
    internal readonly HashSet<int> ByteRecordKeyLoops = [];
    internal readonly Dictionary<int, bool> KnownBranches = [];
    readonly HashSet<int> uncalledArrowBodies = [];

    internal sealed record ByteRecordField(int Receiver, int Name, int[] Holders, int[] Indices, int[] Values, int TuplePattern = 0);

    sealed record ByteRecordPlan(int[] Functions, int[] Bindings, int[] OptionalParameters,
        int[] Creations, int[] Reads, Dictionary<int, ByteRecordField> Fields,
        Dictionary<int, int> Writes, int[] KeyCalls, int[] KeyLoops, int[] SnapshotReads, Dictionary<int, bool> Branches);
    sealed record ByteRecordPlans(Dictionary<int, ByteRecordPlan> ByWrite, List<ByteRecordPlan> Absent);

    void ValidateByteRecordFields(Compiler c)
    {
        foreach (var (read, field) in ByteRecordFields)
        {
            if (PlainClasses.Reads.GetValueOrDefault(read)?.Storage == ByteRecordStorage &&
                field.Holders.All(holder => !recordCopyCandidates.ContainsKey(holder) ||
                    RecordCopyCalls.ContainsKey(holder))) continue;
            var token = get_token(get_node(read, c).token, c);
            throw new MlirTypedRejectionException(
                $"Dynamic code is disabled. The byte record field at {token.line}:{token.column} needs a proven record layout.");
        }
    }

    internal bool InDeadBranch(int id, Compiler c, int[] incoming) =>
        InDeadBranch(id, KnownBranches, c, incoming);

    bool InDeadBranch(int id, Dictionary<int, bool> branches, Compiler c, int[] incoming)
    {
        if (id == 0) return false;
        // Closed constructor callback fallbacks also have a proved dead arm.
        if (OmittedLogicalArms.Count != 0)
            for (int child = id; child != 0;)
            {
                if (OmittedLogicalArms.Contains(child)) return true;
                int parent = Parents.at(child);
                if (parent == 0 || incoming[child] != 1 || incoming[parent] != 1) break;
                child = parent;
            }
        if (branches.Count == 0) return false;
        for (int parent = Parents.at(id); parent != 0; id = parent, parent = Parents.at(parent))
        {
            if (incoming[id] != 1 || incoming[parent] != 1) return false;
            var node = get_node(parent, c);
            if (node.kind == NodeKind.Function) return deadInlineFunctions.Contains(parent);
            if (node.kind == NodeKind.FunctionValue) break;
            if (branches.TryGetValue(parent, out bool live) && id == (live ? node.third : node.right)) return true;
        }
        return false;
    }

    internal bool IsUncalledPrivateArrow(Node function, Compiler c) =>
        uncalledArrowBodies.Count != 0 && function.symbol != 0 &&
        uncalledArrowBodies.Contains(get_symbol(function.symbol, c).function);

    void PlanUncalledPrivateArrows(Compiler c)
    {
        if (KnownBranches.Count == 0 || ModuleArrows.Count == 0) return;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var candidates = ModuleArrows.Where(entry => c.ModuleLocalArrowBindings.Contains(entry.Key) &&
            entry.Value.Calls.Length != 0 && entry.Value.Calls.All(call => InDeadBranch(call, c, incoming))).ToArray();
        if (candidates.Length == 0) return;
        // Inspect all physical references, including references that other
        // analyses may have excluded from their capture scans.
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        foreach (var (binding, arrow) in candidates)
        {
            int function = get_symbol(arrow.Function.symbol, c).function;
            if (incoming[function] != 1 || names.Contains(arrow.Function.symbol) ||
                !names[binding].All(reference => incoming[reference] == 1 &&
                    N(Parents.at(reference)).left == reference && arrow.Calls.Contains(Parents.at(reference)))) continue;
            uncalledArrowBodies.Add(function);
            PlainClasses.ErasedFunctions.Add(arrow.Function.symbol);
        }
    }

    void ValidateConstructorReadIntrinsics(Compiler c)
    {
        if (!c.HasPendingArrayTests && !ByteRecordKeyCalls.Any(call => get_node(get_node(call, c).left, c).object_keys_proof)) return;
        // A computed read may expose Array or Object through an inherited
        // constructor. Validate all retained bodies against the final typed read plans.
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool TypedStringIndex(Node index)
        {
            if (index is not { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                N(index.left).type == 0 || get_type(N(index.left).type, c).kind != TypeKind.String) return false;
            var key = N(index.right);
            return key.kind == NodeKind.Undefined ||
                key.type != 0 && get_type(key.type, c).kind == TypeKind.Number ||
                key.kind == NodeKind.Name && (RegexCallbackScalars.GetValueOrDefault(key.symbol) == "f64" ||
                    InferredNumericLocals.Contains(key.symbol));
        }
        int[] incoming = null;
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            if (N(id) is not { kind: NodeKind.Index or NodeKind.ChainIndex, object_keys_proof: true } ||
                ByteRecordReads.Contains(id) || PlainClasses.TupleMapReads.Contains(id) ||
                PlainClasses.ComputedRecordFieldIndices.Contains(id) || PlainClasses.RecordFieldSelections.ContainsKey(id) ||
                N(N(id).right) is { kind: NodeKind.Name } key && InferredNumericLocals.Contains(key.symbol) ||
                TypedStringIndex(N(id)) ||
                IsReplacementStringIndex(N(id), c)) continue;
            if (!InsideOmittedBody(id))
            {
                throw new MlirTypedRejectionException("Dynamic code is disabled. A computed read could expose a constructor used by a builtin test.");
            }
        }

        bool InsideOmittedBody(int id)
        {
            if (uncalledArrowBodies.Count == 0 && RecordCopyFunctions.Count == 0) return false;
            incoming ??= MlirPlainClasses.RecordIncomingEdges(c);
            for (int parent = Parents.at(id); parent != 0; id = parent, parent = Parents.at(parent))
            {
                if (incoming[id] != 1) return false;
                var enclosing = N(parent);
                if (enclosing.kind == NodeKind.Function) return incoming[parent] <= 1 && enclosing.left == id &&
                    (uncalledArrowBodies.Contains(parent) || RecordCopyFunctions.Contains(enclosing.symbol));
                if (incoming[parent] != 1 || enclosing.kind == NodeKind.FunctionValue) return false;
            }
            return false;
        }
    }

    ByteRecordPlans FindByteRecords(Compiler c, ILookup<int, int> names, ILookup<int, int> functionValues,
        ILookup<int, int> returns, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        HashSet<int> module, int[] incoming, Func<int, bool> presentBytes)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool PlainObject(Node node) => node is
            { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false };
        bool IsObjectKeys(Node call, int value) =>
            call is { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0 } &&
            value != 0 && call.children == value && N(value).next == 0 &&
            N(call.left) is { kind: NodeKind.ObjectKeysFunction } or { kind: NodeKind.Property, object_keys_proof: true };
        var sites = MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming)
            .ToDictionary(site => get_symbol(site.Function.symbol, c).function);
        ILookup<int, (int Owner, int Index)> callSites = null;
        var fieldCandidates = new Dictionary<int, ByteRecordField>();
        var fieldAliases = new Dictionary<int, (int Owner, int Symbol)>();
        foreach (var (owner, site) in sites)
        {
            int position = 0;
            foreach (int parameter in MlirPlainClasses.CallbackNodes(c, site.Function.children))
            {
                var formal = N(parameter);
                int index = position++;
                if (formal.constant || formal.type == 0 || get_type(formal.type, c).kind is not (TypeKind.Shape or TypeKind.Any) ||
                    Captured.Contains(formal.symbol) || declarations[formal.symbol].Count() != 1) continue;
                AddFieldCandidates(formal.symbol, owner, site.Arguments.Select(arguments => arguments[index]));
            }
        }
        foreach (var (_, binding) in Declarations)
        {
            if (binding is not { Scope: > 0, IsVar: false, IsParameter: false, Source:
                    { kind: NodeKind.Variable, constant: true, left: not 0, symbol: not 0 } source } ||
                N(source.left).kind != NodeKind.Index || Captured.Contains(source.symbol) ||
                declarations[source.symbol].Count() != 1) continue;
            int owner = FunctionOwner(binding.Scope);
            if (owner != 0) AddFieldCandidates(source.symbol, owner, arguments: null);
        }
        foreach (int pattern in PlainClasses.TupleMapCandidates.SelectMany(map => map.Values.Patterns).Distinct())
        {
            foreach (int id in MlirPlainClasses.CallbackNodes(c, N(pattern).children))
            {
                if (incoming[id] != 1 || !Declarations.TryGetValue(id, out var binding) ||
                    binding is not { Scope: > 0, IsVar: false, IsParameter: false, Source:
                        { kind: NodeKind.Binding, symbol: not 0, left: 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } target } ||
                    Captured.Contains(target.symbol) || declarations[target.symbol].Count() != 1) continue;
                int owner = FunctionOwner(binding.Scope);
                if (owner != 0) AddFieldCandidates(target.symbol, owner, arguments: null, tuplePattern: pattern);
            }
        }

        int FunctionOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }

        void AddFieldCandidates(int symbol, int owner, IEnumerable<int> arguments, int tuplePattern = 0)
        {
            (int[] Holders, int[] Indices)? sources = null;
            foreach (int receiver in names[symbol])
            {
                if (tuplePattern != 0 ? !BindingPrecedes(tuplePattern, receiver, incoming, c) :
                    arguments == null && LocalInitializer(receiver) == 0) continue;
                int read = Parents.at(receiver);
                var member = N(read);
                if (member is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                    member.left != receiver || MlirPlainClasses.InheritedObjectProperty(member.name, c)) continue;
                int declaration = Parents.at(read);
                int alias = 0;
                if (!OptionalArgument(read, owner))
                {
                    if (!Declarations.TryGetValue(declaration, out var binding) ||
                        binding is not { Scope: > 0, IsVar: false, IsParameter: false, Source:
                            { kind: NodeKind.Variable, constant: true, symbol: not 0 } local } ||
                        local.left != read || Captured.Contains(local.symbol) || declarations[local.symbol].Count() != 1 ||
                        names[local.symbol].Any(use => LocalInitializer(use) != read) ||
                        !names[local.symbol].Any(use => OptionalArgument(use, owner) ||
                            N(Parents.at(use)) is { kind: NodeKind.ForIn } loop && loop.right == use)) continue;
                    alias = local.symbol;
                }
                // The record planner proves which literals reach the destructured column.
                if (tuplePattern != 0) fieldCandidates.Add(read, new(symbol, member.name, [], [], [], tuplePattern));
                else
                {
                    sources ??= HolderSources(arguments ?? [receiver]);
                    if (sources is not { } source || source.Holders.Length == 0 || FieldValues(source.Holders, member.name) is not {} values)
                        continue;
                    fieldCandidates.Add(read, new(symbol, member.name, source.Holders, source.Indices, values));
                }
                if (alias != 0) fieldAliases.Add(read, (owner, alias));
            }
        }
        bool OptionalArgument(int argument, int owner)
        {
            int call = Parents.at(argument);
            return N(call).kind == NodeKind.Call && TryForwardArgument(call, argument, out int target, out int callee, out _) &&
                callee != owner && N(target).constant;
        }
        var fieldUses = fieldCandidates.SelectMany(field => field.Value.Values.Select(value => (value, field.Key)))
            .ToLookup(entry => entry.value, entry => entry.Key);
        var plans = new Dictionary<int, ByteRecordPlan>();
        var absentPlans = new List<ByteRecordPlan>();
        var plannedCreations = new HashSet<int>();
        var plannedBindings = new HashSet<int>();
        var plannedReturns = new HashSet<int>();
        var literalRoots = Declarations.Values.Select(binding => binding.Source.left)
            .Concat(sites.Values.SelectMany(site => site.Arguments).SelectMany(arguments => arguments))
            .Concat(fieldUses.Select(group => group.Key))
            .Where(id => PlainObject(N(id))).Distinct();
        var absentRoots = fieldCandidates.Where(field => field.Value.Values.Length == 0).Select(field => field.Key);
        foreach (int root in literalRoots.Concat(absentRoots))
        {
            if (plannedCreations.Contains(root)) continue;
            bool absent = fieldCandidates.ContainsKey(root);
            var symbols = new HashSet<int>();
            var optionalParameters = new Dictionary<int, int>();
            var fields = new Dictionary<int, ByteRecordField>();
            var creations = new HashSet<int>();
            var reads = new HashSet<int>();
            var snapshotReads = new HashSet<int>();
            var branches = new Dictionary<int, bool>();
            var writes = new Dictionary<int, int>();
            var keyCalls = new HashSet<int>();
            var keyLoops = new HashSet<int>();
            var requiredKeyCalls = new HashSet<int>();
            var visitedUses = new HashSet<int>();
            var requiredValues = new HashSet<int>();
            var returned = new Dictionary<int, HashSet<int>>();
            var pending = new Queue<(int Owner, int Parameter, int Position)>();
            if (!Require(root) || !FollowCalls() ||
                !optionalParameters.All(parameter => GuardedOptionalUses(parameter.Key, parameter.Value)) ||
                !fields.Keys.Where(fieldAliases.ContainsKey).All(field =>
                    GuardedOptionalUses(fieldAliases[field].Symbol, fieldAliases[field].Owner)) ||
                (absent ? creations.Count != 0 || writes.Count != 0 || keyLoops.Count == 0 : writes.Count == 0) ||
                keyCalls.Count == 0 && keyLoops.Count == 0 && creations.Any(id => N(id).children != 0) ||
                branches.Count != 0 && !writes.Values.All(presentBytes) ||
                !requiredKeyCalls.All(key => keyCalls.Contains(key) || keyLoops.Contains(key)) ||
                keyLoops.Count != 0 && !writes.Keys.All(PreservesPrototype) || writes.Keys.Any(plans.ContainsKey) ||
                creations.Overlaps(plannedCreations) || symbols.Overlaps(plannedBindings) ||
                plannedReturns.Overlaps(returned.Keys)) continue;
            var plan = new ByteRecordPlan(returned.Keys.Select(function => sites[function].Function.symbol).ToArray(),
                symbols.ToArray(), optionalParameters.Keys.ToArray(), creations.ToArray(), reads.ToArray(), fields, writes,
                keyCalls.ToArray(), keyLoops.ToArray(), snapshotReads.ToArray(), branches);
            plannedCreations.UnionWith(creations);
            plannedBindings.UnionWith(symbols);
            plannedReturns.UnionWith(returned.Keys);
            if (absent) absentPlans.Add(plan);
            else foreach (int write in writes.Keys) plans.Add(write, plan);

            bool FollowCalls()
            {
                while (pending.TryDequeue(out var work))
                {
                    var site = sites[work.Owner];
                    if (work.Parameter == 0)
                    {
                        if (!returned[work.Owner].All(Require) || !site.Calls.All(Use)) return false;
                    }
                    else
                    {
                        if (!names[work.Parameter].All(Use)) return false;
                        for (int i = 0; i < site.Calls.Length; i++)
                        {
                            int argument = site.Arguments[i][work.Position];
                            if (InDeadBranch(site.Calls[i], branches, c, incoming) ||
                                optionalParameters.ContainsKey(work.Parameter) && IsMissingOwnedArrayArgument(argument, c)) continue;
                            if (!Require(argument)) return false;
                        }
                    }
                }
                return true;
            }

            bool TrackReturns(int owner)
            {
                if (returned.ContainsKey(owner)) return true;
                if (!sites.TryGetValue(owner, out var site) || site.Calls.Length == 0) return false;
                var expressions = MlirPlainClasses.RecordReturnExpressions(site.Function, c, this, returns, incoming);
                if (expressions.Length == 0) return false;
                returned.Add(owner, expressions.ToHashSet());
                pending.Enqueue((owner, 0, 0));
                return true;
            }

            bool TrackParameter(int declaration, int owner, int position)
            {
                if (incoming[declaration] != 1 || !Declarations.TryGetValue(declaration, out var lexical) ||
                    !lexical.IsParameter || lexical.Scope != owner ||
                    lexical.Source is not { kind: NodeKind.Variable } parameter ||
                    !OrdinaryForwardingParameter(parameter) || declarations[parameter.symbol].Count() != 1 ||
                    Captured.Contains(parameter.symbol) || TypedArrayBindings.ContainsKey(parameter.symbol)) return false;
                if (symbols.Add(parameter.symbol))
                {
                    if (parameter.constant || sites[owner].Arguments.Any(args => IsMissingOwnedArrayArgument(args[position], c)))
                        optionalParameters.Add(parameter.symbol, owner);
                    pending.Enqueue((owner, parameter.symbol, position));
                }
                return true;
            }

            bool GuardedOptionalUses(int symbol, int owner)
            {
                // An exact optional callee can receive the same missing reference.
                var reads = names[symbol].Where(read => !PresenceRead(read) && !SafeForInRead(read) &&
                    (!TryForwardArgument(Parents.at(read), read, out int parameter, out _, out _) ||
                     !optionalParameters.ContainsKey(N(parameter).symbol))).ToHashSet();
                return ReadsHaveValue(0, false, reads, [], c, incoming, parameterBody: N(owner).left,
                    presenceOnTrue: Presence);

                bool SafeForInRead(int read)
                {
                    int parent = Parents.at(read);
                    var use = N(parent);
                    return keyLoops.Contains(parent) && use.right == read ||
                        use.kind == NodeKind.Index && use.left == read &&
                        keyLoops.Contains(KeySnapshotForRead(parent, use));
                }

                bool? Presence(int condition)
                {
                    var node = N(condition);
                    if (Negated(node) && N(node.left) is { kind: NodeKind.Name } operand && operand.symbol == symbol)
                        return false;
                    return node.kind == NodeKind.Name && node.symbol == symbol ? true : null;
                }
            }

            bool Negated(Node node) => node is { kind: NodeKind.Unary, right: 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(node.token, c).text, "!", c);

            bool PresenceRead(int read)
            {
                var use = N(Parents.at(read));
                return use.left == read && (Negated(use) || use.kind is NodeKind.If or NodeKind.Conditional);
            }

            bool RequireParameter(int declaration, int owner)
            {
                if (!sites.TryGetValue(owner, out var site)) return false;
                int position = 0;
                for (int id = site.Function.children; id != 0; id = N(id).next, position++)
                    if (id == declaration) return TrackParameter(declaration, owner, position);
                return false;
            }

            // A selected result can come from another allocation. Prove both
            // producers and every use before assigning them the same storage.
            bool Require(int value)
            {
                if (value == 0 || incoming[value] != 1) return false;
                if (!requiredValues.Add(value)) return true;
                var source = N(value);
                if (PlainObject(source))
                {
                    creations.Add(value);
                    for (int child = source.children; child != 0; child = N(child).next)
                    {
                        var field = N(child);
                        if (incoming[child] != 1 || field is not { kind: NodeKind.Property, name: not 0,
                            left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                            is_text(field.name, "__proto__", c) || incoming[field.left] != 1 ||
                            !writes.TryAdd(child, field.left)) return false;
                    }
                }
                else if (Conditional(source))
                {
                    if (!Require(source.right) || !Require(source.third)) return false;
                }
                else if (source.kind == NodeKind.Name && declarations[source.symbol].Count() == 1)
                {
                    var (declaration, lexical) = declarations[source.symbol].Single();
                    bool typed = lexical.IsParameter ? RequireParameter(declaration, lexical.Scope) :
                        AddBinding(declaration) && Require(lexical.Source.left);
                    if (!typed) return false;
                }
                else if (source.kind == NodeKind.Call)
                {
                    if (!DirectCall(value, out int owner, out _) || !TrackReturns(owner)) return false;
                }
                else if (fieldCandidates.TryGetValue(value, out var field))
                {
                    fields.Add(value, field);
                    if (!field.Values.All(Require)) return false;
                }
                else return false;
                return Use(value);
            }

            static bool Conditional(Node node) => node is { kind: NodeKind.Conditional, left: not 0,
                right: not 0, third: not 0, fourth: 0, children: 0 };

            bool AddBinding(int declaration)
            {
                if (!Declarations.TryGetValue(declaration, out var lexical) ||
                    lexical.IsVar || lexical.IsParameter || lexical.Source is not
                    { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } variable ||
                    declarations[variable.symbol].Count() != 1 ||
                    (lexical.Scope == 0 ? !module.Contains(declaration) : Captured.Contains(variable.symbol)))
                    return false;
                return !symbols.Add(variable.symbol) || names[variable.symbol].All(Use);
            }

            bool Use(int value)
            {
                int parent = Parents.at(value);
                var use = N(parent);
                if (incoming[value] != 1 || incoming[parent] != 1) return false;
                if (!visitedUses.Add(value)) return true;
                if (fieldUses.Contains(value)) return fieldUses[value].All(Require);
                if (N(value) is { kind: NodeKind.Name } name && symbols.Contains(name.symbol) && PresenceRead(value))
                    return true;
                if (IsObjectKeys(use, value)) return keyCalls.Add(parent);
                if (use.kind == NodeKind.ForIn && use.right == value &&
                    SupportsTypedArrayIteration(parent, use with { kind = NodeKind.ForOf }, TypeKind.String, c))
                    return keyLoops.Add(parent);
                if (Conditional(use) && (use.right == value || use.third == value)) return Require(parent);
                if (use.kind == NodeKind.Call && use.left != value)
                    return TryForwardArgument(parent, value, out int parameter, out int calleeOwner, out int position) &&
                        TrackParameter(parameter, calleeOwner, position);
                if (use.left != value) return false;
                if (use.kind == NodeKind.Variable) return AddBinding(parent);
                if (use.kind == NodeKind.Return)
                {
                    int owner = FunctionOwner(parent);
                    return TrackReturns(owner) && returned[owner].Contains(value);
                }
                if (use.third != 0 || use.fourth != 0 || use.children != 0) return false;
                int key = use.kind switch
                {
                    NodeKind.Property when use.right == 0 => use.name,
                    NodeKind.Index when N(use.right).kind == NodeKind.String => get_token(N(use.right).token, c).text,
                    _ => 0
                };
                if (key == 0 && (use.kind != NodeKind.Index || use.right == 0 ||
                    N(use.right).type == 0 || get_type(N(use.right).type, c).kind != TypeKind.String)) return false;

                int operation = Parents.at(parent);
                var assignment = N(operation);
                if (assignment.left == parent && PlainAssignment(assignment, c) && incoming[operation] == 1)
                    return writes.TryAdd(operation, assignment.right);
                if (!MlirPlainClasses.ReadOnlyUse(parent, c, Parents, stopAtOuterProperty: true)) return false;
                if (key == 0)
                {
                    int source = KeySnapshotForRead(parent, use);
                    if (source == 0) return false;
                    requiredKeyCalls.Add(source);
                    snapshotReads.Add(parent);
                    PlanSnapshotBranches(parent);
                }
                else if (!SafeByteRecordRead(key, c)) return false;
                return reads.Add(parent);
            }

            void PlanSnapshotBranches(int read)
            {
                int declaration = Parents.at(read);
                if (!Declarations.TryGetValue(declaration, out var binding) || binding.IsVar || binding.IsParameter ||
                    binding.Scope <= 0 || binding.Source is not
                        { kind: NodeKind.Variable, symbol: not 0, right: 0, third: 0, fourth: 0 } local ||
                    local.left != read || Captured.Contains(local.symbol) || declarations[local.symbol].Count() != 1) return;
                var uses = names[local.symbol];
                var tests = new Dictionary<int, bool>();
                foreach (int reference in uses)
                {
                    int call = Parents.at(reference);
                    int statement = Parents.at(call);
                    var test = N(call);
                    if (N(statement) is not { kind: NodeKind.If } branch || branch.left != call ||
                        test.children != reference || incoming[call] != 1 || incoming[statement] != 1) continue;
                    if (IsArrayBufferViewTest(test, c)) tests.Add(statement, true);
                    else if (MlirPlainClasses.IsCertifiedArrayTest(test, c)) tests.Add(statement, false);
                }
                if (tests.Count == 0 || uses.Any(reference => !BindingPrecedes(declaration, reference, incoming, c))) return;
                var reassignments = uses.Where(reference =>
                    !MlirPlainClasses.ReadOnlyUse(reference, c, Parents, stopAtOuterProperty: true)).ToArray();
                if (reassignments.Length == 0 ||
                    reassignments.Any(reference => !InDeadBranch(reference, tests, c, incoming))) return;
                foreach (var (statement, outcome) in tests) branches.TryAdd(statement, outcome);
            }

            int KeySnapshotForRead(int member, Node access)
            {
                var name = N(access.right);
                var record = N(access.left);
                if (access.kind != NodeKind.Index || incoming[access.right] != 1 ||
                    name is not { kind: NodeKind.Name, symbol: not 0 } ||
                    record is not { kind: NodeKind.Name, symbol: not 0 } ||
                    declarations[name.symbol].Count() != 1) return 0;
                var key = declarations[name.symbol].Single().Value;
                int loopId = key.Scope;
                var loop = N(loopId);
                bool forIn = loop.kind == NodeKind.ForIn;
                if (!key.Source.constant || !SupportsTypedArrayIteration(loopId,
                    forIn ? loop with { kind = NodeKind.ForOf } : loop, TypeKind.String, c)) return 0;
                var target = N(loop.left);
                if (target.kind == NodeKind.Block) target = N(target.children);
                if (target.symbol != name.symbol) return 0;
                int source = forIn ? loopId : SnapshotSource(loop.right);
                var snapshot = N(source);
                if (!forIn && !IsObjectKeys(snapshot, snapshot.children)) return 0;
                int iterated = forIn ? loop.right : snapshot.children;
                if (N(iterated) is not { kind: NodeKind.Name } receiver || receiver.symbol != record.symbol) return 0;
                // The immutable snapshot contains only own keys. The closed
                // record can add and replace entries but cannot remove them.
                for (int child = member; child != 0 && N(child).kind != NodeKind.Function; child = Parents.at(child))
                    if (Parents.at(child) == loopId) return child == loop.fourth ? source : 0;
                return 0;
            }

            bool PreservesPrototype(int write)
            {
                var source = N(write);
                if (source.kind == NodeKind.Property) return true; // Plain literal fields passed the prototype check.
                int id = source.left;
                var access = N(id);
                int name = MlirPlainClasses.RecordReadName(access, c);
                if (name != 0) return !is_text(name, "__proto__", c);
                if (MlirPlainClasses.KeyHasLiteralAffix(N(access.right), c)) return true;
                int snapshot = KeySnapshotForRead(id, access);
                return keyCalls.Contains(snapshot) || keyLoops.Contains(snapshot);
            }

            int SnapshotSource(int source)
            {
                var name = N(source);
                if (name.kind != NodeKind.Name) return source;
                if (declarations[name.symbol].Count() != 1) return 0;
                var (id, binding) = declarations[name.symbol].Single();
                if (binding.IsParameter || binding.IsVar ||
                    (binding.Scope == 0 ? !module.Contains(id) : Captured.Contains(name.symbol)) ||
                    binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0,
                        right: 0, third: 0, fourth: 0, children: 0 } local ||
                    !IsObjectKeys(N(local.left), N(local.left).children)) return 0;
                foreach (int read in names[name.symbol])
                {
                    int parent = Parents.at(read);
                    var use = N(parent);
                    if (incoming[read] != 1 || incoming[parent] != 1) return 0;
                    if (use.right == read && SupportsTypedArrayIteration(parent, use, TypeKind.String, c)) continue;
                    if (use is { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } &&
                        use.left == read && is_text(use.name, "length", c) &&
                        MlirPlainClasses.ReadOnlyUse(parent, c, Parents)) continue;
                    return 0;
                }
                return local.left;
            }
        }
        return new(plans, absentPlans);

        (int[] Holders, int[] Indices)? HolderSources(IEnumerable<int> arguments)
        {
            var holders = new HashSet<int>();
            var indices = new HashSet<int>();
            var checkedSources = new Dictionary<int, bool>();
            return arguments.All(id => Collect(id, budget: 32)) ? (holders.ToArray(), indices.ToArray()) : null;

            bool Collect(int id, int budget)
            {
                if (id == 0 || budget == 0 || incoming[id] != 1) return false;
                if (!checkedSources.TryAdd(id, false)) return checkedSources[id];
                var node = N(id);
                bool proven = node.kind switch
                {
                    NodeKind.Object => PlainObject(node) && holders.Add(id),
                    NodeKind.Name => Collect(LocalInitializer(id), budget - 1),
                    NodeKind.Index => CollectList(id, node, budget - 1),
                    NodeKind.Call when recordCopyCandidates.ContainsKey(id) => holders.Add(id),
                    NodeKind.Call => DirectCall(id, out int owner, out _) &&
                        MlirPlainClasses.RecordReturnExpressions(sites[owner].Function, c, this, returns, incoming)
                            is { Length: > 0 } exits && exits.All(exit => Collect(exit, budget - 1)),
                    NodeKind.Conditional => Collect(node.right, budget - 1) && Collect(node.third, budget - 1),
                    _ => false
                };
                checkedSources[id] = proven;
                return proven;
            }

            bool CollectList(int id, Node index, int budget)
            {
                var key = N(index.right);
                if (index is not { left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                    key.type == 0 || get_type(key.type, c).kind != TypeKind.Number) return false;
                var list = N(LocalInitializer(index.left));
                if (list is not { kind: NodeKind.Array, left: 0, right: 0, third: 0, fourth: 0, constant: false }) return false;
                indices.Add(id);
                return MlirPlainClasses.CallbackNodes(c, list.children)
                    .Concat(PushItems(N(index.left).symbol)).All(item => Collect(item, budget));
            }
        }

        int LocalInitializer(int read)
        {
            var node = N(read);
            if (incoming[read] != 1 || node.kind != NodeKind.Name ||
                Captured.Contains(node.symbol) || declarations[node.symbol].Count() != 1) return 0;
            var (declaration, binding) = declarations[node.symbol].Single();
            return binding is { Scope: > 0, IsParameter: false, IsVar: false, Source:
                { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } local } &&
                BindingPrecedes(declaration, read, incoming, c) ? local.left : 0;
        }

        // The final list proof audits all aliases, reads, and writes. Here we
        // only find the sources that might carry byte-record initializers.
        IEnumerable<int> PushItems(int symbol)
        {
            foreach (int read in names[symbol])
            {
                int member = Parents.at(read);
                int call = Parents.at(member);
                if (N(member) is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } access ||
                    access.left != read || !is_text(access.name, "push", c) ||
                    N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } invocation ||
                    invocation.left != member) continue;
                foreach (int item in MlirPlainClasses.CallbackNodes(c, invocation.children)) yield return item;
            }
        }

        int[] FieldValues(int[] holders, int name)
        {
            var values = new List<int>();
            foreach (int holder in holders)
            {
                if (incoming[holder] != 1) return null;
                var literal = N(holder);
                IEnumerable<int> properties;
                if (recordCopyCandidates.TryGetValue(holder, out var copy))
                {
                    if (copy.TupleOverrides) return null;
                    properties = copy.OutputProperties;
                }
                else if (PlainObject(literal)) properties = MlirPlainClasses.CallbackNodes(c, literal.children);
                else return null;
                bool found = false;
                foreach (int id in properties)
                {
                    var field = N(id);
                    if (field is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0,
                            third: 0, fourth: 0, children: 0, constant: false } ||
                        incoming[id] != 1 || is_text(field.name, "__proto__", c)) return null;
                    if (field.name != name) continue;
                    if (found || incoming[field.left] != 1) return null;
                    found = true;
                    if (PlainObject(N(field.left))) values.Add(field.left);
                    else if (!IsExplicitUndefined(field.left, c)) return null;
                }
            }
            return values.ToArray();
        }

        bool DirectCall(int call, out int owner, out int index)
        {
            owner = index = 0;
            callSites ??= sites.SelectMany(pair => pair.Value.Calls.Select((id, index) => (Call: id, Owner: pair.Key, Index: index)))
                .ToLookup(site => site.Call, site => (site.Owner, site.Index));
            var matches = callSites[call];
            if (matches.Count() != 1) return false;
            (owner, index) = matches.Single();
            return true;
        }

        bool TryForwardArgument(int call, int value, out int parameter, out int owner, out int position)
        {
            parameter = position = 0;
            if (!DirectCall(call, out owner, out int index)) return false;
            var site = sites[owner];
            position = Array.IndexOf(site.Arguments[index], value);
            if (position < 0) return false;
            parameter = site.Function.children;
            for (int i = 0; i < position; i++) parameter = N(parameter).next;
            return parameter != 0;
        }
    }

    static bool SafeByteRecordRead(int key, Compiler c)
    {
        var bytes = new byte[text_size(key, c)];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = text_byte(key, i, c);
        string name = Encoding.UTF8.GetString(bytes);
        // An array assigned to __proto__ exposes both its numeric elements and
        // the inherited string members of Object and Uint8Array to this record.
        return !double.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out _) &&
            name is not ("BYTES_PER_ELEMENT" or "__defineGetter__" or "__defineSetter__" or "__lookupGetter__" or
                "__lookupSetter__" or "__proto__" or "at" or "buffer" or "byteLength" or "byteOffset" or "constructor" or
                "copyWithin" or "entries" or "every" or "fill" or "filter" or "find" or "findIndex" or "findLast" or
                "findLastIndex" or "forEach" or "hasOwnProperty" or "includes" or "indexOf" or "isPrototypeOf" or "join" or
                "keys" or "lastIndexOf" or "length" or "map" or "propertyIsEnumerable" or "reduce" or "reduceRight" or
                "reverse" or "set" or "setFromBase64" or "setFromHex" or "slice" or "some" or "sort" or "subarray" or
                "toBase64" or "toHex" or "toLocaleString" or "toReversed" or "toSorted" or "toString" or "valueOf" or "values" or "with");
    }
}

internal sealed partial class MlirFrontend
{
    const string ByteRecordStorage = MlirCapturePlan.ByteRecordStorage;

    void DeclareByteRecordHelpers()
    {
        if (captures.ByteRecordCreations.Count == 0 && captures.ByteRecordFields.Count == 0) return;
        if (captures.ByteRecordCreations.Count != 0)
            module.AppendLine($"  func.func private @__tsnet_new_byte_record() -> {ByteRecordStorage}");
        if (captures.EnumerableByteRecordCreations.Count != 0)
            module.AppendLine($"  func.func private @__tsnet_new_enumerable_byte_record() -> {ByteRecordStorage}");
        if (captures.ByteRecordKeyCalls.Count != 0)
            module.AppendLine($"  func.func private @__tsnet_byte_record_keys({ByteRecordStorage}) -> !tsnet.string_array");
        if (captures.ByteRecordKeyLoops.Count != 0)
            module.AppendLine($"  func.func private @__tsnet_byte_record_for_in_keys({ByteRecordStorage}) -> !tsnet.string_array");
        module.AppendLine($"  func.func private @__tsnet_get_byte_record({ByteRecordStorage}, !tsnet.string) -> {ByteViewStorage}");
        module.AppendLine($"  func.func private @__tsnet_set_byte_record({ByteRecordStorage}, !tsnet.string, {ByteViewStorage})");
        module.AppendLine($"  func.func private @__tsnet_checked_byte_view_length({ByteViewStorage}) -> f64");
        module.AppendLine($"  func.func private @__tsnet_require_byte_view_index({ByteViewStorage}, !tsnet.number) -> {ByteViewStorage}");
    }

    static void BindByteRecordHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_new_byte_record", new("Tsnet.Runtime", "", "TypedByteRecord", "Create"));
        bindings.Add("__tsnet_new_enumerable_byte_record", new("Tsnet.Runtime", "", "TypedByteRecord", "CreateEnumerable"));
        bindings.Add("__tsnet_byte_record_keys", new("Tsnet.Runtime", "", "TypedByteRecord", "Keys"));
        bindings.Add("__tsnet_byte_record_for_in_keys", new("Tsnet.Runtime", "", "TypedByteRecord", "KeysForIn"));
        bindings.Add("__tsnet_get_byte_record", new("Tsnet.Runtime", "", "TypedByteRecord", "Get"));
        bindings.Add("__tsnet_set_byte_record", new("Tsnet.Runtime", "", "TypedByteRecord", "Set"));
        bindings.Add("__tsnet_checked_byte_view_length", new("Tsnet.Runtime", "", "Js", "MlirCheckedByteViewLength"));
        bindings.Add("__tsnet_require_byte_view_index", new("Tsnet.Runtime", "", "Js", "MlirRequireByteViewIndex"));
    }

    sealed partial class Body
    {
        Value CreateByteRecord(int id)
        {
            var record = Call(owner.captures.EnumerableByteRecordCreations.Contains(id)
                ? "__tsnet_new_enumerable_byte_record" : "__tsnet_new_byte_record", ByteRecordStorage);
            for (int child = N(id).children; child != 0; child = N(child).next)
            {
                var field = N(child);
                SetByteRecord(record, Literal(field.name), Expression(field.left), field);
            }
            return record;
        }

        Value ByteRecordKey(Node member) => member.kind == NodeKind.Property
            ? Literal(member.name) : StringOperandOr(member.right, "undefined");

        Value ReadByteRecord(Node member) => Call("__tsnet_get_byte_record", ByteViewStorage,
            Expect(Expression(member.left), ByteRecordStorage, member), ByteRecordKey(member));

        Value WriteByteRecord(Node assignment)
        {
            var member = N(assignment.left);
            var record = Expect(Expression(member.left), ByteRecordStorage, member);
            var key = ByteRecordKey(member);
            var value = Expression(assignment.right);
            SetByteRecord(record, key, value, assignment);
            return value;
        }

        void SetByteRecord(Value record, Value key, Value value, Node node)
        {
            var view = value.Type == ByteViewStorage ? value
                : Call("__tsnet_whole_byte_view", ByteViewStorage, Expect(value, RawByteArray, node));
            Effect("__tsnet_set_byte_record", record, key, view);
        }
    }
}
