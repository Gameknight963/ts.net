using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed record ListAttachment(int Literal, int Assignment, int Member, int[] Reads);
    internal readonly Dictionary<int, ListAttachment> ListAttachments = [];
    internal readonly Dictionary<int, Field> ListAttachmentFields = [];
    internal readonly Dictionary<int, int> AttachedListCreations = [];
    internal readonly Dictionary<int, Field> ListAttachmentReads = [];
    internal readonly Dictionary<int, Field> ListAttachmentWrites = [];
    static readonly string[] ListMemberNames = ["length", "at", "push", "pop", "slice", "map", "some",
        "every", "reverse", "sort", "indexOf", "find", "findIndex", "includes", "filter", "reduce", "forEach"];

    internal void FindListAttachments(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        int[] incoming = null;
        var candidates = new List<(int Symbol, int Literal, int Statement, int Assignment, int Member)>();
        foreach (var (declaration, binding) in captures.Declarations)
        {
            if (binding is not { Scope: > 0, IsParameter: false, IsVar: false,
                    Source: { kind: NodeKind.Variable, constant: true, left: not 0, fourth: 0 } source } ||
                captures.Captured.Contains(source.symbol) || captures.TypedArrayBindings.ContainsKey(source.symbol) ||
                N(source.next) is not { kind: NodeKind.Expression, left: not 0 } statement ||
                N(statement.left) is not { kind: NodeKind.Assign, right: not 0 } assignment ||
                !MlirCapturePlan.PlainAssignment(assignment, c) ||
                N(assignment.left) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, name: not 0, constant: false } member ||
                N(member.left) is not { kind: NodeKind.Name } receiver || receiver.symbol != source.symbol ||
                !SafeAttachmentName(member.name)) continue;
            if (NullPrototypeRecordMapCall(assignment.right, c, ref incoming) == 0) continue;
            int literal = source.left;
            while (N(literal) is { kind: NodeKind.Assert, constant: false, left: not 0, right: 0, third: 0,
                    fourth: 0, children: 0 } assertion && incoming[literal] == 1 &&
                is_text(get_token(assertion.token, c).text, "as", c))
                literal = assertion.left;
            if (N(literal) is not { kind: NodeKind.Array, constant: false, left: 0, right: 0, third: 0,
                    fourth: 0, children: 0 } || incoming[literal] != 1 ||
                !captures.BindingPrecedes(declaration, member.left, incoming, c) ||
                incoming[assignment.left] != 1 || incoming[statement.left] != 1 ||
                incoming[source.next] != 1) continue;
            candidates.Add((source.symbol, literal, source.next, statement.left, assignment.left));
        }
        if (candidates.Count == 0) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        if (ids.Any(CanObserveArrayPrototype)) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        foreach (var (symbol, literal, statement, assignment, member) in candidates)
        {
            if (captures.Declarations.Values.Count(binding => binding.Storage.symbol == symbol) != 1) continue;
            int property = N(member).name;
            int receiver = N(member).left;
            var references = names[symbol].Where(id => id != receiver).ToArray();
            if (!references.All(id => incoming[id] == 1 && captures.BindingPrecedes(statement, id, incoming, c)))
                continue;
            var reads = references.Select(Parent).Where(id =>
                incoming[id] == 1 && RecordReadName(N(id), c) == property &&
                N(N(id).left) is { kind: NodeKind.Name } target && target.symbol == symbol).ToArray();
            if (reads.Length != 0) ListAttachments.Add(symbol, new(literal, assignment, member, reads));
        }

        bool SafeAttachmentName(int name) => !InheritedObjectProperty(name, c) &&
            !ListMemberNames.Any(key => is_text(name, key, c));

        bool CanObserveArrayPrototype(int id)
        {
            var node = N(id);
            int name = node.kind switch
            {
                NodeKind.BuiltinNamespace => get_token(node.token, c).text,
                NodeKind.Name when node.symbol == 0 => node.name,
                _ => 0
            };
            if (name != 0 && (is_text(name, "Array", c) || is_text(name, "Reflect", c))) return true;
            // The Object namespace itself is checked during dictionary selection.
            int member = RecordReadName(node, c);
            if (member == 0) return false;
            if (is_text(member, "prototype", c)) return true;
            if (!is_text(member, "__proto__", c)) return false;
            var dictionary = N(node.left);
            return !candidates.Any(candidate =>
                RecordReadName(dictionary, c) == N(candidate.Member).name &&
                N(dictionary.left) is { kind: NodeKind.Name } root && root.symbol == candidate.Symbol);
        }
    }

    internal void ValidateListAttachments()
    {
        if (ListAttachments.Keys.Any(symbol => Lists.ContainsKey(symbol) && !ListAttachmentFields.ContainsKey(symbol)))
            throw new Tsnet.Mlir.MlirTypedRejectionException("Dynamic code is disabled. An attached dictionary needs a proven layout at every use.");
    }
}

internal sealed partial class MlirFrontend
{
    static string AttachedListName(int symbol) => $"attached_list_{symbol}";
    static string AttachedListType(int symbol) => $"!tsnet.clr_class<\"{AttachedListName(symbol)}\">";

    sealed partial class Body
    {
        Value ReadAttachedListItems(Node node, Value list)
        {
            string type = owner.PlainClassType(owner.captures.PlainClasses.Lists[node.symbol], list: true);
            return Instruction($"\"tsnet.clr_list_upcast\"({list.Name}) : ({list.Type}) -> {type}", type);
        }

        Value InitializeListAttachment(Node assignment, MlirPlainClasses.Field field)
        {
            var list = Read(N(N(assignment.left).left));
            var dictionary = Expression(assignment.right);
            WriteClrField(list, field, dictionary, assignment);
            return dictionary;
        }
    }
}
