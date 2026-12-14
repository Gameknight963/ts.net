using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed record RecordPatternField(int Symbol, Field Field, bool Module, string ScalarStorage = null);
    internal readonly Dictionary<int, RecordPatternField[]> RecordPatterns = [];
    internal readonly Dictionary<int, int> AuditedTupleRecordBindings = [];

    static bool RecordArrayField(Field field) => MlirCapturePlan.OwnedIntegerStorage(field.Storage) ||
        MlirCapturePlan.ArrayViewStorage(field.Storage);

    internal static bool CanDestructureRecord(int id, int source, Node pattern, Compiler c, MlirCapturePlan captures,
        bool objectPattern = true)
    {
        if (pattern is not { kind: NodeKind.Destructure, children: not 0, right: 0, third: 0, fourth: 0 } ||
            pattern.constant != objectPattern || pattern.left != source) return false;
        int parent = captures.Parents.at(id);
        if (parent != 0 && get_node(parent, c).kind is NodeKind.ForOf or NodeKind.ForIn && get_node(parent, c).left == id)
            return false;
        return true;
    }

    internal static int RecordPatternKey(Node binding, Compiler c) =>
        binding is { kind: NodeKind.Binding, symbol: not 0, third: not 0, left: 0, right: 0,
            fourth: 0, children: 0, constant: false } &&
        get_node(binding.third, c) is { kind: NodeKind.String, token: not 0, left: 0, right: 0, third: 0, fourth: 0, children: 0 } key
            ? get_token(key.token, c).text : 0;

    internal static bool RecordPatternParameter(Node parameter, Compiler c)
    {
        if (parameter is not { kind: NodeKind.Variable, right: not 0, constant: false } ||
            !OrdinaryForwardingParameter(parameter with { right = 0 })) return false;
        var pattern = get_node(parameter.right, c);
        return pattern is { kind: NodeKind.Destructure, constant: true, left: 0,
            children: not 0, right: 0, third: 0, fourth: 0 } &&
            CallbackNodes(c, pattern.children).All(child => RecordPatternKey(get_node(child, c), c) != 0);
    }

    RecordPatternField[] MatchRecordPattern(int id, Dictionary<int, Field> fields, Compiler c,
        MlirCapturePlan captures, ILookup<int, int> names, ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations,
        int[] incoming, Field[] tuple = null, Dictionary<int, Field> nestedReads = null)
    {
        var pattern = get_node(id, c);
        bool parameter = captures.Declarations.TryGetValue(captures.Parents.at(id), out var source) &&
            source.IsParameter && source.Source.right == id;
        var matches = new List<RecordPatternField>();
        int index = 0;
        for (int child = pattern.children; child != 0; child = get_node(child, c).next)
        {
            var bind = get_node(child, c);
            Field field;
            string scalarStorage = null;
            if (tuple != null)
            {
                if (index >= tuple.Length) return null;
                field = tuple[index++];
                if (bind is { kind: NodeKind.Undefined, constant: true, left: 0 }) continue;
                if (bind is not { kind: NodeKind.Binding, symbol: not 0, left: 0, right: 0, third: 0,
                    fourth: 0, children: 0, constant: false }) return null;
            }
            else
            {
                int key = RecordPatternKey(bind, c);
                if (key == 0 || !fields.TryGetValue(key, out field)) return null;
            }
            if (!captures.Declarations.TryGetValue(child, out var binding) || binding.IsVar || binding.IsParameter != parameter ||
                declarations[bind.symbol].Count() != 1 || captures.TypedArrayBindings.ContainsKey(bind.symbol) ||
                captures.StaticBindings.ContainsKey(bind.symbol))
                return null;
            bool array = RecordArrayField(field);
            if (field.Nested != null && AuditedTupleRecordBindings.TryGetValue(bind.symbol, out int auditedPattern))
            {
                if (auditedPattern != id || !LocalInstances.TryGetValue(bind.symbol, out var expected) ||
                    !SameFieldLayout(expected, field.Nested)) return null;
            }
            else if (field.Nested != null)
            {
                if (nestedReads == null || binding.Scope <= 0 || captures.Captured.Contains(bind.symbol) ||
                    LocalInstances.ContainsKey(bind.symbol)) return null;
                foreach (int read in names[bind.symbol])
                {
                    int member = captures.Parents.at(read);
                    if (member == 0 || incoming[read] != 1 || incoming[member] != 1 || Reads.ContainsKey(member)) return null;
                    var access = get_node(member, c);
                    int key = RecordReadName(access, c);
                    var nestedField = field.Nested.FirstOrDefault(candidate => candidate.Name == key);
                    if (access.left != read || nestedField == null ||
                        !ReadOnlyUse(member, c, captures.Parents, stopAtOuterProperty: true) ||
                        !nestedReads.TryAdd(member, nestedField)) return null;
                }
            }
            else if (!array)
            {
                if (binding.Storage.type == 0) return null;
                var kind = get_type(binding.Storage.type, c).kind;
                var (storage, scalarKind) = field.Storage switch
                {
                    "f64" or "!tsnet.number" => ("f64", TypeKind.Number),
                    "i1" or "!tsnet.optional_boolean" => ("i1", TypeKind.Boolean),
                    "!tsnet.string" or "!tsnet.optional_string" => ("!tsnet.string", TypeKind.String),
                    _ => ((string)null, TypeKind.Any)
                };
                if (storage == null) return null;
                if (kind != scalarKind)
                {
                    if (binding.Scope <= 0 || kind != TypeKind.Any) return null;
                    scalarStorage = storage;
                }
            }
            if (captures.RequiredRecordArrayBindings.TryGetValue(bind.symbol, out var required))
            {
                if (required != (id, field.Storage)) return null;
            }
            else if (names[bind.symbol].Any(read => incoming[read] != 1 ||
                     !(array ? captures.IsFixedViewElement(read) || captures.OwnedArrayUse(read, c)
                         : ReadOnlyUse(read, c, captures.Parents)))) return null;
            bool module = binding.Scope == 0;
            if (module ? !IsModuleStatement(id, c, captures) : captures.Captured.Contains(bind.symbol)) return null;
            matches.Add(new(bind.symbol, field, module, scalarStorage));
        }
        return matches.ToArray();
    }

    void PublishRecordPattern(int pattern, RecordPatternField[] fields, MlirCapturePlan captures)
    {
        RecordPatterns.Add(pattern, fields);
        foreach (var field in fields)
        {
            if (field.Field.Nested != null && !AuditedTupleRecordBindings.ContainsKey(field.Symbol))
                LocalInstances.Add(field.Symbol, field.Field.Nested);
            if (RecordArrayField(field.Field)) captures.TypedArrayBindings.Add(field.Symbol, field.Field.Storage);
            if (field.ScalarStorage != null) captures.ClosedScalarLocals.Add(field.Symbol, field.ScalarStorage);
            if (!field.Module) continue;
            captures.StaticBindings.Add(field.Symbol, field.Field.Storage);
            captures.Captured.Remove(field.Symbol);
        }
    }

    static bool IsModuleStatement(int id, Compiler c, MlirCapturePlan captures)
    {
        int root = id;
        for (int parent = captures.Parents.at(root); parent != 0; parent = captures.Parents.at(root))
        {
            if (get_node(parent, c) is not { kind: NodeKind.Block, name: 0 }) return false;
            root = parent;
        }
        for (int statement = c.statements; statement != 0; statement = get_node(statement, c).next)
            if (statement == root) return true;
        return false;
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool TryRecordPattern(int id, Node pattern)
        {
            if (!owner.captures.PlainClasses.RecordPatterns.TryGetValue(id, out var fields)) return false;
            BindRecordPattern(fields, Expression(pattern.left));
            return true;
        }

        void BindRecordPattern(MlirPlainClasses.RecordPatternField[] fields, Value source, bool mayBeMissing = false)
        {
            if (mayBeMissing) RequireRecordReceiver(source, fields[0].Field.Name);
            foreach (var field in fields)
            {
                Store(field.Symbol, ReadClrField(source, field.Field), initialize: true);
                initialized.Add(field.Symbol);
            }
        }
    }
}
