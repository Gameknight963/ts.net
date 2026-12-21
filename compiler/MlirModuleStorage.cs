using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal static IEnumerable<int> ModuleVariableDeclarations(int first, Compiler c) =>
        ModuleStatements(first, c).Where(id => get_node(id, c).kind == NodeKind.Variable);

    static IEnumerable<int> ModuleStatements(int first, Compiler c)
    {
        for (int id = first; id != 0; id = get_node(id, c).next)
        {
            var node = get_node(id, c);
            if (node.kind == NodeKind.Block && node.name == 0)
            {
                foreach (int child in ModuleStatements(node.children, c)) yield return child;
            }
            else yield return id;
        }
    }

    internal bool ModuleBindingPrecedes(int declaration, int read, int[] incoming, Compiler c)
    {
        // A module and a group of declarators can each be wrapped in a synthetic block.
        var enclosing = new HashSet<int>();
        for (int id = read; id != 0; id = Parents.at(id))
        {
            int parent = Parents.at(id);
            if (incoming[id] != (parent == 0 ? 0 : 1) ||
                get_node(id, c).kind is NodeKind.Function or NodeKind.FunctionValue or
                    NodeKind.ClassField or NodeKind.ClassStatic or NodeKind.ClassValue)
                return false;
            enclosing.Add(id);
        }
        bool initialized = false;
        foreach (int statement in ModuleStatements(c.statements, c))
        {
            if (enclosing.Contains(statement)) return initialized;
            initialized |= statement == declaration;
        }
        return false;
    }
    void PlanStaticBindings(Compiler compiler)
    {
        Node N(int id) => get_node(id, compiler);
        var candidateStaticRecords = new Dictionary<int, int>();
        var reassignedStaticRecordLiterals = new Dictionary<int, HashSet<int>>();
        var staticRecordReadOwners = new Dictionary<int, int>();
        var staticRecordWriteOwners = new Dictionary<int, int>();
        var declarationCounts = Bindings.Keys.ToDictionary(symbol => symbol, _ => 0);
        foreach (var declaration in Declarations.Values)
            declarationCounts[declaration.Storage.symbol]++;

        void Select(int id)
        {
            var node = N(id);
            if (node.kind == NodeKind.Block && node.name == 0)
            {
                for (int child = node.children; child != 0; child = N(child).next) Select(child);
                return;
            }
            if (node.kind != NodeKind.Variable || node.left == 0 || node.fourth != 0 ||
                !Captured.Contains(node.symbol) || declarationCounts.GetValueOrDefault(node.symbol) != 1 ||
                !Declarations.TryGetValue(id, out var declaration) || declaration.Scope != 0 ||
                declaration.IsVar || declaration.IsParameter || declaration.Source.kind != NodeKind.Variable)
                return;

            var kind = get_type(node.type, compiler).kind;
            bool literalConstant = node.constant && scalar_class_literal(node.left, kind, compiler);
            string type = ErrorBindings.Contains(node.symbol) ? ErrorStorage :
                TextEncoderBindings.Contains(node.symbol) ? "i1" :
                TextDecoderBindings.Contains(node.symbol) ? TextDecoderStorage :
                ByteRecordBindings.Contains(node.symbol) ? ByteRecordStorage :
                RegExpBindings.Contains(node.symbol) ? RegExpStorage :
                RegExpMatchBindings.Contains(node.symbol) ? RegExpMatchStorage :
                NumericCollectionBindings.TryGetValue(node.symbol, out string collection) ? collection :
                WeakMapBindings.TryGetValue(node.symbol, out string weakMap) ? weakMap :
                ReturnedClosureBindings.TryGetValue(node.symbol, out int closure)
                ? ReturnedClosureType(closure) : kind switch
            {
                TypeKind.Number => literalConstant ? "f64" : "!tsnet.number",
                TypeKind.Boolean => literalConstant ? "i1" : "!tsnet.optional_boolean",
                TypeKind.String => node.constant && MlirPlainClasses.DefinedStringLiteral(node.left, compiler)
                    ? "!tsnet.string" : "!tsnet.optional_string",
                _ => TypedArrayBindings.GetValueOrDefault(node.symbol)
            };
            if (type != null) StaticBindings.Add(node.symbol, type);
            else if (N(node.left).kind == NodeKind.Object)
            {
                bool existingLayout = PlainClasses.RecordLiterals.TryGetValue(node.left, out var fields);
                if (!existingLayout) fields = DescribeStaticRecord(node.left, 16);
                if (fields != null && StaticRecordLayout(fields))
                {
                    if (!existingLayout) candidateStaticRecords.Add(node.symbol, node.left);
                    StaticRecordBindings.Add(node.symbol, fields);
                }
            }
        }

        static bool StaticRecordLayout(MlirPlainClasses.Field[] fields) => fields.All(StaticRecordField);

        static bool StaticRecordField(MlirPlainClasses.Field field) =>
            field.Initializer != 0 && field.Alternative == null && !field.Optional && field.MethodSymbol == 0 &&
            field.FactoryParameter == 0 && field.StoredClosure == 0 && field.CallbackSignature.symbol == 0 &&
            !field.SharedCell && field.ArraySlot == 0 && field.PayloadSlot == 0 && field.RecordSnapshot == 0 &&
            field.OwnKeyFlag == 0 && field.RawStringArraySlot == null && field.RowLayout == null &&
            (field.Nested is { } nested
                ? field.Storage == null && StaticRecordLayout(nested)
                : field.Storage is "f64" or "!tsnet.number" or "i1" or "!tsnet.optional_boolean" or
                    "!tsnet.string" or "!tsnet.optional_string" or RegExpStorage);

        MlirPlainClasses.Field[] DescribeStaticRecord(int syntax, int depth)
        {
            if (depth == 0) return null;
            if (PlainClasses.RecordLiterals.TryGetValue(syntax, out var known)) return known;
            return MlirPlainClasses.LiteralFields(syntax, compiler, allowNested: true, budget: depth,
                leafStorage: value =>
                {
                    var leaf = N(value);
                    return leaf.kind == NodeKind.Name && RegExpBindings.Contains(leaf.symbol) ||
                        leaf.regexp_literal || RegExpConstructions.Contains(value) ? RegExpStorage : null;
                },
                recordReference: (reference, remaining) =>
                {
                    var value = N(reference);
                    if (value.kind == NodeKind.Object) return DescribeStaticRecord(reference, remaining);
                    if (value.kind == NodeKind.Name && Bindings.TryGetValue(value.symbol, out var binding) &&
                        binding.Scope == 0 && binding.Storage.constant && binding.Storage.left != 0 &&
                        N(binding.Storage.left).kind == NodeKind.Object)
                        return DescribeStaticRecord(binding.Storage.left, remaining);
                    return null;
                });
        }

        for (int id = compiler.statements; id != 0; id = N(id).next) Select(id);
        if (StaticBindings.Count == 0 && StaticRecordBindings.Count == 0) return;
        for (int id = 1; id <= compiler.node_store.count(); id++)
        {
            var name = N(id);
            if (name.kind != NodeKind.Name || !HasStaticBinding(name.symbol)) continue;
            if (StaticRecordBindings.ContainsKey(name.symbol) && !StaticRecordUse(id))
            {
                RejectStaticRecord(name.symbol);
                continue;
            }
            bool bindingTarget = true;
            for (int child = id, parent = Parents.at(id); parent != 0; child = parent, parent = Parents.at(parent))
            {
                var context = N(parent);
                if (context.kind == NodeKind.Function) break;
                if (context.kind is NodeKind.Property or NodeKind.Index) bindingTarget = false;
                bool target = bindingTarget && context.left == child;
                // The pattern can write a binding. Its source expression only reads it.
                if (context.kind == NodeKind.Destructure && context.left != child ||
                    target && context.kind is (NodeKind.ForOf or NodeKind.ForIn) ||
                    target && (context.kind is NodeKind.Assign or NodeKind.Update) && Bindings[name.symbol].Storage.constant)
                {
                    StaticBindings.Remove(name.symbol);
                    RejectStaticRecord(name.symbol);
                    break;
                }
            }
        }
        foreach (var (symbol, literal) in candidateStaticRecords)
            if (StaticRecordBindings.ContainsKey(symbol))
                PlainClasses.RecordLiterals.TryAdd(literal, StaticRecordBindings[symbol]);
        foreach (var (symbol, literals) in reassignedStaticRecordLiterals)
            if (StaticRecordBindings.TryGetValue(symbol, out var layout))
                foreach (int literal in literals) PlainClasses.RecordLiterals.TryAdd(literal, layout);
        Captured.ExceptWith(StaticBindings.Keys);
        Captured.ExceptWith(StaticRecordBindings.Keys);

        void RejectStaticRecord(int symbol)
        {
            StaticRecordBindings.Remove(symbol);
            foreach (int read in staticRecordReadOwners.Where(pair => pair.Value == symbol).Select(pair => pair.Key).ToArray())
            {
                staticRecordReadOwners.Remove(read);
                StaticRecordReads.Remove(read);
            }
            foreach (int write in staticRecordWriteOwners.Where(pair => pair.Value == symbol).Select(pair => pair.Key).ToArray())
            {
                staticRecordWriteOwners.Remove(write);
                StaticRecordWrites.Remove(write);
            }
            reassignedStaticRecordLiterals.Remove(symbol);
        }

        bool StaticRecordUse(int reference)
        {
            int symbol = N(reference).symbol;
            if (!StaticRecordBindings.TryGetValue(symbol, out var layout)) return false;
            int child = reference;
            for (int parent = Parents.at(reference); parent != 0; parent = Parents.at(parent))
            {
                var node = N(parent);
                if (node.kind == NodeKind.ClassField) return true;
                if (node.kind == NodeKind.Property)
                {
                    int container = Parents.at(parent);
                    if (container != 0 && N(container).kind == NodeKind.Object) continue;
                }
                if (node is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } property &&
                    property.left == child)
                {
                    var field = layout.FirstOrDefault(field => SameFieldName(field.Name, property.name));
                    if (field == null) return false;
                    int useId = Parents.at(parent);
                    var use = N(useId);
                    bool write = useId != 0 && use.left == parent && use.kind is NodeKind.Assign or NodeKind.Update;
                    if (write)
                    {
                        if (use.kind == NodeKind.Assign && !PlainAssignment(use, compiler)) return false;
                        if (!StaticRecordWrites.TryAdd(useId, field) &&
                            !ReferenceEquals(StaticRecordWrites[useId], field)) return false;
                        staticRecordWriteOwners.TryAdd(useId, symbol);
                        if (use.kind == NodeKind.Update || !is_text(get_token(use.token, compiler).text, "=", compiler))
                            if (!StaticRecordReads.TryAdd(parent, field) &&
                                !ReferenceEquals(StaticRecordReads[parent], field)) return false;
                            else staticRecordReadOwners.TryAdd(parent, symbol);
                    }
                    else if (!StaticRecordReads.TryAdd(parent, field) &&
                        !ReferenceEquals(StaticRecordReads[parent], field)) return false;
                    else staticRecordReadOwners.TryAdd(parent, symbol);
                    if (field.Nested != null && useId != 0 && N(useId) is
                        { kind: NodeKind.Property, left: var receiver } nested && receiver == parent)
                    {
                        layout = field.Nested;
                        child = parent;
                        continue;
                    }
                    return true;
                }
                    if (node.kind == NodeKind.Assign && node.left == child && node.right != 0 &&
                    PlainAssignment(node, compiler) && is_text(get_token(node.token, compiler).text, "=", compiler))
                {
                    var replacement = N(node.right);
                    if (replacement.kind != NodeKind.Object) return false;
                    var replacementLayout = PlainClasses.RecordLiterals.GetValueOrDefault(node.right) ??
                        DescribeStaticRecord(node.right, 16);
                    if (replacementLayout == null || !MlirPlainClasses.SameClosedRecordLayout(layout, replacementLayout)) return false;
                    if (!reassignedStaticRecordLiterals.TryGetValue(symbol, out var literals))
                        reassignedStaticRecordLiterals.Add(symbol, literals = []);
                    literals.Add(node.right);
                    child = parent;
                    continue;
                }
                if (node.kind == NodeKind.Expression && node.left == child) return true;
                if (node.kind == NodeKind.Conditional && (node.right == reference || node.third == reference))
                {
                    reference = parent;
                    continue;
                }
                // The record stays a shared CLR reference; only admit a store whose checked shape matches it.
                if (MlirCapturePlan.PlainAssignment(node, compiler) && node.right == reference &&
                    N(node.left) is { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    StaticRecordMatchesShape(layout, N(node.left).type)) return true;
                if (node.kind == NodeKind.Object) continue;
                if (node.kind == NodeKind.Property)
                {
                    int container = Parents.at(parent);
                    if (container != 0 && N(container).kind == NodeKind.Object) continue;
                }
                return false;
            }
            return false;
        }

        bool StaticRecordMatchesShape(MlirPlainClasses.Field[] fields, int type)
        {
            if (type == 0 || get_type(type, compiler) is not { kind: TypeKind.Shape } shape) return false;
            int count = 0;
            for (int memberId = shape.fields; memberId != 0; memberId = get_field(memberId, compiler).next)
            {
                var member = get_field(memberId, compiler);
                var field = fields.FirstOrDefault(field => SameFieldName(field.Name, member.name));
                if (field == null || member.optional || !StaticRecordFieldMatchesType(field, member.type)) return false;
                count++;
            }
            return count == fields.Length;
        }

        bool SameFieldName(int left, int right)
        {
            int length = text_size(left, compiler);
            if (length != text_size(right, compiler)) return false;
            for (int i = 0; i < length; i++)
                if (text_byte(left, i, compiler) != text_byte(right, i, compiler)) return false;
            return true;
        }

        bool StaticRecordFieldMatchesType(MlirPlainClasses.Field field, int type)
        {
            if (type == 0) return false;
            var kind = get_type(type, compiler).kind;
            if (field.Nested != null) return StaticRecordMatchesShape(field.Nested, type);
            return field.Storage switch
            {
                "f64" or "!tsnet.number" => kind == TypeKind.Number,
                "i1" or "!tsnet.optional_boolean" => kind == TypeKind.Boolean,
                "!tsnet.string" or "!tsnet.optional_string" => kind == TypeKind.String,
                _ => false
            };
        }
    }
}
