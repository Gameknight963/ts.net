using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    void DeclareTypedRegExp()
    {
        if (captures.RegExpConstructions.Count == 0) return;
        module.AppendLine("""
          func.func private @__tsnet_regexp_create(!tsnet.string, !tsnet.string) -> !tsnet.regexp
          func.func private @__tsnet_regexp_source(!tsnet.regexp) -> !tsnet.string
          func.func private @__tsnet_regexp_last_index(!tsnet.regexp) -> !tsnet.number
          func.func private @__tsnet_regexp_set_last_index(!tsnet.regexp, !tsnet.number)
          func.func private @__tsnet_regexp_test(!tsnet.regexp, !tsnet.string) -> i1
          func.func private @__tsnet_regexp_exec(!tsnet.regexp, !tsnet.string) -> !tsnet.regexp_match
          func.func private @__tsnet_match_present(!tsnet.regexp_match) -> i1
          func.func private @__tsnet_match_length(!tsnet.regexp_match) -> f64
          func.func private @__tsnet_match_index(!tsnet.regexp_match) -> f64
          func.func private @__tsnet_match_input(!tsnet.regexp_match) -> !tsnet.string
          func.func private @__tsnet_match_capture(!tsnet.regexp_match, !tsnet.number) -> !tsnet.optional_string
          func.func private @__tsnet_match_capture_length(!tsnet.regexp_match, !tsnet.number) -> f64
        """);
    }

    static void BindTypedRegExp(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_regexp_create", new("Tsnet.Runtime", "", "TypedRegExp", "Create"));
        bindings.Add("__tsnet_regexp_source", new("Tsnet.Runtime", "", "TypedRegExp", "Source"));
        bindings.Add("__tsnet_regexp_last_index", new("Tsnet.Runtime", "", "TypedRegExp", "ReadLastIndex"));
        bindings.Add("__tsnet_regexp_set_last_index", new("Tsnet.Runtime", "", "TypedRegExp", "WriteLastIndex"));
        bindings.Add("__tsnet_regexp_test", new("Tsnet.Runtime", "", "TypedRegExp", "Test"));
        bindings.Add("__tsnet_regexp_exec", new("Tsnet.Runtime", "", "TypedRegExp", "Exec"));
        bindings.Add("__tsnet_match_present", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Present"));
        bindings.Add("__tsnet_match_length", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Length"));
        bindings.Add("__tsnet_match_index", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Index"));
        bindings.Add("__tsnet_match_input", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Input"));
        bindings.Add("__tsnet_match_capture", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Capture"));
        bindings.Add("__tsnet_match_capture_length", new("Tsnet.Runtime", "", "TypedRegExpMatch", "CaptureLength"));
    }

    sealed partial class Body
    {
        Value RegExpString(int source, string missing)
        {
            var value = StringOperand(source);
            if (value.Defined == null) return value;
            var fallback = Text(missing);
            return Instruction($"arith.select {value.Defined}, {value.Name}, {fallback.Name} : !tsnet.string", "!tsnet.string");
        }

        Value ConstructTypedRegExp(Node node)
        {
            var pattern = RegExpString(node.children, "");
            var flags = RegExpString(node.children == 0 ? 0 : N(node.children).next, "");
            return Call("__tsnet_regexp_create", MlirCapturePlan.RegExpStorage, pattern, flags);
        }

        Value ReadTypedRegExp(Node node, MlirCapturePlan.RegExpMember member)
        {
            var receiver = Expression(node.left);
            return member == MlirCapturePlan.RegExpMember.Source
                ? Call("__tsnet_regexp_source", "!tsnet.string", receiver)
                : Unpack(Call("__tsnet_regexp_last_index", "!tsnet.number", receiver));
        }

        Value WriteTypedRegExp(Node node)
        {
            var receiver = Expression(N(node.left).left);
            var value = node.right != 0 && N(node.right).kind == NodeKind.Undefined
                ? MissingRegExpIndex(N(node.right)) : Convert(Expression(node.right), "f64", node);
            Effect("__tsnet_regexp_set_last_index", receiver, Pack(value));
            return value;
        }

        Value MissingRegExpIndex(Node source)
        {
            if (source.left != 0) Expression(source.left);
            return Constant(0) with { Defined = Boolean(false).Name };
        }

        Value MatchTypedRegExp(Node node, bool exec)
        {
            var receiver = Expression(N(node.left).left);
            var text = RegExpString(node.children, "undefined");
            return exec ? Call("__tsnet_regexp_exec", MlirCapturePlan.RegExpMatchStorage, receiver, text)
                : Call("__tsnet_regexp_test", "i1", receiver, text);
        }

        Value ReadTypedRegExpMatch(Node node, MlirCapturePlan.RegExpMatchMember member, bool captureLength = false)
        {
            var receiver = Expression(node.left);
            if (member == MlirCapturePlan.RegExpMatchMember.Capture)
            {
                var index = N(node.right).kind == NodeKind.Undefined
                    ? MissingRegExpIndex(N(node.right)) : Convert(Expression(node.right), "f64", node);
                var key = Pack(index);
                return captureLength ? Call("__tsnet_match_capture_length", "f64", receiver, key)
                    : Unpack(Call("__tsnet_match_capture", "!tsnet.optional_string", receiver, key));
            }
            return member switch
            {
                MlirCapturePlan.RegExpMatchMember.Index => Call("__tsnet_match_index", "f64", receiver),
                MlirCapturePlan.RegExpMatchMember.Length => Call("__tsnet_match_length", "f64", receiver),
                _ => Call("__tsnet_match_input", "!tsnet.string", receiver)
            };
        }
    }
}
