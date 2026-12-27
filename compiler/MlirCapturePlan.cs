using System.Text;
using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed record MlirLexicalBinding(Node Source, Node Storage, bool IsVar, bool IsParameter, int Scope);

// Analyze lexical bindings and choose which references require a frame.
// Storage and control-flow emission remain in the MLIR frontend.
internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> Captured = [];
    internal readonly Dictionary<int, string> StaticBindings = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field[]> StaticRecordBindings = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field[]> StaticRecordParameters = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field> StaticRecordReads = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field> StaticRecordWrites = [];
    internal bool TryReadStableStaticRegExpField(int syntax, out MlirPlainClasses.Field field)
    {
        if (!StaticRecordReads.TryGetValue(syntax, out field) || field.Storage != RegExpStorage)
            return false;
        var candidate = field;
        return !StaticRecordWrites.Values.Any(write => ReferenceEquals(write, candidate));
    }
    internal bool HasStaticBinding(int symbol) => StaticBindings.ContainsKey(symbol) || StaticRecordBindings.ContainsKey(symbol);
    internal readonly MlirPlainClasses PlainClasses = new();
    internal readonly Dictionary<int, MlirLexicalBinding> Bindings = [];
    internal readonly Dictionary<int, MlirLexicalBinding> Declarations = [];
    internal readonly Dictionary<int, Dictionary<int, MlirLexicalBinding>> Scopes = [];
    internal readonly Dictionary<int, Node> RootFunctions = [];
    internal readonly HashSet<int> WrittenFunctions = [];
    internal readonly HashSet<int> SeparateBodyVars = [];
    internal readonly Dictionary<int, int> CellSlots = [];
    internal readonly Dictionary<int, int> ScopeCellCounts = [];
    internal Vector<int> Parents { get; private init; }
    internal bool Enabled => Captured.Count != 0;
    internal readonly Dictionary<int, Node> NamedRecordCallbacks = [];
    internal readonly HashSet<int> ElidedRootCallbackValues = [];

    void LayoutCells()
    {
        // Parameter and separate body-var scopes may declare the same symbol.
        // Join their layouts so a slot miss can safely continue to the parent.
        var groups = Scopes.Keys.ToDictionary(scope => scope, scope => scope);
        int Group(int scope)
        {
            if (groups[scope] != scope) groups[scope] = Group(groups[scope]);
            return groups[scope];
        }
        var owners = new Dictionary<int, int>();
        foreach (var (scope, bindings) in Scopes)
            foreach (int symbol in bindings.Keys)
                if (owners.TryGetValue(symbol, out int previous)) groups[Group(scope)] = Group(previous);
                else owners.Add(symbol, scope);
        var layouts = new Dictionary<int, Dictionary<int, int>>();
        foreach (var (scope, bindings) in Scopes)
        {
            int group = Group(scope);
            if (!layouts.TryGetValue(group, out var layout)) layouts.Add(group, layout = []);
            foreach (int symbol in bindings.Keys)
                if (!layout.ContainsKey(symbol)) layout.Add(symbol, layout.Count);
        }
        foreach (int scope in Scopes.Keys) ScopeCellCounts.Add(scope, layouts[Group(scope)].Count);
        foreach (var layout in layouts.Values)
            foreach (var (symbol, slot) in layout) CellSlots.Add(symbol, slot);
    }

    internal static MlirCapturePlan Create(Compiler c, bool typedModuleStorage = false,
        List<MlirFunctionVariants.ClassMethodVariant> classVariants = null)
        => Create(c, typedModuleStorage, getterBranches: null, classVariants: classVariants);

    static MlirCapturePlan Create(Compiler c, bool typedModuleStorage, Dictionary<int, GetterBranch> getterBranches,
        OmittedGuardReplay omittedGuards = null, List<MlirFunctionVariants.ClassMethodVariant> classVariants = null,
        ClassOmissionReplay classOmissions = null)
    {
        var parents = il_node_parents(c);
        var result = new MlirCapturePlan { Parents = parents };
        if (typedModuleStorage) result.PlanOptionalStackCapture(c);
        var declarations = new List<MlirLexicalBinding>();
        var declarationOwners = new Dictionary<int, int>();
        string Text(int id)
        {
            var bytes = new byte[text_size(id, c)];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = text_byte(id, i, c);
            return Encoding.UTF8.GetString(bytes);
        }
        string Op(Node node) => Text(get_token(node.token, c).text);
        int Function(int id)
        {
            for (int current = id; current != 0; current = parents.at(current))
                if (get_node(current, c).kind == NodeKind.Function) return current;
            return 0;
        }
        Dictionary<int, int> deferredClassInnerBindings = new();
        HashSet<int> nestedNameSymbols = new();
        if (typedModuleStorage)
        {
            IEnumerable<int> ModuleStatements(int first)
            {
                for (int id = first; id != 0; id = get_node(id, c).next)
                    if (get_node(id, c) is { kind: NodeKind.Block, name: 0 } block)
                        foreach (int child in ModuleStatements(block.children)) yield return child;
                    else yield return id;
            }
            HashSet<int> moduleStatements = ModuleStatements(c.statements).ToHashSet();
            for (int read = 1; read <= c.node_store.count(); read++)
                if (get_node(read, c) is { kind: NodeKind.Name, symbol: not 0 } name && Function(read) != 0)
                    nestedNameSymbols.Add(name.symbol);
            for (int id = 1; id <= c.node_store.count(); id++)
            {
                Node declaration = get_node(id, c);
                if (declaration.kind != NodeKind.Variable || declaration.symbol == 0 || declaration.left == 0 ||
                    !moduleStatements.Contains(id) || get_node(declaration.left, c) is not { kind: NodeKind.Call, left: not 0 } call ||
                    !is_text(get_token(call.token, c).text, "class definition", c)) continue;
                int factory = scalar_field_function(call.left, c);
                if (factory == 0 || get_node(factory, c) is not { left: not 0 } function ||
                    get_node(function.left, c) is not { kind: NodeKind.Block } body) continue;
                for (int member = body.children; member != 0; member = get_node(member, c).next)
                {
                    Node binding = get_node(member, c);
                    if (binding.kind != NodeKind.Variable || binding.symbol == 0 || binding.left == 0 ||
                        get_node(binding.left, c).kind != NodeKind.ClassValue) continue;
                    if (nestedNameSymbols.Contains(binding.symbol))
                        deferredClassInnerBindings[binding.symbol] = declaration.symbol;
                    break;
                }
            }
        }
        bool Parameter(int id, int owner)
        {
            if (owner == 0) return false;
            int child = id;
            while (parents.at(child) != owner && parents.at(child) != 0) child = parents.at(child);
            for (int p = get_node(owner, c).children; p != 0; p = get_node(p, c).next)
            {
                if (p != child) continue;
                if (id == p) return true;
                int pattern = get_node(p, c).right;
                for (int current = id; current != p && current != 0; current = parents.at(current))
                    if (current == pattern) return true;
            }
            return false;
        }
        for (int id = c.functions; id != 0; id = get_node(id, c).next)
        {
            var fn = get_node(id, c);
            if (parents.at(id) == 0) result.RootFunctions[fn.symbol] = fn;
            for (int p = fn.children; p != 0; p = get_node(p, c).next)
                if (get_node(p, c).left != 0 || get_node(p, c).right != 0 || get_node(p, c).third != 0) result.SeparateBodyVars.Add(id);
        }
        var asyncScopes = new Dictionary<int, (Node Marker, int Scope, int Owner)>();
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var marker = get_node(id, c);
            if (marker.kind != NodeKind.AsyncBindingScope) continue;
            if (marker.symbol == 0 || marker.left == 0 || get_node(marker.left, c).kind != NodeKind.Number)
                throw new CompilationException("Invalid async binding scope marker");
            double value = number(get_token(get_node(marker.left, c).token, c).text, c);
            if (value < 1 || value > c.node_store.count() || value != Math.Truncate(value))
                throw new CompilationException("Invalid async source scope ID");
            int scope = (int)value; int owner = Function(id); var sourceScope = get_node(scope, c);
            if (Text(marker.name) == "var" && sourceScope.kind == NodeKind.Function && sourceScope.internal_continuation)
            {
                int sourceFunction = scope;
                while (sourceFunction != 0 && get_node(sourceFunction, c).internal_continuation)
                    sourceFunction = Function(parents.at(sourceFunction));
                if (sourceFunction != 0 && get_node(sourceFunction, c).right != 0 &&
                    Text(get_node(get_node(sourceFunction, c).right, c).name) is "generator" or "async generator")
                {
                    // The deferred start is a runtime callback, not a new
                    // source var environment. Parameters and var aliases bind
                    // in the generator factory before its first next().
                    scope = owner = sourceFunction; sourceScope = get_node(scope, c);
                }
            }
            bool moduleBinding = LexicalCapturePlan.IsModuleBinding(id, c, parents);
            if (!moduleBinding && sourceScope.kind != NodeKind.Function && !(sourceScope.kind == NodeKind.Block && sourceScope.name != 0) &&
                sourceScope.kind is not (NodeKind.For or NodeKind.ForOf or NodeKind.ForIn or NodeKind.Switch))
                throw new CompilationException("Async binding source scope is not entered by MLIR");
            if (moduleBinding) { scope = owner = 0; result.Captured.Add(marker.symbol); }
            if (asyncScopes.TryGetValue(marker.symbol, out var previous) && previous.Scope != scope)
                throw new CompilationException("Conflicting async source scopes");
            asyncScopes[marker.symbol] = (marker, scope, owner);
        }
        int Scope(int id, bool parameter, bool variable)
        {
            int owner = Function(id);
            if (parameter) return owner;
            if (variable) return owner != 0 && result.SeparateBodyVars.Contains(owner) ? -owner : owner;
            for (int scope = parents.at(id); scope != 0; scope = parents.at(scope))
            {
                var entry = get_node(scope, c);
                if (entry.kind == NodeKind.Function || entry.kind == NodeKind.For || entry.kind == NodeKind.ForOf || entry.kind == NodeKind.ForIn ||
                    entry.kind == NodeKind.Switch && !entry.constant || entry.kind == NodeKind.Block && entry.name != 0)
                    return scope;
            }
            return 0;
        }
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var node = get_node(id, c);
            if (node.kind is not (NodeKind.Variable or NodeKind.Binding) || node.symbol == 0) continue;
            bool parameter = Parameter(id, Function(id));
            bool variable = !parameter && (node.kind == NodeKind.Binding ? Text(node.name) == "var" :
                node.fourth != 0 && get_node(node.fourth, c).kind == NodeKind.String && Op(get_node(node.fourth, c)) == "var");
            int scope = Scope(id, parameter, variable);
            (Node Marker, int Scope, int Owner) asyncScope = default;
            bool asyncSource = !parameter && asyncScopes.TryGetValue(node.symbol, out asyncScope);
            if (asyncSource)
            {
                variable = Text(asyncScope.Marker.name) == "var";
                scope = variable && result.SeparateBodyVars.Contains(asyncScope.Scope) ? -asyncScope.Scope : asyncScope.Scope;
                if (Function(id) != asyncScope.Owner) result.Captured.Add(node.symbol);
            }
            bool moduleBinding = !parameter && !asyncSource && LexicalCapturePlan.IsModuleBinding(id, c, parents);
            if (moduleBinding)
            {
                scope = 0;
                result.Captured.Add(node.symbol);
            }
            var storage = node;
            if (node.kind == NodeKind.Binding)
            {
                storage.kind = NodeKind.Variable; storage.name = get_symbol(node.symbol, c).name;
                storage.left = storage.right = storage.third = storage.fourth = storage.children = 0;
                storage.constant = Text(node.name) == "const";
            }
            if (parameter) { storage.constant = false; storage.right = storage.third = storage.fourth = 0; }
            else if (asyncSource && Text(asyncScope.Marker.name) == "const") storage.constant = true;
            var binding = new MlirLexicalBinding(node, storage, variable, parameter, scope);
            declarations.Add(binding); result.Declarations.Add(id, binding);
            declarationOwners.TryAdd(node.symbol, moduleBinding ? 0 : asyncSource ? asyncScope.Owner : Function(id));
            if (!result.Bindings.ContainsKey(node.symbol) || parameter) result.Bindings[node.symbol] = binding;
        }
        result.PlanUnreferencedLocalFunctions(c);
        var omittedGuardReads = new HashSet<int>();
        Func<int, bool> deadClassUse = null;
        if (typedModuleStorage)
        {
            result.PlanLiteralBranches(c);
            result.PlanClosedConstructorProofs(c);
            if (getterBranches != null)
                foreach (var (statement, branch) in getterBranches)
                {
                    result.KnownBranches.Add(statement, branch.Taken);
                    result.EvaluatedKnownBranches.Add(statement);
                }
            if (omittedGuards != null)
                foreach (var proof in omittedGuards.Proofs.Values)
                    foreach (var (statement, read) in proof.Guards)
                    {
                        if (!result.KnownBranches.TryAdd(statement, false) && result.KnownBranches[statement])
                            throw new MlirTypedRejectionException("Dynamic code is disabled. Branch proofs disagree.");
                        omittedGuardReads.Add(read);
                    }
            if (classOmissions != null)
            {
                foreach (int statement in classOmissions.NullishConditions.Keys)
                    if (!result.KnownBranches.TryAdd(statement, false) && result.KnownBranches[statement])
                        throw new MlirTypedRejectionException("Dynamic code is disabled. Branch proofs disagree.");
            }
            deadClassUse = result.PlanDeadClassUses(c, classOmissions ??
                new ClassOmissionReplay(new Dictionary<int, int>(), new Dictionary<int, int>(), []));
            result.PlanClosedShapeGuards(c);
            if (result.KnownBranches.Count != 0)
                result.earlyBranches = new(result.KnownBranches);
        }
        var branchIncoming = result.KnownBranches.Count == 0 && result.OmittedLogicalArms.Count == 0
            ? null : MlirPlainClasses.RecordIncomingEdges(c);
        // A loop's RHS can capture its TDZ binding even when the unused
        // iteration assignment disappears during suspension lowering. In that
        // case only the source-scope marker remains. It still needs a cell;
        // there is no local declaration statement that could allocate one.
        var referencedSymbols = new HashSet<int>();
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var node = get_node(id, c);
            if (!result.InUnreferencedLocalFunction(id, c) && node.kind == NodeKind.Name && node.symbol != 0 && !result.IsOmittedStackCaptureRead(id) && !omittedGuardReads.Contains(id) && !result.ConstructorGuardReads.Contains(id) &&
                deadClassUse?.Invoke(id) != true &&
                (branchIncoming == null || !result.InDeadBranch(id, c, branchIncoming)))
                referencedSymbols.Add(node.symbol);
        }
        foreach (var (symbol, source) in asyncScopes)
        {
            if (result.Bindings.ContainsKey(symbol) || !referencedSymbols.Contains(symbol)) continue;
            bool variable = Text(source.Marker.name) == "var";
            int scope = variable && result.SeparateBodyVars.Contains(source.Scope) ? -source.Scope : source.Scope;
            var storage = source.Marker;
            storage.kind = NodeKind.Variable; storage.name = get_symbol(symbol, c).name;
            storage.left = storage.right = storage.third = storage.fourth = storage.children = storage.next = 0;
            storage.constant = Text(source.Marker.name) == "const";
            var binding = new MlirLexicalBinding(source.Marker, storage, variable, false, scope);
            declarations.Add(binding); result.Bindings.Add(symbol, binding);
            declarationOwners.Add(symbol, source.Owner); result.Captured.Add(symbol);
        }
        result.PlanInlinedPrivateArrows(c);
        var snapshotReads = result.PlanLoopClosureSnapshots(c);
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var node = get_node(id, c);
            if (result.InUnreferencedLocalFunction(id, c) || node.kind != NodeKind.Name || node.symbol == 0 || result.IsInlinedPrivateArrowRead(id) ||
                snapshotReads.Contains(id) || omittedGuardReads.Contains(id) || result.ConstructorGuardReads.Contains(id) ||
                result.IsOmittedStackCaptureRead(id) || deadClassUse?.Invoke(id) == true ||
                branchIncoming != null && result.InDeadBranch(id, c, branchIncoming)) continue;
            int parentId = parents.at(id); var parent = parentId == 0 ? default : get_node(parentId, c);
            bool direct = parent.kind == NodeKind.Call && parent.left == id;
            bool written = parent.kind is NodeKind.Assign or NodeKind.Update && parent.left == id;
            if (result.RootFunctions.ContainsKey(node.symbol))
            {
                if (!direct) result.Captured.Add(node.symbol);
                if (written) result.WrittenFunctions.Add(node.symbol);
            }
            else if (result.Bindings.ContainsKey(node.symbol))
            {
                if (declarationOwners[node.symbol] != Function(id))
                {
                    if (!deferredClassInnerBindings.ContainsKey(node.symbol)) result.Captured.Add(node.symbol);
                }
                else
                {
                    // Reads or writes in a binding's own initializer need a
                    // runtime TDZ check, including inside a catchable path.
                    // Match the actual declaration, not a symbol's parameter
                    // or body-var alias. Ordinary initialized locals keep slots.
                    for (int current = id; parents.at(current) != 0; current = parents.at(current))
                    {
                        int ancestorId = parents.at(current);
                        if (get_node(ancestorId, c).kind == NodeKind.Function) break;
                        if (result.Declarations.TryGetValue(ancestorId, out var declaration) &&
                            !declaration.IsVar && !declaration.IsParameter && declaration.Source.left == current &&
                            declaration.Storage.symbol == node.symbol)
                        {
                            result.Captured.Add(node.symbol); break;
                        }
                    }
                }
            }
        }
        foreach (int symbol in result.RootFunctions.Keys)
        {
            var declaration = result.RootFunctions[symbol];
            if (declaration.right != 0) result.Captured.Add(symbol);
            if (declaration.fourth != 0 && Text(get_node(declaration.fourth, c).name) == "arguments receiver")
                result.Captured.Add(symbol);
            // Imported files share the emission root, but retain independent
            // source declaration scopes. Their matching names do not conflict.
            if (declarations.Any(d => d.Scope == 0 && d.Storage.symbol != symbol &&
                get_token(d.Source.token, c).file == get_token(declaration.token, c).file &&
                Text(get_symbol(d.Storage.symbol, c).name) == Text(declaration.name)))
                throw new CompilationException("Conflicting function and variable declarations have separate compiler bindings");
            if (declarations.Any(d => d.Storage.symbol == symbol && (d.Source.kind == NodeKind.Binding || d.Source.left != 0 &&
                !(get_node(d.Source.left, c).kind == NodeKind.Undefined && get_node(d.Source.left, c).constant))))
            {
                result.WrittenFunctions.Add(symbol);
                result.Captured.Add(symbol);
            }
        }
        if (typedModuleStorage)
        {
            result.PlanDirectArrows(c);
            result.PlanWeakMaps(c);
            result.PlanModuleFunctionAliases(c);
            result.PlanWeakMapKeyArguments(c);
            result.PlanOptionProperties(c);
            result.PlanProvisionalGlobalRegExpMatches(c);
            result.PlanTypedArrays(c);
            int knownMaps = result.StringMaps.Count;
            result.PlanStringArrayCallbacks(c, mapping: true);
            if (result.StringMaps.Count != knownMaps) result.PlanTypedArrays(c);
            int beforeForEachArrays = result.TypedArrayBindings.Count;
            result.PlanCapturedStringForEach(c);
            if (result.TypedArrayBindings.Count != beforeForEachArrays) result.PlanTypedArrays(c);
            result.PlanStringArrayForEach(c);
            result.ValidateOptionalStringArrayForEach(c);
            result.PlanTextDecoders(c);
            result.PlanTextEncoders(c);
            result.PlanClosedDates(c);
            result.FindLocalArrows(c);
            result.FindFixedViewArrays(c);
            result.PlanStringDefaults(c);
            result.PlainClasses.SelectClosureObjects(c, result);
            result.PlainClasses.PlanTupleMaps(c, result);
            result.PlanRecordCopies(c);
            // Close class uses before proving array storage for fields, methods and delegates.
            result.PlainClasses.Select(c, result, ownedArrayLayoutsOnly: true);
            // Returned byte readers can store their captured array as the
            // closure state. Establish that shape before array provenance so
            // the parameter's closed callers can prove its storage.
            result.PlanReturnedClosures(c, byteCapturesOnly: true);
            result.PlanTypedCallbackArrayParameters(c);
            result.PlanOwnedIntegerArrays(c, id => deadClassUse?.Invoke(id) == true ||
                result.InUnreferencedLocalFunction(id, c));
            result.PlanDirectModuleArrayFactories(c);
            result.ConfirmTupleViewBranches();
            result.PlanStringOrByteViewAliases(c);
            result.PlanRecordCopies(c, afterBranchProofs: true);
            result.ValidateTextDecoders(c);
            result.ValidateArrayCallbacks(c);
            result.ValidateClassArrayFields();
            // Object.keys becomes a typed string array only after all uses of its record are proved.
            if (result.ByteRecordKeyCalls.Count != 0) result.PlanTypedArrays(c);
            result.FinalizeLocalArrows(c);
            result.PlanTypedCollections(c);
            result.PlanPrimitiveLocals(c, nullableStringsOnly: true);
            result.PlanNullableStringLocals(c);
            result.ValidateCapturedStringForEach();
            // Return analysis needs to know which property reads call a closed getter.
            result.PlainClasses.Select(c, result, beforeRegExp: true);
            result.PlanUninitializedStringLocals(c);
            result.PlanTypedRegExp(c);
            var provisionalGetters = result.PlainClasses.ProvisionalUnusedStaticGetters;
            bool assumedUnusedGetters = false;
            if (result.RegExpConstructions.Count == 0 && provisionalGetters.Count != 0 &&
                provisionalGetters.IsSubsetOf(result.PlainClasses.UnusedStaticMembers))
            {
                // Only run this proof after class selection has established that
                // the getter is unused; a provisional use graph cannot erase a live getter.
                result.PlanTypedRegExp(c, provisionalGetters);
                assumedUnusedGetters = result.RegExpConstructions.Count != 0;
            }
            result.PlainClasses.ProposedRegexRecordStores.Clear();
            result.PlainClasses.ProposedRegexRecordReads = null;
            result.PlanRegExpSplitArrays(c);
            if (result.PlainClasses.StaticGettersNeedingReturnTypes.Any(getter =>
                !result.PlainClasses.RecordResults.ContainsKey(getter) && !result.RegExpReturns.Contains(getter)))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A static getter needs a proven return type.");
            result.PlanReturnedClosures(c);
            result.PlanMutableReturnedClosures(c);
            result.PlanStringRowLists(c);
            result.PlanErrorObjects(c);
            result.PlanIdentityCatches(c);
            result.PlanStaticBindings(c);
            if (result.StaticRecordBindings.Values.SelectMany(fields => fields).Any(field => field.Storage == RegExpStorage))
                result.PlanTypedRegExp(c);
            result.FinalizeReturnedClosures();
            int unusedStaticMembers = result.PlainClasses.UnusedStaticMembers.Count;
            classVariants?.Clear();
            result.PlainClasses.Select(c, result, variants: classVariants);
            var provedNullishOptions = result.PlainClasses.NullishOptionConditions;
            var provedNullishCoalesces = result.PlainClasses.NullishOptionCoalesces;
            var provedUnusedBodies = result.PlainClasses.UnusedInstanceBodies;
            if (classOmissions == null &&
                (provedNullishOptions.Count != 0 || provedNullishCoalesces.Count != 0 || provedUnusedBodies.Count != 0))
                return Create(c, typedModuleStorage, getterBranches, omittedGuards, classVariants,
                    new(provedNullishOptions, provedNullishCoalesces, provedUnusedBodies));
            if (classOmissions != null && (classOmissions.NullishConditions.Count != provedNullishOptions.Count ||
                classOmissions.NullishConditions.Any(option => provedNullishOptions.GetValueOrDefault(option.Key) != option.Value) ||
                classOmissions.NullishCoalesces.Count != provedNullishCoalesces.Count ||
                classOmissions.NullishCoalesces.Any(option => provedNullishCoalesces.GetValueOrDefault(option.Key) != option.Value) ||
                !classOmissions.UnusedBodies.SetEquals(provedUnusedBodies)))
                throw new MlirTypedRejectionException("Dynamic code is disabled. The class omission proof changed.");
            if (assumedUnusedGetters && !provisionalGetters.IsSubsetOf(result.PlainClasses.UnusedStaticMembers))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A regex proof needs an unused static getter.");
            bool classRegExpInputs = result.PlainClasses.PayloadRegExpInputs.Count != 0 ||
                result.PlainClasses.Reads.Values.Any(field => field.Storage == RegExpStorage);
            if (classRegExpInputs || result.PlainClasses.UnusedStaticMembers.Count > unusedStaticMembers)
            {
                // Class selection can expose regex fields after the first regex
                // pass. Re-run with the combined facts; overlapping layouts are
                // checked before the regex planner publishes anything.
                bool regexProofCompleted = result.PlanTypedRegExp(c);
                if (regexProofCompleted && result.RegExpConstructions.Count != 0)
                    result.PlanRegExpSplitArrays(c);
            }
            result.PlanOptionProperties(c, classMethods: true);
            var provedOmissions = result.FindOmittedGuards(c);
            if (omittedGuards == null && provedOmissions.Keys.Any(result.Captured.Contains))
            {
                // Recover typed closures blocked by a callback body that cannot run.
                // Keep the original call witnesses so replay cannot justify its own pruning.
                try
                {
                    return Create(c, typedModuleStorage, getterBranches, new(provedOmissions, result.optionBranches), classVariants,
                        classOmissions);
                }
                catch (MlirTypedRejectionException)
                {
                    // The original typed plan can still be usable.
                }
            }
            else if (omittedGuards != null)
            {
                if (!result.RecheckOmittedGuards(omittedGuards, provedOmissions))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. Omitted argument proofs changed.");
                foreach (var proof in provedOmissions.Values)
                {
                    result.OmittedParameters.Add(proof.Parameter);
                    result.ClosedScalarParameters.TryAdd(proof.Parameter, "i1");
                    result.OmittedOptionAliases.UnionWith(proof.Locals);
                }
            }
            foreach (var (statement, taken) in result.optionBranches)
                if (!result.KnownBranches.TryAdd(statement, taken) && result.KnownBranches[statement] != taken)
                    throw new MlirTypedRejectionException("Dynamic code is disabled. Branch proofs disagree.");
            result.FoldedShapeGuardReads.UnionWith(result.optionGuardReads);
            if (result.PlainClasses.HasClassArrayMethods ||
                result.PlainClasses.FixedFunctionFieldReferences.Keys.Any(symbol => HasStringArrayElements(result.RootFunctions[symbol], c)))
                result.PlanTypedArrays(c);
            if (result.PlainClasses.ArrayReplacementParameters.Any(parameter =>
                result.TypedArrayBindings.GetValueOrDefault(parameter.Key) != parameter.Value))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A class array replacement needs a proven parameter storage.");
            if (result.PlainClasses.ArrayLengthParameters.Any(symbol => !result.TypedArrayBindings.ContainsKey(symbol)))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A class field length needs a proven array parameter.");
            result.PlanClosedScalarReturns(c, earlyStringJoins: true);
            result.PlainClasses.SelectFunctionConstructors(c, result);
            result.PlainClasses.SelectPrototypeRecords(c, result);
            result.ResolveWeakMapKeyParameters(c);
            result.PlanTypedScheduledCalls(c);
            result.PlanScheduledCallCandidates(c);
            if (result.scheduledArrayCaptureCandidates.Count != 0)
            {
                result.PlanTypedArrays(c);
                result.PlanClosedScalarReturns(c, earlyStringJoins: true);
            }
            result.PlainClasses.FindListAttachments(c, result);
            result.PlainClasses.SelectLiteralLists(c, result);
            result.PlanTypedClosures(c);
            result.PlanTypedPromises(c);
            result.PlanUncalledPrivateArrows(c);
            result.PlanProvisionalLocalStringArrays(c);
            result.PlanCapturedLocalArrayParameters(c);
            result.PlanPrimitiveLocals(c, nullableStringsOnly: true);
            result.PlanReturnedRecordClosureCaptureCandidates(c);
            result.PlainClasses.SelectRecordArguments(c, result);
            if (result.TypedCallbackCalls.Keys.Any(call => get_node(call, c) is
                { kind: NodeKind.Call, left: not 0 } invocation &&
                result.PlainClasses.Reads.GetValueOrDefault(invocation.left) is
                    { CallbackSignatureType: not 0 } field &&
                get_type(field.CallbackSignatureType, c) is
                    { kind: TypeKind.CallbackSignature, flags: 0, element: not 0 } signature &&
                get_type(signature.element, c).kind == TypeKind.RegExp))
                result.PlanTypedRegExp(c);
            result.PlanReturnedRecordClosures(c);
            result.PlainClasses.ValidateClassRecordLists();
            result.PlainClasses.SelectNullPrototypeRecordMaps(c, result);
            result.PlainClasses.ValidateListAttachments();
            if (result.SingletonListParameters.Values.Any(plan => !result.PlainClasses.SingletonListWrites.Contains(plan.Assignment)))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A singleton list needs a proven record layout and read-only uses.");
            result.ValidateArrayGuardRecordReads(c);
            if (result.PlainClasses.DenseStringArrayFieldReads.Count != 0)
            {
                int previousMaps = result.StringMaps.Count;
                result.PlanStringArrayCallbacks(c, mapping: true);
                if (result.PlainClasses.RequiredStringFieldMaps.Any(call =>
                        result.StringMaps.GetValueOrDefault(get_node(call, c).children) is not { StringInput: true }))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A nested map needs a closed typed string callback.");
                if (result.StringMaps.Count != previousMaps) result.PlanTypedArrays(c);
            }
            result.PlanStringOrByteViewAliases(c);
            result.ValidateRecordCopies(c);
            result.ValidateGlobalRegExpMatches();
            if (result.PlainClasses.PayloadConstructorArguments.Count != 0)
                throw new MlirTypedRejectionException("Dynamic code is disabled. A shared constructor options object needs a proven read-only use.");
            if (result.PlainClasses.ConstructorRecordParameters.Any(symbol => !result.PlainClasses.LocalInstances.ContainsKey(symbol)))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A constructor argument needs a proven record layout.");
            result.PlanReturnedCallbackWrappers(c);
            if (result.pendingVisitorThrowTokens.Count != 0)
                throw new MlirTypedRejectionException("Dynamic code is disabled. An object thrown by a closure needs a proven typed capture.");
            if (result.PlainClasses.PendingMixedArrayCaptures.Count != 0)
                throw new MlirTypedRejectionException("Dynamic code is disabled. The returned object's mixed array also has a visitor capture without typed storage.");
            if (result.PlainClasses.PrimitiveRecordInputs.Any(id =>
                result.ClosedScalarParameters.GetValueOrDefault(get_node(id, c).symbol) != PrimitiveValueStorage))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A record field can receive a general value.");
            result.PlanClosedScalarParameters(c, beforeLocalArrows: true);
            try
            {
                result.FinalizeLocalArrows(c, afterRecordArguments: true);
            }
            catch (MlirTypedRejectionException) when (getterBranches == null && omittedGuards == null)
            {
                // A dead arm can prevent a captured value from getting typed storage.
                if (result.FindGetterBranches(c) is { Count: > 0 } proved)
                    return Create(c, typedModuleStorage, proved, classVariants: classVariants,
                        classOmissions: classOmissions);
                throw;
            }
            result.PlanLocalArrayParameters(c);
            result.PlainClasses.FinishRecordMapCaptures(c, result);
            result.FinalizeFixedViewArrays(c);
            result.PlainClasses.ValidatePrototypeRecordLists();
            result.PlanReplacementCallbacks(c);
            result.PlanInferredNumericLocals(c);
            result.ValidateConstructorReadIntrinsics(c);
            result.PlanStringFallbacks(c);
            result.ValidateOwnedArrayRecordFields(c);
            result.ValidateByteRecordFields(c);
            result.FinalizeRecordSortCaptures();
            result.PlanNumericArrayLocals(c);
            result.PlanClosedScalarParameters(c);
            result.PlanMixedPrimitiveParameters(c);
            result.ValidateGuardedByteSets(c);
            result.PlanByteLengthNumberArguments(c);
            result.PlanNumberStringArrayResults(c);
            result.PlanMixedArrayMethodParameters(c);
            result.PlanClosedScalarReturns(c);
            result.PlanPrimitiveLocals(c);
            result.PlanNumberStringArrayIterations(c);
            result.PlanStringArrayCallbacks(c, mapping: false);
            if (result.PlainClasses.RequiredStringFieldPredicates.Any(call => !result.StringPredicates.ContainsKey(call)))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A nested predicate needs a closed typed string callback.");
            result.PlainClasses.FinishRecordPredicateCaptures(c, result);
            result.PlanBoundedStringArrayReads(c);
            result.PlanRawStringArrays(c);
            result.PlanBoundedCharCodeReads(c);
            result.PlanDefinedStringAccumulators(c);
            result.TrimLocalArrowCaptures(c);
            result.PlanScheduledCallbackState(c);
            result.ValidateRequiredLocalRecordCalls();
            if (getterBranches != null)
            {
                foreach (var (statement, expected) in getterBranches)
                    if (result.ProveGetterBranch(statement, c) != expected)
                        throw new MlirTypedRejectionException("Dynamic code is disabled. A constant getter needs closed dispatch.");
            }
            else if (omittedGuards == null && result.Enabled && result.FindGetterBranches(c) is { Count: > 0 } proved)
                return Create(c, typedModuleStorage, proved, classVariants: classVariants,
                    classOmissions: classOmissions);
            result.PlainClasses.ValidateClassFieldConstructions(c, result);
            result.ValidateRegExpReplacementFields(c);
            if (result.MutableRegExpCaptures.Count != 0 &&
                MayExposeObjectPrototype(c, result.PlainClasses.ProvedPrototypeMethodReads))
                throw new MlirTypedRejectionException("Dynamic code is disabled. Regex capture writes need closed prototype uses.");
            // A dead getter branch can prevent the first plan from typing a list.
            result.ValidateScheduledListCallbacks(c);
            result.PlanLocalBitArrays(c);
            if (result.pendingScheduledArrayParameters.Count != 0)
                throw new MlirTypedRejectionException("Dynamic code is disabled. An array parameter needs proven scheduled callback state.");
            if (result.PendingScheduledRecordParameters.Count != 0)
                throw new MlirTypedRejectionException("Dynamic code is disabled. A record parameter needs proven scheduled callback state.");
            if (result.PlainClasses.PendingScheduledRecordLists.Count != 0)
                throw new MlirTypedRejectionException("Dynamic code is disabled. A record list capture requires a runtime lexical frame.");
        }
        if (typedModuleStorage) result.ValidateClosedConstructorProofs();
        result.PlanBitwiseIntegerLocals(c);
        result.PlanDelegateCaptures(c, declarationOwners, Function);
        foreach (int classSymbol in deferredClassInnerBindings.Values.Distinct())
            if (!result.PlainClasses.ClassDeclarations.Values.Contains(classSymbol))
                throw new MlirTypedRejectionException("Dynamic code is disabled. A class captured by its own methods needs a complete typed class proof.");
        if (!result.Enabled) return result;
        // All declaration objects are created once per entry run. Even a direct
        // call must become an ordinary lookup if its binding can be replaced.
        int any = 0;
        for (int id = c.types; id != 0; id = get_type(id, c).next)
            if (get_type(id, c).kind == TypeKind.Any) { any = id; break; }
        if (any == 0) throw new CompilationException("Missing general value type for lexical environments");
        void Add(int scope, MlirLexicalBinding binding)
        {
            if (!result.Scopes.TryGetValue(scope, out var bindings)) result.Scopes[scope] = bindings = [];
            bindings.TryAdd(binding.Storage.symbol, binding);
        }
        foreach (var declaration in declarations)
            if (result.Captured.Contains(declaration.Storage.symbol)) Add(declaration.Scope, declaration);
        // An environment is also needed when only nested parameters/locals are
        // captured and the module itself has no captured bindings.
        result.Scopes.TryAdd(0, []);
        foreach (var (symbol, fn) in result.RootFunctions)
        {
            var binding = fn; binding.kind = NodeKind.Variable; binding.type = any; binding.constant = false;
            var descriptor = new MlirLexicalBinding(fn, binding, false, false, 0);
            result.Captured.Add(symbol); result.Bindings[symbol] = descriptor;
            if (!result.Scopes.TryGetValue(0, out var root)) result.Scopes[0] = root = [];
            root[symbol] = descriptor;
        }
        result.LayoutCells();
        return result;
    }
}
