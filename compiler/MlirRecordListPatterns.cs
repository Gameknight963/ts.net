using System.Globalization;
using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

// The typed candidate can use the same storage analysis as an indexed read.
// Keep the original iterator-based IR available for the compatibility candidate.
internal sealed class RecordListPatternLowering(Compiler compiler) : IDisposable
{
    readonly Store<Node> originalNodes = compiler.node_store;
    readonly Store<Token> originalTokens = compiler.token_store;
    internal readonly Dictionary<int, int> Indexes = [];

    internal static RecordListPatternLowering TryCreate(Compiler compiler)
    {
        var original = compiler.node_store;
        var candidates = new List<(int Statement, int Binding, int Position)>();
        InspectStatements(compiler.statements);
        for (int id = 1; id <= original.count(); id++)
            if (original.get(id) is { kind: NodeKind.Block } block) InspectStatements(block.children);
        if (candidates.Count == 0) return null;

        var lowering = new RecordListPatternLowering(compiler);
        compiler.node_store = original.Copy();
        compiler.token_store = compiler.token_store.Copy();
        try
        {
            int numberType = primitive(TypeKind.Number, compiler);
            foreach (var (id, bindingId, position) in candidates.Distinct())
            {
                var pattern = original.get(id);
                var binding = original.get(bindingId);
                var token = get_token(binding.token, compiler);
                byte[] digits = Encoding.ASCII.GetBytes(position.ToString(CultureInfo.InvariantCulture));
                int start = compiler.source.length();
                compiler.source.append(digits);
                token.kind = TokenKind.Number;
                token.text = source_text(start, digits.Length, compiler);
                int positionToken = compiler.token_store.add(token);
                int key = compiler.node_store.add(new Node
                    { kind = NodeKind.Number, token = positionToken, type = numberType });
                compiler.node_store.put(id, new Node
                {
                    kind = NodeKind.Variable, token = binding.token, name = get_symbol(binding.symbol, compiler).name,
                    symbol = binding.symbol, type = binding.type, left = bindingId, constant = true, next = pattern.next
                });
                compiler.node_store.put(bindingId, new Node
                    { kind = NodeKind.Index, token = pattern.token, type = binding.type, left = pattern.left, right = key });
                lowering.Indexes.Add(bindingId, position);
            }
            return lowering;
        }
        catch
        {
            lowering.Dispose();
            throw;
        }

        void InspectStatements(int head)
        {
            for (int id = head; id != 0; id = original.get(id).next)
            {
                if (original.get(id) is not
                    { kind: NodeKind.Destructure, constant: false, left: not 0, children: not 0, right: 0, third: 0, fourth: 0 } pattern)
                    continue;
                int bindingId = 0, position = 0, offset = 0;
                for (int child = pattern.children; child != 0; child = original.get(child).next, offset++)
                {
                    var binding = original.get(child);
                    if (binding is { kind: NodeKind.Undefined, constant: true }) continue;
                    if (bindingId != 0 || binding is not
                        { kind: NodeKind.Binding, type: not 0, symbol: not 0, constant: false,
                          left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                        !is_text(binding.name, "const", compiler) ||
                        get_type(binding.type, compiler).kind is not (TypeKind.Shape or TypeKind.Any))
                    {
                        bindingId = 0;
                        break;
                    }
                    bindingId = child;
                    position = offset;
                }
                if (bindingId != 0) candidates.Add((id, bindingId, position));
            }
        }
    }

    public void Dispose()
    {
        compiler.node_store = originalNodes;
        compiler.token_store = originalTokens;
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value ReadRecordListPattern(int id, Node node, int position)
        {
            if (!owner.captures.PlainClasses.ListReads.TryGetValue(id, out var fields))
                throw RejectTyped(node, "The destructured value needs a proven record list.");
            var list = Expression(node.left);
            if (!list.Type.StartsWith("!tsnet.clr_record_list<", StringComparison.Ordinal))
                throw RejectTyped(node, "The destructured value needs a CLR record list.");
            Effect("__tsnet_require_iterable_value", Not(RecordsEqual(list, MissingRecord(list.Type))));
            var index = Integer(position);
            string element = owner.PlainClassType(fields);
            return Instruction($"\"tsnet.clr_list_read\"({list.Name}, {index.Name}) {{null_on_missing = true}} : ({list.Type}, i32) -> {element}", element);
        }
    }
}
