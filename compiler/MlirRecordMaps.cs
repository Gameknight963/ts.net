using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed record RecordMap(int Receiver, int FunctionId, int FunctionSymbol, int Element,
        int CellParameter, int IndexParameter, Field[] Fields, int[] CapturedSymbols,
        Dictionary<int, Field> RecordReads = null, LiteralInitializer[] Initializers = null,
        Dictionary<int, int> StringFieldMaps = null);

    internal readonly Dictionary<int, (RecordMap Map, Field[] InputLayout, Field[] OutputLayout)> RecordMaps = [];
    internal readonly HashSet<int> RequiredStringFieldMaps = [];

    void PublishRecordMap(int call, RecordMap map, Field[] inputLayout)
    {
        var outputLayout = map.RecordReads == null ? inputLayout : map.Fields;
        RecordMaps.Add(call, (map, inputLayout, outputLayout));
        ErasedFunctions.Add(map.FunctionSymbol);
        if (map.RecordReads == null) return;
        RecordLiterals[map.Element] = outputLayout;
        if (map.Initializers != null) RecordInitializers[map.Element] = map.Initializers;
        foreach (var (id, field) in map.RecordReads) Reads[id] = field;
        if (map.StringFieldMaps == null) return;
        RequiredStringFieldMaps.UnionWith(map.StringFieldMaps.Keys);
        DenseStringArrayFieldReads.UnionWith(map.StringFieldMaps.Values);
    }

    static RecordMap PlanRecordMap(int callId, Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming,
        DenseStringArrayProof density, Field[] inputLayout = null, IReadOnlySet<int> denseStringFields = null)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        bool Scalar(Node node, TypeKind kind) => node.type != 0 && get_type(node.type, c).kind == kind;
        int FunctionOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        var call = N(callId);
        var method = N(call.left);
        if (incoming[callId] != 1 || call is not
            { kind: NodeKind.Call, children: not 0, right: 0, third: 0, fourth: 0 } ||
            !Method(method, "map") || inputLayout == null && !density.IsDenseSource(method.left)) return null;
        var arrow = N(call.children);
        if (incoming[call.children] != 1 || arrow is not
            { kind: NodeKind.FunctionValue, constant: false, left: not 0, right: 0, third: 0, fourth: 0, children: 0, next: 0 } ||
            !is_text(get_token(arrow.token, c).text, "arrow function", c) || incoming[arrow.left] != 1) return null;
        var function = N(arrow.left);
        if (function is not { kind: NodeKind.Function, left: not 0, right: 0, third: 0, fourth: 0, internal_continuation: false } ||
            function.symbol != arrow.symbol || function.symbol == 0 || captures.Captured.Contains(function.symbol)) return null;
        var cell = N(function.children);
        var index = N(cell.next);
        if (function.children == 0 || !OrdinaryForwardingParameter(cell) || inputLayout == null && !Scalar(cell, TypeKind.String) ||
            cell.next != 0 && (!OrdinaryForwardingParameter(index) || !Scalar(index, TypeKind.Number) || index.next != 0))
            return null;
        if (cell.next != 0 && captures.Captured.Contains(index.symbol)) return null;
        var body = N(function.left);
        var exit = body.kind == NodeKind.Block ? N(body.children) : body;
        if (exit is not { kind: NodeKind.Return, left: not 0, next: 0 } || incoming[exit.left] != 1) return null;

        Dictionary<int, LiteralInitializer[]> initializers = inputLayout == null ? null : [];
        Dictionary<int, int> stringFieldMaps = null;
        var fields = LiteralFields(exit.left, c, leafStorage: FieldInitializerStorage,
            recordReference: (id, _) => IsCell(id) ? inputLayout : null, initializers: initializers);
        if (fields == null) return null;
        LiteralInitializer[] recordInitializers = null;
        if (inputLayout != null)
        {
            if (initializers.TryGetValue(exit.left, out var spreadInitializers))
                recordInitializers = spreadInitializers;
            else if (N(exit.left).kind == NodeKind.Object)
                recordInitializers = fields.Select(field => new LiteralInitializer(field)).ToArray();
            else return null;
            if (fields.Any(field => field.Optional || field.OwnKeyFlag != 0 || field.Alternative != null ||
                    !SameFieldLayout(inputLayout, fields) &&
                    field.Storage is not ("!tsnet.number" or "f64" or "!tsnet.optional_boolean" or
                        "i1" or "!tsnet.string" or "!tsnet.optional_string"))) return null;

            // A map callback can compute a defined double for a field whose
            // shared input/output list slot is !tsnet.number. Keep that ABI by
            // wrapping the result instead of requiring a separate list layout.
            var inputsByName = inputLayout.ToDictionary(field => field.Name);
            bool SameMapFieldShape(Field input, Field output) =>
                input.Optional == output.Optional && input.PayloadSlot == output.PayloadSlot &&
                input.SharedCell == output.SharedCell && SameField(input with { Storage = output.Storage }, output);
            bool FitsSharedLayout(Field output) => inputsByName.TryGetValue(output.Name, out var input) &&
                SameMapFieldShape(input, output) &&
                (input.Storage == output.Storage || input.Storage == "!tsnet.number" && output.Storage == "f64");
            if (fields.Length == inputLayout.Length && fields.Select(field => field.Name).Distinct().Count() == fields.Length &&
                fields.All(FitsSharedLayout))
            {
                Field SharedField(Field output) =>
                    inputsByName[output.Name].Storage == "!tsnet.number" && output.Storage == "f64"
                        ? output with { Storage = "!tsnet.number" }
                        : output;
                fields = fields.Select(SharedField).ToArray();
                if (recordInitializers != null)
                    recordInitializers = recordInitializers.Select(step => step with
                    {
                        Field = step.Field == null ? null : SharedField(step.Field),
                        SpreadFields = step.SpreadFields?.Select(SharedField).ToArray(),
                        FieldsToCopy = step.FieldsToCopy?.Select(SharedField).ToArray()
                    }).ToArray();
            }
        }

        var captured = new HashSet<int>();
        Dictionary<int, Field> recordReads = inputLayout == null ? null : [];
        var pending = new Stack<int>(inputLayout == null ? fields.Select(field => field.Initializer) : [exit.left]);
        while (pending.TryPop(out int id))
        {
            var node = N(id);
            if (incoming[id] != 1 || node.kind is NodeKind.ClassValue or NodeKind.ResolveThis) return null;
            if (node.kind == NodeKind.FunctionValue)
            {
                int invocation = Parent(id);
                if (stringFieldMaps?.ContainsKey(invocation) != true || N(invocation).children != id) return null;
                // The typed string-map planner checks this callback after the field read is published.
                continue;
            }
            if (node.kind == NodeKind.Name)
            {
                if (node.symbol == cell.symbol)
                {
                    if (recordReads != null && !AcceptRecordRead(id, recordReads)) return null;
                }
                else if (node.symbol != index.symbol && !AcceptRead(node.symbol)) return null;
            }
            if (node.left != 0) pending.Push(node.left);
            if (node.right != 0) pending.Push(node.right);
            if (node.third != 0) pending.Push(node.third);
            if (node.fourth != 0) pending.Push(node.fourth);
            for (int child = node.children; child != 0 && child != node.fourth; child = N(child).next)
                pending.Push(child);
        }
        if (!names[cell.symbol].All(ReadOnly) || cell.next != 0 && !names[index.symbol].All(ReadOnly)) return null;
        if (captures.Captured.Contains(cell.symbol))
        {
            if (stringFieldMaps == null) return null;
            var nested = stringFieldMaps.Keys.Select(call => N(N(call).children).left).ToHashSet();
            if (names[cell.symbol].Select(FunctionOwner).Any(owner => owner != arrow.left && !nested.Contains(owner)))
                return null;
        }
        return new(method.left, arrow.left, arrow.symbol, exit.left, cell.symbol, index.symbol, fields, captured.ToArray(),
            recordReads, recordInitializers, stringFieldMaps);

        string FieldInitializerStorage(int id)
        {
            if (inputLayout == null && IsCell(id)) return "!tsnet.string";
            if (denseStringFields is not { Count: > 0 }) return null;
            int receiver = MlirCapturePlan.MethodReceiver(N(id), "map", c);
            var member = N(receiver);
            if (member is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                !IsCell(member.left) || !denseStringFields.Contains(member.name)) return null;
            (stringFieldMaps ??= []).Add(id, receiver);
            return MlirCapturePlan.StringArrayStorage;
        }

        bool IsCell(int id) => N(id) is { kind: NodeKind.Name } reference && reference.symbol == cell.symbol;

        bool AcceptRecordRead(int reference, Dictionary<int, Field> reads)
        {
            int id = Parent(reference);
            var use = N(id);
            if (use.kind == NodeKind.Spread && use.left == reference && Parent(id) == exit.left) return true;
            if (use.left != reference || incoming[id] != 1 || !ReadOnlyUse(id, c, captures.Parents)) return false;
            int name = RecordReadName(use, c);
            var field = inputLayout.FirstOrDefault(field => field.Name == name);
            return field != null && !captures.PlainClasses.Reads.ContainsKey(id) &&
                (field.Storage != MlirCapturePlan.StringArrayStorage || stringFieldMaps?.ContainsValue(id) == true) &&
                reads.TryAdd(id, field);
        }

        bool ReadOnly(int read) => ReadOnlyUse(read, c, captures.Parents, stopAtOuterProperty: true);

        bool Method(Node member, string name) => member is
            { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            is_text(member.name, name, c);

        bool AcceptRead(int symbol)
        {
            if (!captures.Captured.Contains(symbol)) return true;
            if (declarations[symbol].Count() != 1 || !names[symbol].All(ReadOnly)) return false;
            var (id, definition) = declarations[symbol].Single();
            int owner = FunctionOwner(callId);
            if (definition.Scope == 0) return true; // Normal module initialization checks still apply.
            if (owner == 0 || FunctionOwner(id) != owner || definition.IsVar ||
                get_type(definition.Storage.type, c).kind is not (TypeKind.Number or TypeKind.Boolean or TypeKind.String))
                return false;
            if (definition.IsParameter ? !OrdinaryForwardingParameter(definition.Source) || N(owner).fourth == id :
                definition.Source is not { kind: NodeKind.Variable, constant: true, left: not 0 } ||
                !captures.BindingPrecedes(id, callId, incoming, c)) return false;
            captured.Add(symbol);
            return true;
        }
    }

    internal void FinishRecordMapCaptures(Compiler c, MlirCapturePlan captures)
    {
        if (RecordMaps.Count == 0) return;
        // The only nested references approved by the string-map planner use its
        // already evaluated array, so the erased outer callback needs no cell.
        foreach (var plan in RecordMaps.Values)
            if (plan.Map.StringFieldMaps != null) captures.Captured.Remove(plan.Map.CellParameter);
        var borrowers = RecordMaps.Values.SelectMany(plan =>
            plan.Map.CapturedSymbols.Select(symbol => (Symbol: symbol, Function: plan.Map.FunctionId)))
            .ToLookup(entry => entry.Symbol, entry => entry.Function);
        var remaining = borrowers.Select(group => group.Key).ToHashSet();
        int Owner(int id)
        {
            while (id != 0 && get_node(id, c).kind != NodeKind.Function) id = captures.Parents.at(id);
            return id;
        }
        var owners = captures.Declarations.Where(entry => remaining.Contains(entry.Value.Storage.symbol))
            .ToDictionary(entry => entry.Value.Storage.symbol, entry => Owner(entry.Key));
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var read = get_node(id, c);
            if (read.kind != NodeKind.Name || !remaining.Contains(read.symbol)) continue;
            int owner = Owner(id);
            if (owner != owners[read.symbol] && !borrowers[read.symbol].Contains(owner)) remaining.Remove(read.symbol);
        }
        captures.Captured.ExceptWith(remaining);
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value EmitRecordMap(MlirPlainClasses.RecordMap map, MlirPlainClasses.Field[] inputLayout,
            MlirPlainClasses.Field[] outputLayout)
        {
            var source = Expression(map.Receiver);
            bool recordInput = map.RecordReads != null;
            string elementType = owner.PlainClassType(recordInput ? inputLayout : outputLayout);
            string type = owner.PlainClassType(outputLayout, list: true);
            string inputType = recordInput ? owner.PlainClassType(inputLayout, list: true) : StringArrayStorage;
            if (source.Type != inputType)
                throw RejectTyped(N(map.Receiver), "Mapping records requires a typed source with the planned layout");
            if (recordInput) RequireRecordListReceiver(map.Receiver, source, () => Text("map"));
            var list = Instruction($"\"tsnet.clr_list_new\"() : () -> {type}", type);
            var length = recordInput ? ClrListSize(source) : Call("__tsnet_string_array_iteration_length", "i32", source);
            string check = Label(), body = Label(), done = Label();
            var index = new Value("%v" + nextValue++, "i32");
            var zero = Integer(0);
            Jump($"{check}({zero.Name} : i32)");
            Mark($"{check}({index.Name}: i32)");
            var more = Instruction($"arith.cmpi ult, {index.Name}, {length.Name} : i32", "i1");
            Line($"cf.cond_br {more.Name}, ^{body}, ^{done}");
            Mark(body);
            var item = recordInput
                ? Instruction($"\"tsnet.clr_list_read\"({source.Name}, {index.Name}) : ({source.Type}, i32) -> {elementType}", elementType)
                : Unpack(Call("__tsnet_read_string_array_iteration", "!tsnet.optional_string", source, index)) with { Defined = null };
            packedValues.Add(map.CellParameter, item);
            if (map.IndexParameter != 0) packedValues.Add(map.IndexParameter, FromInt32(index, false));
            try { AppendClrList(list, Expression(map.Element)); }
            finally
            {
                packedValues.Remove(map.CellParameter);
                if (map.IndexParameter != 0) packedValues.Remove(map.IndexParameter);
            }
            var one = Integer(1);
            var next = Instruction($"arith.addi {index.Name}, {one.Name} : i32", "i32");
            Jump($"{check}({next.Name} : i32)");
            Mark(done);
            return list;
        }
    }
}
