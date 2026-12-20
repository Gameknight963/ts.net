using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, int> ProvisionalGlobalRegExpMatches = [];
    internal readonly HashSet<int> GlobalRegExpMatches = [];

    void PlanProvisionalGlobalRegExpMatches(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var call = N(id);
            int receiver = MethodReceiver(call, "match", c);
            if (receiver == 0 || call.children == 0 || N(call.children).next != 0 ||
                incoming[id] != 1 || incoming[call.children] != 1 ||
                N(receiver).type == 0 || get_type(N(receiver).type, c).kind != TypeKind.String)
                continue;
            int origin = RegExpConstructionOrigin(call.children, c, declarations, PlainClasses.Reads,
                PlainClasses.RecordLiterals, PlainClasses.RecordInitializers);
            if (origin == 0 || N(origin) is not { kind: NodeKind.Construct, children: not 0 } construct ||
                N(construct.left) is not { kind: NodeKind.BuiltinNamespace } target ||
                !is_text(get_token(target.token, c).text, "RegExp", c)) continue;
            int flags = N(construct.children).next;
            if (flags == 0 || N(flags).kind != NodeKind.String || N(flags).next != 0) continue;
            int text = get_token(N(flags).token, c).text;
            if (!Enumerable.Range(0, text_size(text, c)).Any(index => text_byte(text, index, c) == 'g')) continue;
            ProvisionalGlobalRegExpMatches.Add(id, origin);
            int parent = Parents.at(id);
            var fallback = N(parent);
            if (fallback is { kind: NodeKind.Binary, left: not 0, right: not 0,
                    third: 0, fourth: 0, children: 0 } && fallback.left == id &&
                is_text(get_token(fallback.token, c).text, "||", c) && incoming[parent] == 1 &&
                incoming[fallback.right] == 1 && N(fallback.right) is { kind: NodeKind.Array, children: 0 })
            {
                StringArrayFallbacks.Add(parent);
                StringArrayLiterals.Add(fallback.right);
            }
        }
    }

    void ValidateGlobalRegExpMatches()
    {
        if (ProvisionalGlobalRegExpMatches.Keys.Any(call => !GlobalRegExpMatches.Contains(call)))
            throw new MlirTypedRejectionException("Dynamic code is disabled. A global regex match needs a proven built-in regex.");
    }
}
