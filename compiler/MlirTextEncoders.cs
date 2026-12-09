using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> TextEncoderBindings = [];
    internal readonly HashSet<int> TextEncoderInitializers = [];
    internal readonly Dictionary<int, (int Receiver, int Argument)> TextEncoderCalls = [];

    void PlanTextEncoders(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool Builtin(int id) => N(id).kind == NodeKind.BuiltinNamespace && Token(N(id), "TextEncoder");
        bool Token(Node node, string text) => is_text(get_token(node.token, c).text, text, c);
        bool Constructor(int id) => N(id) is { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } node &&
            Builtin(node.left);
        bool Initializer(int id)
        {
            if (Constructor(id)) return true;
            if (N(id) is not { kind: NodeKind.Binary, third: 0, fourth: 0, children: 0 } guard ||
                !Token(guard, "&&") || !Constructor(guard.right)) return false;
            var test = N(guard.left);
            if (test is not { kind: NodeKind.Binary, third: 0, fourth: 0, children: 0 } ||
                !Token(test, "!=") && !Token(test, "!==")) return false;
            var kind = N(test.left);
            var compared = N(test.right);
            if (compared.kind == NodeKind.TypeOf) (compared, kind) = (kind, compared);
            return kind.kind == NodeKind.TypeOf && Builtin(kind.left) &&
                compared.kind == NodeKind.String && Token(compared, "undefined");
        }

        var ids = Enumerable.Range(1, c.node_store.count());
        var constructors = ids.Where(Constructor).ToArray();
        if (constructors.Length == 0) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        foreach (var group in Declarations.ToLookup(pair => pair.Value.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var (id, binding) = group.Single();
            if (binding.IsVar || binding.IsParameter ||
                (binding.Scope == 0 ? !module.Contains(id) : Captured.Contains(group.Key)) ||
                binding.Source is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0, constant: true } source ||
                incoming[source.left] != 1 || !Initializer(source.left)) continue;
            var calls = new Dictionary<int, (int Receiver, int Argument)>();
            if (!names[group.Key].All(use => FindEncode(use, calls) || TruthTest(use))) continue;
            // The builtin is present on this host. These uses cannot observe
            // an encoder instance, but the binding still has initialization order.
            TextEncoderBindings.Add(group.Key);
            TextEncoderInitializers.Add(source.left);
            foreach (var (call, arguments) in calls) TextEncoderCalls.Add(call, arguments);
        }

        foreach (int constructor in constructors)
            if (FindEncode(constructor, TextEncoderCalls)) TextEncoderInitializers.Add(constructor);

        bool TruthTest(int use) => incoming[use] == 1 && N(Parents.at(use)) is
            { kind: NodeKind.If or NodeKind.Conditional } condition && condition.left == use;

        bool FindEncode(int receiver, Dictionary<int, (int Receiver, int Argument)> calls)
        {
            int access = Parents.at(receiver);
            if (incoming[receiver] != 1 || access == 0 || incoming[access] != 1 ||
                N(access) is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } member ||
                member.left != receiver || !is_text(member.name, "encode", c)) return false;
            int callId = Parents.at(access);
            if (callId == 0 || incoming[callId] != 1 ||
                N(callId) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call || call.left != access) return false;
            int argument = call.children;
            if (argument != 0 && (N(argument) is not { kind: not NodeKind.Spread, next: 0 } value ||
                value.kind != NodeKind.Undefined && (value.type == 0 || get_type(value.type, c).kind != TypeKind.String))) return false;
            return calls.TryAdd(callId, (receiver, argument));
        }
    }
}

internal sealed partial class MlirFrontend
{
    void DeclareTextEncoderHelper()
    {
        if (captures.TextEncoderCalls.Count != 0)
            module.AppendLine($"  func.func private @__tsnet_encode_utf8(!tsnet.string) -> {RawByteArray}");
    }

    static void BindTextEncoderHelper(Dictionary<string, MlirExternalBinding> bindings) =>
        bindings.Add("__tsnet_encode_utf8", new("Tsnet.Runtime", "", "Js", "MlirEncodeUtf8"));

    sealed partial class Body
    {
        Value EncodeText(int id, (int Receiver, int Argument) call, Node node)
        {
            if (!owner.captures.OwnedIntegerConstructions.ContainsKey(id))
                throw RejectTyped(node, "TextEncoder output needs an owned byte array");
            Expression(call.Receiver); // Preserve initialization checks before evaluating the argument.
            var text = call.Argument == 0 ? Text("") : StringOperandOr(call.Argument, "");
            return Call("__tsnet_encode_utf8", RawByteArray, text);
        }
    }
}
