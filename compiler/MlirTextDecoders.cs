using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string TextDecoderStorage = "!tsnet.text_decoder";
    internal readonly HashSet<int> TextDecoderBindings = [];
    internal readonly HashSet<int> TextDecoderConstructions = [];
    internal readonly HashSet<int> EmptyTextDecoderInputs = [];
    internal readonly record struct TextDecode(int Receiver, int Input, int Stream);
    internal readonly Dictionary<int, TextDecode> TextDecoderCalls = [];
    readonly HashSet<int> typedDecodeInputs = [];

    void PlanTextDecoders(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool Text(Node node, string text) => is_text(get_token(node.token, c).text, text, c);
        bool Builtin(int id) => N(id).kind == NodeKind.BuiltinNamespace && Text(N(id), "TextDecoder");
        bool Constructor(int id)
        {
            var node = N(id);
            if (node is not { kind: NodeKind.Construct, right: 0, third: 0, fourth: 0 } || !Builtin(node.left)) return false;
            return node.children == 0 || N(node.children) is { kind: NodeKind.String, next: 0 } label &&
                (Text(label, "utf-8") || Text(label, "utf8") || Text(label, "UTF-8"));
        }
        bool Initialization(int id)
        {
            if (Constructor(id)) return true;
            var node = N(id);
            if (node is not { kind: NodeKind.Binary, third: 0, fourth: 0, children: 0 } || !Text(node, "&&") ||
                !Constructor(node.right)) return false;
            var test = N(node.left);
            if (test is not { kind: NodeKind.Binary, third: 0, fourth: 0, children: 0 } ||
                !Text(test, "!=") && !Text(test, "!==")) return false;
            var left = N(test.left);
            var right = N(test.right);
            if (right.kind == NodeKind.TypeOf) (left, right) = (right, left);
            return left.kind == NodeKind.TypeOf && Builtin(left.left) && right.kind == NodeKind.String && Text(right, "undefined");
        }

        var ids = Enumerable.Range(1, c.node_store.count());
        var constructors = ids.Where(Constructor).ToArray();
        if (constructors.Length == 0) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        // A field initialized with a fresh builtin decoder can use the same
        // typed representation as a local decoder, but only when every read
        // stays as a direct decode receiver in that class. PlainClasses still
        // has to prove the class layout and instance uses before emission.
        int ClassValueOwner(int id)
        {
            for (int parent = id; parent != 0; parent = Parents.at(parent))
                if (N(parent).kind == NodeKind.ClassValue) return parent;
            return 0;
        }
        bool DecoderFieldInitializer(int fieldId) => N(fieldId) is
            { kind: NodeKind.ClassField, name: not 0, right: not 0 } field &&
            Constructor(field.right) && ClassValueOwner(fieldId) != 0;

        bool decoderPrototypeObserved = ids.Any(id => N(id) is
            { kind: NodeKind.Property, left: not 0, name: not 0 } prototype &&
            N(prototype.left) is { kind: NodeKind.BuiltinNamespace } builtin &&
            Text(builtin, "TextDecoder") && Text(prototype, "prototype"));

        if (!decoderPrototypeObserved)
        {
            foreach (int fieldId in ids.Where(DecoderFieldInitializer))
            {
                var field = N(fieldId);
                int owner = ClassValueOwner(fieldId);
                var receiverReads = ids.Where(id => N(id) is
                    { kind: NodeKind.Property, left: not 0, name: not 0 } property &&
                    property.name == field.name && ClassValueOwner(id) == owner &&
                    N(property.left) is { kind: NodeKind.ResolveThis, constant: false }).ToArray();
                var calls = new Dictionary<int, TextDecode>();
                if (receiverReads.Length == 0 || !receiverReads.All(read => DirectDecode(read, calls))) continue;
                TextDecoderConstructions.Add(field.right);
                foreach (var (call, plan) in calls) TextDecoderCalls.TryAdd(call, plan);
            }
        }

        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        foreach (var group in Declarations.ToLookup(pair => pair.Value.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var (id, binding) = group.Single();
            var source = binding.Source;
            if (binding.IsVar || binding.IsParameter ||
                (binding.Scope == 0 ? !module.Contains(id) : Captured.Contains(group.Key)) ||
                source is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0, constant: true } ||
                incoming[source.left] != 1 || !Initialization(source.left)) continue;
            var calls = new Dictionary<int, TextDecode>();
            if (!names[group.Key].All(use => DirectDecode(use, calls) || TruthTest(use))) continue;
            TextDecoderBindings.Add(group.Key);
            TextDecoderConstructions.Add(source.left);
            foreach (var (call, plan) in calls) TextDecoderCalls.Add(call, plan);
        }

        foreach (int id in constructors)
            if (DirectDecode(id, TextDecoderCalls)) TextDecoderConstructions.Add(id);

        bool TruthTest(int use) => incoming[use] == 1 && N(Parents.at(use)) is
            { kind: NodeKind.If or NodeKind.Conditional } condition && condition.left == use;

        bool DirectDecode(int receiver, Dictionary<int, TextDecode> calls)
        {
            int memberId = Parents.at(receiver);
            var member = N(memberId);
            if (incoming[receiver] != 1 || incoming[memberId] != 1 || member is not
                { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } ||
                member.left != receiver || !is_text(member.name, "decode", c)) return false;
            int callId = Parents.at(memberId);
            var call = N(callId);
            if (incoming[callId] != 1 || call is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } ||
                call.left != memberId) return false;
            int input = call.children, stream = 0;
            if (input != 0)
            {
                if (incoming[input] != 1 || N(input).kind == NodeKind.Spread) return false;
                int options = N(input).next;
                if (options != 0)
                {
                    if (incoming[options] != 1 || N(options) is not
                        { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, children: not 0, next: 0, constant: false } value ||
                        N(value.children) is not { kind: NodeKind.Property, next: 0, left: not 0,
                            right: 0, third: 0, fourth: 0, children: 0, constant: false } property ||
                        !is_text(property.name, "stream", c)) return false;
                    stream = property.left;
                    var flag = N(stream);
                    if (flag.type == 0 || get_type(flag.type, c).kind != TypeKind.Boolean) return false;
                }
            }
            return calls.TryAdd(callId, new(receiver, input, stream));
        }
    }

    void ValidateTextDecoders(Compiler c)
    {
        foreach (var call in TextDecoderCalls.Values)
        {
            if (call.Input == 0 || get_node(call.Input, c).kind == NodeKind.Undefined ||
                typedDecodeInputs.Contains(call.Input) || EmptyTextDecoderInputs.Contains(call.Input))
                continue;
            var token = get_token(get_node(call.Input, c).token, c);
            throw new MlirTypedRejectionException($"Dynamic code is disabled. The TextDecoder input at {token.line}:{token.column} needs typed byte storage.");
        }
    }
}

internal sealed partial class MlirFrontend
{
    const string TextDecoderStorage = MlirCapturePlan.TextDecoderStorage;

    void DeclareTextDecoderHelpers()
    {
        if (captures.TextDecoderConstructions.Count == 0) return;
        module.AppendLine($"  func.func private @__tsnet_new_text_decoder() -> {TextDecoderStorage}");
        module.AppendLine($"  func.func private @__tsnet_decode_bytes({TextDecoderStorage}, {RawByteArray}, i1) -> !tsnet.string");
        module.AppendLine($"  func.func private @__tsnet_decode_view({TextDecoderStorage}, {ByteViewStorage}, i1) -> !tsnet.string");
        module.AppendLine($"  func.func private @__tsnet_decode_empty({TextDecoderStorage}, i1) -> !tsnet.string");
    }

    static void BindTextDecoderHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_new_text_decoder", new("Tsnet.Runtime", "", "TypedTextDecoder", "CreateUtf8"));
        bindings.Add("__tsnet_decode_bytes", new("Tsnet.Runtime", "", "TypedTextDecoder", "DecodeBytes"));
        bindings.Add("__tsnet_decode_view", new("Tsnet.Runtime", "", "TypedTextDecoder", "DecodeView"));
        bindings.Add("__tsnet_decode_empty", new("Tsnet.Runtime", "", "TypedTextDecoder", "DecodeEmpty"));
    }

    sealed partial class Body
    {
        Value DecodeText(MlirCapturePlan.TextDecode call, Node node)
        {
            var decoder = Expect(Expression(call.Receiver), TextDecoderStorage, node);
            bool empty = call.Input == 0 || N(call.Input).kind == NodeKind.Undefined ||
                owner.captures.EmptyTextDecoderInputs.Contains(call.Input);
            if (empty && call.Input != 0 && N(call.Input).left != 0) Expression(N(call.Input).left);
            var input = empty ? default : Expression(call.Input);
            var stream = call.Stream == 0 ? Boolean(false) : Condition(call.Stream);
            if (empty) return Call("__tsnet_decode_empty", "!tsnet.string", decoder, stream);
            return input.Type == ByteViewStorage
                ? Call("__tsnet_decode_view", "!tsnet.string", decoder, input, stream)
                : Call("__tsnet_decode_bytes", "!tsnet.string", decoder, Expect(input, RawByteArray, node), stream);
        }
    }
}
