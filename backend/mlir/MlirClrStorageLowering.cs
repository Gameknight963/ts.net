using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    // Inspect all uses before selecting storage. The IL writer then sees the
    // concrete types, including at the points where an array returns a record.
    sealed class ClrStorageLowering(Function function, IReadOnlyDictionary<string, Function> functions,
        IReadOnlyDictionary<string, MlirExternalBinding> bindings)
    {
        sealed record Intrinsic(MlirExternalBinding Binding, Storage Output, Storage[] Inputs);
        static readonly Intrinsic NewRecord = Runtime("MlirObjectFields", Kind.Value,
            Kind.Int32, Kind.String, Kind.String, Kind.String, Kind.String);
        static readonly Intrinsic Initialize = Runtime("MlirInitializeObjectField", Kind.Void,
            Kind.Value, Kind.Int32, Kind.String, Kind.Value);
        static readonly Intrinsic BoxNumber = Runtime("MlirBoxNumber", Kind.Value, Kind.Double);
        static readonly Intrinsic BoxNullable = Runtime("BoxNumber", Kind.Value, Kind.Number);
        static readonly Intrinsic NewArray = Runtime("MlirArray", Kind.Value);
        static readonly Intrinsic Append = Runtime("ArrayAppend", Kind.Void, Kind.Value, Kind.Value);
        static readonly Intrinsic Index = Runtime("IndexGetNumberKey", Kind.Value, Kind.Value, Kind.Number);
        static readonly Intrinsic PropertyNumber = Runtime("GetNumber", Kind.Number, Kind.Value, Kind.String);
        static readonly Intrinsic Undefined = new(UndefinedBinding, new(Kind.Value), []);
        static readonly string Callee = Hex("callee"), Value = Hex("value");
        static readonly string Predicate = Hex("predicate");
        static readonly MlirType Double = new() { Kind = "f64" };
        static readonly MlirType Number = new() { Kind = "number" };
        static readonly MlirType Boolean = new() { Kind = "integer", Width = 1, Signedness = "signless" };
        static readonly MlirType Int32 = new() { Kind = "integer", Width = 32, Signedness = "signless" };
        static readonly MlirType ArrayIndex = new() { Kind = "index", Width = 64 };

        readonly record struct Site(MlirBlock Block, int Position, MlirOperation Op);
        readonly record struct Use(Site Site, int Operand);
        readonly record struct Write(MlirOperation Op, MlirOperation Box, int Value, MlirType Type);
        readonly record struct Read(MlirOperation Op, string Name, MlirType Type);
        readonly record struct IndexValue(int Id, int? Constant, int? FloatingBound = null);
        readonly record struct Bound(int Value, MlirOperation Comparison, HashSet<int> WithoutCheck);
        sealed record Record(MlirOperation Allocation, RecordLayout Layout, MlirType Type, string[] Names,
            Write?[] Writes, List<Read> Reads, MlirOperation? Append);

        readonly Dictionary<int, MlirOperation> definitions = [];
        readonly Dictionary<int, List<Use>> uses = [];
        readonly Dictionary<int, Record> records = [];
        readonly Dictionary<int, (MlirBlock Block, int Position)> blockArguments = [];
        readonly Dictionary<(int Id, bool Floating), Bound?> countedIndices = [];
        readonly Dictionary<int, List<(int Source, MlirSuccessor Edge)>> predecessors = [];
        readonly Dictionary<int, MlirBlock> topLevelBlocks = [];
        readonly Dictionary<MlirOperation, MlirOperation[]> replacements = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<int, int> aliases = [];
        readonly Dictionary<int, MlirValue> integerCounters = [];
        readonly Dictionary<int, List<MlirOperation>> blockPrefixes = [];
        readonly Dictionary<(int Block, int Position, int Value), int> integerEdges = [];
        int nextId;

        static Intrinsic Runtime(string method, Kind output, params Kind[] inputs) =>
            new(new("Tsnet.Runtime", "", "Js", method), new(output), inputs.Select(kind => new Storage(kind)).ToArray());
        static string Hex(string text) => Convert.ToHexString(Utf8.GetBytes(text));
        bool Binds(MlirOperation op, Intrinsic expected) =>
            op is { Name: "func.call", Attributes.Length: 1 } &&
            op.Attributes[0] is { NameHex: var name, Value: { Kind: "symbol", Hex: var callee } } &&
            string.Equals(name, Callee, StringComparison.OrdinalIgnoreCase) &&
            functions.TryGetValue(Text(callee), out var target) && target.Source.Blocks.IsEmpty &&
            bindings.TryGetValue(target.Name, out var binding) && binding == expected.Binding &&
            target.Output == expected.Output && target.Inputs.AsSpan().SequenceEqual(expected.Inputs);

        internal MlirFunction Lower(bool noDynamic)
        {
            var allocations = new List<Site>();
            var lists = new List<Site>();
            foreach (var block in function.Source.Blocks)
                for (int i = 0; i < block.Operations.Length; i++)
                {
                    var op = block.Operations[i];
                    if (op is not { Name: "func.call", Results.Length: 1 }) continue;
                    if (Binds(op, NewRecord)) allocations.Add(new(block, i, op));
                    else if (Binds(op, NewArray)) lists.Add(new(block, i, op));
                }
            if (allocations.Count == 0 && !noDynamic) return function.Source;
            Collect(function.Source.Blocks);
            if (noDynamic)
            {
                // A typed consumer may already encode absence as a false
                // presence flag. The singleton read then has no users.
                foreach (var (id, op) in definitions)
                    if (!uses.ContainsKey(id) && op.Operands.IsEmpty && op.Results.Length == 1 && Binds(op, Undefined))
                        replacements.Add(op, []);
            }
            if (allocations.Count != 0)
            {
                if (lists.Count != 0) CollectControlFlow();
                foreach (var allocation in allocations)
                    if (AnalyzeRecord(allocation) is { } record) records.Add(allocation.Op.Results[0].Id, record);
                foreach (var record in records.Values)
                    if (record.Append == null) LowerRecord(record);
                foreach (var site in lists) LowerArray(site);
            }
            return replacements.Count == 0 ? function.Source : function.Source with { Blocks = Rewrite(function.Source.Blocks) };
        }

        void Collect(IEnumerable<MlirBlock> blocks)
        {
            foreach (var block in blocks)
            {
                foreach (var argument in block.Arguments) nextId = Math.Max(nextId, checked(argument.Id + 1));
                for (int i = 0; i < block.Operations.Length; i++)
                {
                    var op = block.Operations[i];
                    var site = new Site(block, i, op);
                    foreach (var result in op.Results)
                    {
                        definitions.Add(result.Id, op);
                        nextId = Math.Max(nextId, checked(result.Id + 1));
                    }
                    for (int operand = 0; operand < op.Operands.Length; operand++) AddUse(op.Operands[operand], new(site, operand));
                    foreach (var successor in op.Successors)
                        foreach (int id in successor.Arguments) AddUse(id, new(site, -1));
                    foreach (var region in op.Regions) Collect(region.Blocks);
                }
            }
        }
        void AddUse(int id, Use use)
        {
            if (!uses.TryGetValue(id, out var list)) uses.Add(id, list = []);
            list.Add(use);
        }
        void CollectControlFlow()
        {
            foreach (var block in function.Source.Blocks)
            {
                topLevelBlocks.Add(block.Id, block);
                for (int i = 0; i < block.Arguments.Length; i++)
                    blockArguments.Add(block.Arguments[i].Id, (block, i));
                foreach (var edge in block.Operations[^1].Successors)
                {
                    if (!predecessors.TryGetValue(edge.Block, out var incoming))
                        predecessors.Add(edge.Block, incoming = []);
                    incoming.Add((block.Id, edge));
                }
            }
        }
        ImmutableArray<MlirBlock> Rewrite(ImmutableArray<MlirBlock> blocks) =>
            blocks.Select(block => block with {
                Arguments = integerCounters.Count == 0 ? block.Arguments :
                    block.Arguments.Select(argument => integerCounters.GetValueOrDefault(argument.Id, argument)).ToImmutableArray(),
                Operations = (blockPrefixes.GetValueOrDefault(block.Id) ?? [])
                    .Concat(block.Operations.SelectMany(op => replacements.TryGetValue(op, out var lowered) ? lowered : [op]))
                    .Select(RewriteOperation).ToImmutableArray()
            }).ToImmutableArray();
        MlirOperation RewriteOperation(MlirOperation op)
        {
            var edges = op.Successors.IsEmpty ? op.Successors : op.Successors.Select(edge => edge with {
                Arguments = integerEdges.Count == 0 ? ReplaceAliases(edge.Arguments) :
                    edge.Arguments.Select((id, position) =>
                        integerEdges.GetValueOrDefault((edge.Block, position, id), aliases.GetValueOrDefault(id, id))).ToImmutableArray()
            }).ToImmutableArray();
            var operands = ReplaceAliases(op.Operands);
            if (integerEdges.Count != 0 && op.Name is "cf.br" or "cf.cond_br")
            {
                var arguments = edges.SelectMany(edge => edge.Arguments);
                operands = op.Name == "cf.br" ? [.. arguments] : [operands[0], .. arguments];
            }
            return op with {
                Operands = operands, Successors = edges,
                Regions = op.Regions.IsEmpty ? op.Regions : op.Regions.Select(region => region with {
                    Blocks = Rewrite(region.Blocks)
                }).ToImmutableArray()
            };
        }
        ImmutableArray<int> ReplaceAliases(ImmutableArray<int> ids) =>
            aliases.Count != 0 && ids.Any(aliases.ContainsKey)
                ? ids.Select(id => aliases.GetValueOrDefault(id, id)).ToImmutableArray() : ids;

        MlirAttribute? Constant(int id, string operation) =>
            definitions.TryGetValue(id, out var definition) && definition.Name == operation
                ? definition.Attributes.FirstOrDefault(attribute =>
                    string.Equals(attribute.NameHex, Value, StringComparison.OrdinalIgnoreCase))?.Value : null;
        string? Name(int id) => Constant(id, "tsnet.string_constant") is { Kind: "string", Hex: { } hex }
            ? ObjectStorageEmitter.DecodeFieldName(Convert.FromHexString(hex)) : null;
        bool PresentPack(int id, out int payload)
        {
            payload = 0;
            if (!definitions.TryGetValue(id, out var pack) || pack is not { Name: "tsnet.number_pack", Operands.Length: 2 } ||
                Constant(pack.Operands[1], "arith.constant") is not { Kind: "integer", Width: 1 } flag ||
                Bits(flag) != 1) return false;
            payload = pack.Operands[0];
            return true;
        }
        static bool Follows(Use use, Site definition, int operand) =>
            ReferenceEquals(use.Site.Block, definition.Block) && use.Site.Position > definition.Position && use.Operand == operand;

        bool IsInt(int id, out int value)
        {
            value = 0;
            if (Constant(id, "arith.constant") is not { Kind: "integer", Width: 32 } literal) return false;
            value = unchecked((int)Bits(literal));
            return true;
        }

        double? FloatConstant(int id) => Constant(id, "arith.constant") is { Kind: "float" } literal
            ? BitConverter.UInt64BitsToDouble(Bits(literal)) : null;

        bool TryIndex(Use use, int length, Dictionary<int, int> knownLengths, out IndexValue result)
        {
            result = default;
            if (!PresentPack(use.Site.Op.Operands[1], out int key)) return false;
            if (FloatConstant(key) is double index)
            {
                if (!(index >= 0 && index < length) || index != Math.Truncate(index)) return false;
                result = new(0, (int)index);
                return true;
            }
            bool floating = !definitions.TryGetValue(key, out var convert) ||
                convert is not { Name: "arith.sitofp", Operands.Length: 1 };
            int id = floating ? key : convert!.Operands[0];
            if (!countedIndices.TryGetValue((id, floating), out var proof))
            {
                proof = CountedIndex(id, floating);
                countedIndices.Add((id, floating), proof);
            }
            if (proof == null || proof.Value.WithoutCheck.Contains(use.Site.Block.Id) ||
                Limit(proof.Value.Value, floating, knownLengths) is not int limit || limit > length) return false;
            result = new(id, null, floating ? limit : null);
            return true;
        }

        int? Limit(int id, bool floating, Dictionary<int, int> knownLengths)
        {
            if (!floating) return IsInt(id, out int integer) && integer >= 0 ? integer : null;
            if (FloatConstant(id) is double number)
                return number >= 0 && number <= int.MaxValue && Math.Truncate(number) == number ? (int)number : null;
            if (!definitions.TryGetValue(id, out var select) ||
                select is not { Name: "arith.select", Operands.Length: 3 } ||
                !definitions.TryGetValue(select.Operands[0], out var defined) ||
                defined is not { Name: "tsnet.number_defined", Operands.Length: 1 } ||
                !definitions.TryGetValue(select.Operands[1], out var payload) ||
                payload is not { Name: "tsnet.number_payload", Operands.Length: 1 } ||
                defined.Operands[0] != payload.Operands[0]) return null;
            return knownLengths.TryGetValue(payload.Operands[0], out int length) ? length : null;
        }

        Bound? CountedIndex(int id, bool floating)
        {
            if (!blockArguments.TryGetValue(id, out var parameter) ||
                ReferenceEquals(parameter.Block, function.Source.Blocks[0])) return null;
            var (header, position) = parameter;
            if (Type(header.Arguments[position].Type).Kind != (floating ? Kind.Double : Kind.Int32)) return null;
            var branch = header.Operations[^1];
            ulong lessThan = floating ? 4u : 2u; // arith.cmpf olt or arith.cmpi slt
            if (branch is not { Name: "cf.cond_br", Operands.Length: 1, Successors.Length: 2 } ||
                !definitions.TryGetValue(branch.Operands[0], out var comparison) ||
                comparison.Name != (floating ? "arith.cmpf" : "arith.cmpi") || comparison.Operands.Length != 2 ||
                comparison.Attributes.FirstOrDefault(a => string.Equals(a.NameHex, Predicate, StringComparison.OrdinalIgnoreCase))
                    ?.Value is not { Kind: "integer" } predicate || Bits(predicate) != lessThan ||
                comparison.Operands[0] != id || !predecessors.TryGetValue(header.Id, out var incoming)) return null;

            // Start at the header so a later trip through its false edge cannot
            // borrow the bounds check from an earlier iteration.
            var uncheckedBlocks = new HashSet<int> { header.Id };
            var queue = new Queue<int>();
            queue.Enqueue(branch.Successors[1].Block);
            while (queue.TryDequeue(out int next))
            {
                if (!uncheckedBlocks.Add(next)) continue;
                foreach (var edge in topLevelBlocks[next].Operations[^1].Successors) queue.Enqueue(edge.Block);
            }

            bool hasInitialValue = false;
            foreach (var (source, edge) in incoming)
            {
                int value = edge.Arguments[position];
                if (IsValue(value, 0))
                {
                    hasInitialValue = true;
                    continue;
                }
                if (!definitions.TryGetValue(value, out var step) ||
                    step.Name != (floating ? "arith.addf" : "arith.addi") || step.Operands.Length != 2 ||
                    step.Operands[0] != id || !IsValue(step.Operands[1], 1) ||
                    uncheckedBlocks.Contains(source)) return null;
            }
            return hasInitialValue ? new(comparison.Operands[1], comparison, uncheckedBlocks) : null;

            bool IsValue(int value, int expected) => floating ? FloatConstant(value) == expected :
                IsInt(value, out int actual) && actual == expected;
        }

        bool TryIntegerCounter(int id, int limit, out int integer)
        {
            if (integerCounters.TryGetValue(id, out var existing))
            {
                integer = existing.Id;
                return true;
            }
            integer = 0;
            var (header, position) = blockArguments[id];
            var incoming = predecessors[header.Id];
            // Positive-zero sequences up to the bound are exact in both types.
            // Keep negative zero for any other uses of the original index.
            if (incoming.Any(edge => FloatConstant(edge.Edge.Arguments[position]) is double initial &&
                BitConverter.DoubleToUInt64Bits(initial) != 0)) return false;

            var argument = header.Arguments[position];
            var comparison = countedIndices[(id, true)]!.Value.Comparison;
            var newArgument = Temporary(Int32);
            integer = newArgument.Id;
            integerCounters.Add(id, newArgument);
            Prefix(header.Id).Add(Op(comparison, "arith.sitofp", [integer], [argument]));

            var bound = Temporary(Int32);
            replacements.Add(comparison, [
                Integer(comparison, bound, limit),
                Op(comparison, "arith.cmpi", [integer, bound.Id], comparison.Results,
                    new MlirNamedAttribute { NameHex = Predicate, Value = new() { Kind = "integer", Width = 64, Hex = "2" } })
            ]);

            var start = Temporary(Int32);
            var one = Temporary(Int32);
            var entry = Prefix(function.Source.Blocks[0].Id);
            entry.Add(Integer(comparison, start, 0));
            entry.Add(Integer(comparison, one, 1));
            foreach (int old in incoming.Select(item => item.Edge.Arguments[position]).Distinct())
            {
                int next = start.Id;
                if (FloatConstant(old) == null)
                {
                    var step = definitions[old];
                    var updated = Temporary(Int32);
                    var increment = Op(step, "arith.addi", [integer, one.Id], [updated]);
                    if (replacements.TryGetValue(step, out var lowered)) replacements[step] = [.. lowered, increment];
                    else replacements.Add(step, [step, increment]);
                    next = updated.Id;
                }
                integerEdges.Add((header.Id, position, old), next);
            }
            return true;

            List<MlirOperation> Prefix(int block)
            {
                if (!blockPrefixes.TryGetValue(block, out var operations)) blockPrefixes.Add(block, operations = []);
                return operations;
            }
        }

        Record? AnalyzeRecord(Site candidate)
        {
            var allocation = candidate.Op;
            if (!uses.TryGetValue(allocation.Results[0].Id, out var observations) ||
                !ObjectStorageEmitter.TryFieldNames(allocation, definitions, out var names, out _) ||
                names.Any(name => name.Length == 0 || name == "__proto__" || name.Contains('\0'))) return null;
            var writes = new Write?[names.Length];
            var reads = new List<Read>();
            MlirOperation? append = null;
            foreach (var use in observations)
            {
                var op = use.Site.Op;
                if (Follows(use, candidate, 1) && op is { Operands.Length: 2, Results.Length: 0 } && Binds(op, Append))
                {
                    if (append != null || writes.Any(write => write == null)) return null;
                    append = op;
                    continue;
                }
                if (!Follows(use, candidate, 0)) return null;
                if (op is { Name: "tsnet.record_number_read", Operands.Length: 2 })
                {
                    int field = Array.IndexOf(names, Name(op.Operands[1]));
                    if (field < 0 || writes[field] is not { } initialized) return null;
                    reads.Add(new(op, names[field], initialized.Type));
                    continue;
                }
                if (op is not { Operands.Length: 4, Results.Length: 0 } || !Binds(op, Initialize) ||
                    Constant(op.Operands[1], "arith.constant") is not { Kind: "integer", Width: 32 } slot ||
                    Bits(slot) >= (uint)names.Length) return null;
                int index = (int)Bits(slot);
                if (writes[index] != null || Name(op.Operands[2]) != names[index] ||
                    !definitions.TryGetValue(op.Operands[3], out var box) || box.Operands.Length != 1) return null;
                int value = box.Operands[0];
                var type = Double;
                if (Binds(box, BoxNullable))
                {
                    if (PresentPack(value, out int payload)) value = payload;
                    else type = Number;
                }
                else if (!Binds(box, BoxNumber)) return null;
                writes[index] = new(op, box, value, type);
            }
            if (writes.Any(write => write == null) || reads.Count == 0 && append == null) return null;
            try
            {
                var fields = names.Select((name, index) => new MlirRecordField(Hex(name), writes[index]!.Value.Type));
                var type = new MlirType { Kind = "clr_record", Fields = fields.ToImmutableArray() };
                var layout = new RecordLayout(names.Select((name, index) =>
                    (name, new Storage(writes[index]!.Value.Type == Number ? Kind.Number : Kind.Double))));
                return new(allocation, layout, type, names, writes, reads, append);
            }
            catch (EncoderFallbackException) { return null; }
        }

        void LowerArray(Site candidate)
        {
            var allocation = candidate.Op;
            int id = allocation.Results[0].Id;
            if (!uses.TryGetValue(id, out var observations)) return;
            var entries = new List<(int Position, Record Entry)>();
            var lengthReads = new List<(Site Site, int Length)>();
            foreach (var use in observations)
            {
                var op = use.Site.Op;
                if (use.Operand != 0 || op.Operands.Length != 2 ||
                    !topLevelBlocks.TryGetValue(use.Site.Block.Id, out var block) ||
                    !ReferenceEquals(block, use.Site.Block)) return;
                if (Binds(op, Append) && op.Results.Length == 0)
                {
                    if (!Follows(use, candidate, 0) ||
                        !records.TryGetValue(op.Operands[1], out var record) || !ReferenceEquals(record.Append, op) ||
                        entries.Count != 0 && !record.Layout.Equals(entries[0].Entry.Layout)) return;
                    entries.Add((use.Site.Position, record));
                }
                else if (op.Results.Length != 1 || !Binds(op, Index) &&
                    (!Binds(op, PropertyNumber) || Name(op.Operands[1]) != "length")) return;
            }
            if (entries.Count == 0) return;
            var shape = entries[0].Entry;
            var knownLengths = new Dictionary<int, int>();
            foreach (var use in observations)
            {
                if (!Binds(use.Site.Op, PropertyNumber)) continue;
                int length = LengthAt(use.Site);
                knownLengths.Add(use.Site.Op.Results[0].Id, length);
                lengthReads.Add((use.Site, length));
            }
            var reads = new List<(MlirOperation Op, IndexValue Index, List<Read> Fields)>();
            foreach (var use in observations)
            {
                var op = use.Site.Op;
                if (op.Results.IsEmpty || knownLengths.ContainsKey(op.Results[0].Id)) continue;
                if (!TryIndex(use, LengthAt(use.Site), knownLengths, out var index) ||
                    !uses.TryGetValue(op.Results[0].Id, out var elements)) return;
                var fields = new List<Read>();
                foreach (var element in elements)
                {
                    var read = element.Site.Op;
                    if (!Follows(element, use.Site, 0) || read is not { Name: "tsnet.record_number_read", Operands.Length: 2 }) return;
                    int field = Array.IndexOf(shape.Names, Name(read.Operands[1]));
                    if (field < 0) return;
                    fields.Add(new(read, shape.Names[field], shape.Writes[field]!.Value.Type));
                }
                reads.Add((op, index, fields));
            }
            if (reads.Count == 0) return;

            var recordType = shape.Type;
            var arrayType = new MlirType {
                Kind = "memref", Shape = [entries.Count], Element = recordType,
                IdentityLayout = true, DefaultMemorySpace = true
            };
            var segments = new MlirNamedAttribute {
                NameHex = Hex("operandSegmentSizes"), Value = new() { Kind = "i32array", Integers = [0, 0] }
            };
            replacements.Add(allocation, [Op(allocation, "memref.alloc", [], [allocation.Results[0] with { Type = arrayType }], segments)]);
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i].Entry;
                LowerRecord(entry);
                var append = entry.Append!;
                var index = Temporary(ArrayIndex);
                replacements.Add(append, [
                    Integer(append, index, i),
                    Op(append, "memref.store", [append.Operands[1], id, index.Id], [])
                ]);
            }
            foreach (var (site, length) in lengthReads)
            {
                var value = Temporary(Double);
                LowerPresentNumber(site.Op, value, Op(site.Op, "arith.constant", [], [value], new MlirNamedAttribute {
                    NameHex = Value, Value = new() { Kind = "float", Type = Double,
                        Hex = BitConverter.DoubleToUInt64Bits(length).ToString("x", CultureInfo.InvariantCulture) }
                }));
            }
            foreach (var read in reads)
            {
                var result = read.Op.Results[0] with { Type = recordType };
                var instructions = new List<MlirOperation>();
                var index = Temporary(ArrayIndex);
                if (read.Index.Constant is int literal)
                    instructions.Add(Integer(read.Op, index, literal));
                else
                {
                    int value = read.Index.Id;
                    if (read.Index.FloatingBound is int limit && !TryIntegerCounter(value, limit, out value))
                    {
                        var integer = Temporary(Int32);
                        instructions.Add(Op(read.Op, "arith.fptosi", [read.Index.Id], [integer]));
                        value = integer.Id;
                    }
                    instructions.Add(Op(read.Op, "arith.index_cast", [value], [index]));
                }
                instructions.Add(Op(read.Op, "memref.load", [id, index.Id], [result]));
                replacements.Add(read.Op, instructions.ToArray());
                foreach (var field in read.Fields) LowerRead(field);
            }

            // In verified SSA, any use in another block follows all appends.
            int LengthAt(Site site) => ReferenceEquals(site.Block, candidate.Block)
                ? entries.Count(entry => entry.Position < site.Position) : entries.Count;
        }

        void LowerRecord(Record record)
        {
            var allocation = record.Allocation;
            int id = allocation.Results[0].Id;
            replacements.Add(allocation, [Op(allocation, "tsnet.clr_record_new", [], [allocation.Results[0] with { Type = record.Type }])]);
            for (int i = 0; i < record.Names.Length; i++)
            {
                var field = record.Writes[i]!.Value;
                replacements.Add(field.Op, [Op(field.Op, "tsnet.clr_record_write", [id, field.Value], [], Field(record.Names[i]))]);
                if (uses[field.Box.Results[0].Id].Count == 1) replacements.Add(field.Box, []);
            }
            foreach (var field in record.Reads) LowerRead(field);
        }
        void LowerRead(Read read)
        {
            var old = read.Op;
            var value = read.Type == Number ? old.Results[0] : Temporary(Double);
            var load = Op(old, "tsnet.clr_record_read", [old.Operands[0]], [value], Field(read.Name));
            if (read.Type == Number) replacements.Add(old, [load]);
            else LowerPresentNumber(old, value, load);
        }

        void LowerPresentNumber(MlirOperation old, MlirValue value, MlirOperation produce)
        {
            var present = Temporary(Boolean);
            if (uses.TryGetValue(old.Results[0].Id, out var consumers) && consumers.All(use =>
                use.Operand == 0 && use.Site.Op.Name is "tsnet.number_payload" or "tsnet.number_defined"))
            {
                foreach (var use in consumers)
                {
                    var projection = use.Site.Op;
                    aliases.Add(projection.Results[0].Id, projection.Name == "tsnet.number_payload" ? value.Id : present.Id);
                    replacements.Add(projection, []);
                }
                replacements.Add(old, [produce, Integer(old, present, 1)]);
            }
            else replacements.Add(old, [produce, Integer(old, present, 1),
                Op(old, "tsnet.number_pack", [value.Id, present.Id], old.Results)]);
        }
        MlirValue Temporary(MlirType type) => new() { Id = nextId++, Type = type };
        static MlirNamedAttribute Field(string name) => new() { NameHex = Hex("field"), Value = new() { Kind = "string", Hex = Hex(name) } };
        static MlirOperation Integer(MlirOperation source, MlirValue result, int value) =>
            Op(source, "arith.constant", [], [result],
                new MlirNamedAttribute { NameHex = Value, Value = new() {
                    Kind = "integer", Type = result.Type, Width = result.Type.Width,
                    Hex = value.ToString("x", CultureInfo.InvariantCulture) } });
        static MlirOperation Op(MlirOperation source, string name, ImmutableArray<int> operands,
            ImmutableArray<MlirValue> results, params MlirNamedAttribute[] attributes) => source with {
                Name = name, Operands = operands, Results = results, Attributes = [.. attributes], Regions = [], Successors = []
            };
    }
}
