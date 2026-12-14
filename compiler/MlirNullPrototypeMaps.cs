using static Tsnet.Compiler.CompilerFunctions;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly Dictionary<int, Field[]> RecordMapReads = [];
    internal readonly Dictionary<int, Field[]> RecordMapMembershipTests = [];
    internal readonly HashSet<int> RecordMapTruthReads = [];

    internal void SelectNullPrototypeRecordMaps(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        int[] incoming = null;
        var candidates = captures.Declarations.Select(pair =>
            (Declaration: pair.Key, Binding: pair.Value,
                Id: pair.Value.Storage.symbol, Attachment: ListAttachments.GetValueOrDefault(pair.Value.Storage.symbol)))
            .Where(candidate => candidate.Attachment == null || Lists.ContainsKey(candidate.Binding.Storage.symbol))
            .Concat(ClassListAttachments.Select(pair =>
                (Declaration: 0, Binding: (MlirLexicalBinding)null, Id: pair.Key, Attachment: pair.Value)))
            .Select(candidate =>
            {
                int initializer = candidate.Attachment == null ? candidate.Binding.Source.left : N(candidate.Attachment.Assignment).right;
                return (candidate.Declaration, candidate.Binding, candidate.Id, candidate.Attachment, Initializer: initializer,
                    Creation: NullPrototypeRecordMapCall(initializer, c, ref incoming));
            })
            .Where(candidate => candidate.Creation != 0).ToArray();
        if (candidates.Length == 0) return;

        var creations = candidates.Select(candidate => candidate.Creation).ToHashSet();
        var ids = Enumerable.Range(1, c.node_store.count());
        if (ids.Any(ExposesObject)) return;
        var attachmentReferences = ListAttachments.Where(entry => Lists.ContainsKey(entry.Key)).Select(entry => entry.Value)
            .Concat(ClassListAttachments.Values)
            .SelectMany(attachment => attachment.Reads).ToHashSet();
        int[] prototypeReceivers = null;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var declarationCounts = captures.Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var moduleDeclarations = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();
        ILookup<int, (int Call, RootCallSites Group, int Index)> callArguments = null;

        foreach (var (declaration, binding, symbol, attachment, initializer, _) in candidates)
        {
            bool classAttachment = binding == null;
            bool module = binding?.Scope == 0;
            if (!classAttachment &&
                (binding is not { IsVar: false, IsParameter: false, Source: { kind: NodeKind.Variable, constant: true } } ||
                 declarationCounts[symbol].Count() != 1 || TupleMaps.ContainsKey(symbol) ||
                 (module ? !moduleDeclarations.Contains(declaration) : captures.Captured.Contains(symbol)))) continue;

            var entries = new Dictionary<int, Field[]>();
            var writes = new List<int>();
            var reads = new List<int>();
            var membership = new List<int>();
            var truthReads = new List<int>();
            var parameters = new HashSet<int>();
            var requiredArguments = new HashSet<int>();
            var validated = new HashSet<int>();
            IEnumerable<int> receivers = attachment == null ? names[symbol] : attachment.Reads;
            var pending = new Queue<int>(receivers);
            bool valid = true;
            while (pending.TryDequeue(out int reference))
                if (validated.Add(reference) && !MapUse(reference))
                {
                    valid = false;
                    break;
                }
            if (!valid || entries.Count == 0 || !validated.IsSupersetOf(requiredArguments)) continue;
            if (attachment != null && (prototypeReceivers ??= ListPrototypeReceivers(c).ToArray()).Any(
                receiver => receiver == 0 || !attachmentReferences.Contains(receiver) && !validated.Contains(receiver))) continue;
            var layout = entries.Values.First();
            if (!entries.Values.All(fields => SameFieldLayout(layout, fields))) continue;

            var fieldsByName = layout.ToDictionary(field => field.Name);
            var fieldReads = new Dictionary<int, Field>();
            var lookupBindings = new HashSet<int>();
            var entryValues = new HashSet<int>();
            var requiredEntryArguments = new HashSet<int>();
            var entryArguments = new Dictionary<int, Field[]>();
            var pendingEntries = new Queue<int>(reads);
            while (pendingEntries.TryDequeue(out int entry))
                if (entryValues.Add(entry) && !UseEntry(entry))
                {
                    valid = false;
                    break;
                }
            if (!valid || !requiredEntryArguments.All(CheckEntryArgument)) continue;

            var mapLayout = new TupleMapLayout(layout, Ordered: false);
            TupleMapCreations.Add(initializer, mapLayout);
            if (attachment != null)
            {
                if (SparseRecordLists.Contains(symbol) || CompletionListBindings.Contains(symbol) ||
                    FixedRecordArrays.ContainsKey(attachment.Literal) || !ListLiterals.TryGetValue(attachment.Literal, out var elements))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. An attached dictionary needs a resizable typed list.");
                var field = new Field(N(attachment.Member).name, 0, "!tsnet.clr_record_map", RowLayout: layout);
                ListAttachmentFields.Add(symbol, field);
                ListAttachmentElements.Add(symbol, elements);
                AttachedListCreations.Add(classAttachment ? -symbol : binding.Source.left, symbol);
                ListAttachmentWrites.Add(attachment.Assignment, field);
                foreach (int id in attachment.Reads) ListAttachmentReads.Add(id, field);
            }
            else
                TupleMaps.Add(symbol, mapLayout);
            foreach (int parameter in parameters) TupleMaps.Add(parameter, mapLayout);
            if (module)
            {
                ModuleTupleMaps.Add(symbol);
                captures.Captured.Remove(symbol);
            }
            foreach (var (id, fields) in entries) RecordLiterals.Add(id, fields);
            foreach (var (id, fields) in entryArguments) RecordLiterals.Add(id, fields);
            foreach (int local in lookupBindings) LocalInstances.Add(local, layout);
            foreach (var (id, field) in fieldReads) Reads.Add(id, field);
            NullableRecordBindings.UnionWith(lookupBindings);
            RecursiveRecordReads.UnionWith(reads);
            foreach (int id in reads) RecordMapReads.Add(id, layout);
            foreach (int id in membership) RecordMapMembershipTests.Add(id, layout);
            RecordMapTruthReads.UnionWith(truthReads);
            TupleMapWrites.UnionWith(writes);

            bool MapUse(int reference)
            {
                if (incoming[reference] != 1 || attachment == null && !parameters.Contains(N(reference).symbol) &&
                    !Precedes(declaration, reference, module)) return false;
                if (IsTruthRead(reference, c, captures.Parents, incoming))
                {
                    truthReads.Add(reference);
                    return true;
                }
                int accessId = Parent(reference);
                var access = N(accessId);
                if (HasOwnCall(accessId) && access.children == reference && StringKey(N(reference).next))
                {
                    membership.Add(accessId);
                    return true;
                }
                if (access.kind == NodeKind.Call && access.left != reference)
                    return ForwardMap(accessId, reference);
                if (incoming[accessId] != 1 || access.left != reference ||
                    RecordReadName(access, c) == 0 &&
                    !(access is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
                        StringKey(access.right))) return false;
                int parent = Parent(accessId);
                var use = N(parent);
                if (use.kind != NodeKind.Assign || use.left != accessId)
                {
                    reads.Add(accessId);
                    return true;
                }
                if (incoming[parent] != 1 || N(Parent(parent)) is not { kind: NodeKind.Expression } statement ||
                    statement.left != parent || !MlirCapturePlan.PlainAssignment(use, c) ||
                    incoming[use.right] != 1 || RecordLiterals.ContainsKey(use.right) ||
                    EntryFields(use.right) is not {} fields) return false;
                entries.Add(use.right, fields);
                writes.Add(parent);
                return true;
            }

            bool ForwardMap(int call, int reference)
            {
                if (!ForwardedParameter(call, reference, out int target, out var arguments)) return false;
                requiredArguments.UnionWith(arguments);
                if (parameters.Add(target))
                    foreach (int use in names[target]) pending.Enqueue(use);
                return true;
            }

            bool ForwardedParameter(int call, int reference, out int target, out IEnumerable<int> arguments)
            {
                target = 0;
                arguments = null;
                callArguments ??= MapCallArguments(FindRootCallSites(c, captures, names,
                        ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol), incoming)
                    .Concat(ClosedClassCallSites(c, captures, names, incoming))).ToLookup(site => site.Call);
                if (callArguments[call].Count() != 1) return false;
                var (_, group, index) = callArguments[call].Single();
                int position = Array.IndexOf(group.Arguments[index], reference);
                if (position < 0) return false;
                int parameter = CallbackNodes(c, group.Function.children).ElementAt(position);
                var formal = N(parameter);
                target = formal.symbol;
                if (target == 0 || formal.constant || !OrdinaryForwardingParameter(formal) || formal.type == 0 ||
                    get_type(formal.type, c).kind is not (TypeKind.Shape or TypeKind.Any) ||
                    !captures.Declarations.TryGetValue(parameter, out var lexical) || !lexical.IsParameter ||
                    declarationCounts[target].Count() != 1 || captures.Captured.Contains(target) ||
                    captures.EmptyOptionParameters.Contains(target) || captures.OmittedParameters.Contains(target) ||
                    captures.ProjectedCallbackArguments.Contains(target) || captures.TypedArrayBindings.ContainsKey(target) ||
                    captures.TypedCallbackBindings.ContainsKey(target) || captures.ClosedScalarParameters.ContainsKey(target) ||
                    TupleMaps.ContainsKey(target) || LocalInstances.ContainsKey(target) || Lists.ContainsKey(target) ||
                    OptionalRecordParameters.Contains(target) || DefaultRecordParameters.Contains(target)) return false;
                arguments = group.Arguments.Select(actuals => actuals[position]);
                return true;
            }

            bool CheckEntryArgument(int id)
            {
                if (entryValues.Contains(id)) return true;
                if (id == 0 || incoming[id] != 1 || N(id).kind != NodeKind.Object) return false;
                if (RecordLiterals.TryGetValue(id, out var published)) return SameFieldLayout(layout, published);
                if (EntryFields(id) is not {} fields || !SameFieldLayout(layout, fields)) return false;
                return entryArguments.TryAdd(id, fields);
            }

            bool UseEntry(int id)
            {
                if (incoming[id] != 1) return false;
                if (IsTruthRead(id, c, captures.Parents, incoming)) return true;
                int member = Parent(id);
                var read = N(member);
                if (read is { kind: NodeKind.Variable, constant: true, symbol: not 0 } local && local.left == id)
                {
                    if (!captures.Declarations.TryGetValue(member, out var declared) || declared.IsVar ||
                        declared.IsParameter || captures.Captured.Contains(local.symbol) ||
                        declarationCounts[local.symbol].Count() != 1 || LocalInstances.ContainsKey(local.symbol) ||
                        Instances.ContainsKey(local.symbol) || TupleMaps.ContainsKey(local.symbol) ||
                        !names[local.symbol].All(reference => Precedes(member, reference, declared.Scope == 0)) ||
                        !lookupBindings.Add(local.symbol)) return false;
                    foreach (int reference in names[local.symbol]) pendingEntries.Enqueue(reference);
                    return true;
                }
                if (read.kind == NodeKind.Call && read.left != id)
                {
                    if (!ForwardedParameter(member, id, out int parameter, out var arguments) ||
                        parameters.Contains(parameter)) return false;
                    requiredEntryArguments.UnionWith(arguments);
                    if (lookupBindings.Add(parameter))
                        foreach (int reference in names[parameter]) pendingEntries.Enqueue(reference);
                    return true;
                }
                if (read.left != id || incoming[member] != 1 || Reads.ContainsKey(member) ||
                    !fieldsByName.TryGetValue(RecordReadName(read, c), out var field) ||
                    !ReadOnlyUse(member, c, captures.Parents, stopAtOuterProperty: true)) return false;
                return fieldReads.TryAdd(member, field);
            }
        }

        Field[] EntryFields(int id) => LiteralFields(id, c, leafStorage: StringFieldStorage)?.Select(field =>
            field.Storage == "!tsnet.string" ? field with { Storage = "!tsnet.optional_string" } : field).ToArray();

        bool Precedes(int declaration, int use, bool module) => module
            ? captures.ModuleBindingPrecedes(declaration, use, incoming, c)
            : captures.BindingPrecedes(declaration, use, incoming, c);

        bool StringKey(int id) => incoming[id] == 1 &&
            (LiteralKey(N(id), c) != 0 || N(id).type != 0 && get_type(N(id).type, c).kind == TypeKind.String);

        string StringFieldStorage(int id) => OptionalStringValue(id)
            ? "!tsnet.optional_string" : null;

        bool OptionalStringValue(int id, int budget = 16)
        {
            if (id == 0 || budget == 0) return false;
            var value = N(id);
            if (value.kind == NodeKind.Conditional)
                return incoming[value.right] == 1 && incoming[value.third] == 1 &&
                    OptionalStringValue(value.right, budget - 1) && OptionalStringValue(value.third, budget - 1);
            return MlirCapturePlan.IsExplicitUndefined(id, c) ||
                value.type != 0 && get_type(value.type, c).kind == TypeKind.String;
        }

        bool HasOwnCall(int id)
        {
            var call = N(id);
            if (call is not { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0, children: not 0 } ||
                N(call.left) is not { kind: NodeKind.Property, constant: true, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } property ||
                !is_text(property.name, "hasOwn", c) || !IsObjectNamespace(N(property.left))) return false;
            int key = N(call.children).next;
            return key != 0 && N(key).next == 0 &&
                incoming[id] == 1 && incoming[call.left] == 1 && incoming[property.left] == 1;
        }

        bool ExposesObject(int id)
        {
            var node = N(id);
            if (node.kind is not (NodeKind.Name or NodeKind.BuiltinNamespace)) return false;
            int text = node.kind == NodeKind.Name ? node.name : get_token(node.token, c).text;
            if (is_text(text, "eval", c) || is_text(text, "globalThis", c) || is_text(text, "global", c) ||
                is_text(text, "window", c) || is_text(text, "self", c) || is_text(text, "Function", c)) return true;
            if (!IsObjectNamespace(node)) return false;
            int member = Parent(id);
            int call = Parent(member);
            return N(member).left != id || N(call).left != member ||
                !creations.Contains(call) && !HasOwnCall(call);
        }

        bool IsObjectNamespace(Node node) =>
            node.kind == NodeKind.BuiltinNamespace && is_text(get_token(node.token, c).text, "Object", c) ||
            node is { kind: NodeKind.Name, symbol: 0 } && is_text(node.name, "Object", c);
    }
}
