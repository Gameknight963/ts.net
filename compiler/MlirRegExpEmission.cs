using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    void DeclareTypedRegExp()
    {
        if (captures.RegExpConstructions.Count == 0) return;
        module.AppendLine("""
          func.func private @__tsnet_regexp_create(!tsnet.string, !tsnet.string) -> !tsnet.regexp
          func.func private @__tsnet_regexp_shared_plain_literal(!tsnet.string) -> !tsnet.regexp
          func.func private @__tsnet_regexp_source(!tsnet.regexp) -> !tsnet.string
          func.func private @__tsnet_regexp_present(!tsnet.regexp) -> i1
          func.func private @__tsnet_regexp_last_index(!tsnet.regexp) -> !tsnet.number
          func.func private @__tsnet_regexp_set_last_index(!tsnet.regexp, !tsnet.number)
          func.func private @__tsnet_regexp_test(!tsnet.regexp, !tsnet.string) -> i1
          func.func private @__tsnet_regexp_test_unavailable() -> i1
          func.func private @__tsnet_regexp_exec(!tsnet.regexp, !tsnet.string) -> !tsnet.regexp_match
          func.func private @__tsnet_regexp_global_match(!tsnet.regexp, !tsnet.string) -> !tsnet.string_array
          func.func private @__tsnet_regexp_search(!tsnet.regexp, !tsnet.string) -> f64
          func.func private @__tsnet_match_missing() -> !tsnet.regexp_match
          func.func private @__tsnet_match_present(!tsnet.regexp_match) -> i1
          func.func private @__tsnet_match_require_iterable(!tsnet.regexp_match)
          func.func private @__tsnet_match_require_capture_write(!tsnet.regexp_match)
          func.func private @__tsnet_match_require_numbered_capture_write(!tsnet.regexp_match, f64)
          func.func private @__tsnet_match_length(!tsnet.regexp_match) -> f64
          func.func private @__tsnet_match_index(!tsnet.regexp_match) -> f64
          func.func private @__tsnet_match_input(!tsnet.regexp_match) -> !tsnet.string
          func.func private @__tsnet_match_capture(!tsnet.regexp_match, !tsnet.number) -> !tsnet.optional_string
          func.func private @__tsnet_match_capture_length(!tsnet.regexp_match, !tsnet.number) -> f64
          func.func private @__tsnet_split_first_match(!tsnet.string, !tsnet.regexp) -> !tsnet.regexp_match
          func.func private @__tsnet_split_capture(!tsnet.regexp_match, f64) -> !tsnet.optional_string
        """);
        if (captures.RegExpArrayLiterals.Count != 0)
            module.AppendLine("""
              func.func private @__tsnet_regexp_array_create(i32) -> !tsnet.regexp_array
              func.func private @__tsnet_regexp_array_length(!tsnet.regexp_array) -> f64
              func.func private @__tsnet_regexp_array_read(!tsnet.regexp_array, !tsnet.number) -> !tsnet.regexp
              func.func private @__tsnet_regexp_array_write(!tsnet.regexp_array, !tsnet.number, !tsnet.regexp)
            """);
        if (captures.StringOrRegExpParameters.Count != 0)
            module.AppendLine("""
              func.func private @__tsnet_union_string(!tsnet.string) -> !tsnet.string_or_regexp
              func.func private @__tsnet_union_regexp(!tsnet.regexp) -> !tsnet.string_or_regexp
              func.func private @__tsnet_union_typeof(!tsnet.string_or_regexp) -> !tsnet.string
              func.func private @__tsnet_union_as_string(!tsnet.string_or_regexp) -> !tsnet.string
              func.func private @__tsnet_union_as_regexp(!tsnet.string_or_regexp) -> !tsnet.regexp
            """);
    }

    static void BindTypedRegExp(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_regexp_create", new("Tsnet.Runtime", "", "TypedRegExp", "Create"));
        bindings.Add("__tsnet_regexp_shared_plain_literal", new("Tsnet.Runtime", "", "TypedRegExp", "SharedPlainLiteral"));
        bindings.Add("__tsnet_regexp_source", new("Tsnet.Runtime", "", "TypedRegExp", "Source"));
        bindings.Add("__tsnet_regexp_present", new("Tsnet.Runtime", "", "TypedRegExp", "Present"));
        bindings.Add("__tsnet_regexp_array_create", new("Tsnet.Runtime", "", "TypedRegExpArray", "Create"));
        bindings.Add("__tsnet_regexp_array_length", new("Tsnet.Runtime", "", "TypedRegExpArray", "Length"));
        bindings.Add("__tsnet_regexp_array_read", new("Tsnet.Runtime", "", "TypedRegExpArray", "Read"));
        bindings.Add("__tsnet_regexp_array_write", new("Tsnet.Runtime", "", "TypedRegExpArray", "Write"));
        bindings.Add("__tsnet_regexp_last_index", new("Tsnet.Runtime", "", "TypedRegExp", "ReadLastIndex"));
        bindings.Add("__tsnet_regexp_set_last_index", new("Tsnet.Runtime", "", "TypedRegExp", "WriteLastIndex"));
        bindings.Add("__tsnet_regexp_test", new("Tsnet.Runtime", "", "TypedRegExp", "Test"));
        bindings.Add("__tsnet_regexp_test_unavailable", new("Tsnet.Runtime", "", "TypedRegExp", "TestUnavailable"));
        bindings.Add("__tsnet_regexp_exec", new("Tsnet.Runtime", "", "TypedRegExp", "Exec"));
        bindings.Add("__tsnet_regexp_global_match", new("Tsnet.Runtime", "", "TypedRegExp", "GlobalMatch"));
        bindings.Add("__tsnet_regexp_search", new("Tsnet.Runtime", "", "TypedRegExp", "Search"));
        bindings.Add("__tsnet_match_missing", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Missing"));
        bindings.Add("__tsnet_match_present", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Present"));
        bindings.Add("__tsnet_match_require_iterable", new("Tsnet.Runtime", "", "TypedRegExpMatch", "RequireIterable"));
        bindings.Add("__tsnet_match_require_capture_write", new("Tsnet.Runtime", "", "TypedRegExpMatch", "RequireWholeCaptureWrite"));
        bindings.Add("__tsnet_match_require_numbered_capture_write", new("Tsnet.Runtime", "", "TypedRegExpMatch", "RequireCaptureWrite"));
        bindings.Add("__tsnet_match_length", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Length"));
        bindings.Add("__tsnet_match_index", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Index"));
        bindings.Add("__tsnet_match_input", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Input"));
        bindings.Add("__tsnet_match_capture", new("Tsnet.Runtime", "", "TypedRegExpMatch", "Capture"));
        bindings.Add("__tsnet_match_capture_length", new("Tsnet.Runtime", "", "TypedRegExpMatch", "CaptureLength"));
        bindings.Add("__tsnet_split_first_match", new("Tsnet.Runtime", "", "TypedRegExp", "SplitFirstMatch"));
        bindings.Add("__tsnet_split_capture", new("Tsnet.Runtime", "", "TypedRegExpMatch", "SplitCapture"));
        bindings.Add("__tsnet_union_string", new("Tsnet.Runtime", "", "StringOrRegExp", "FromString"));
        bindings.Add("__tsnet_union_regexp", new("Tsnet.Runtime", "", "StringOrRegExp", "FromRegExp"));
        bindings.Add("__tsnet_union_typeof", new("Tsnet.Runtime", "", "StringOrRegExp", "TypeOf"));
        bindings.Add("__tsnet_union_as_string", new("Tsnet.Runtime", "", "StringOrRegExp", "AsString"));
        bindings.Add("__tsnet_union_as_regexp", new("Tsnet.Runtime", "", "StringOrRegExp", "AsRegExp"));
    }

    sealed partial class Body
    {
        Value RegExpArrayLiteral(Node node)
        {
            int length = 0;
            for (int id = node.children; id != 0; id = N(id).next) length++;
            var array = Call("__tsnet_regexp_array_create", RegExpArrayStorage, Integer(length));
            int index = 0;
            for (int id = node.children; id != 0; id = N(id).next, index++)
                if (N(id) is not { kind: NodeKind.Undefined, constant: true, left: 0 })
                    Effect("__tsnet_regexp_array_write", array, Pack(Constant(index)), Expression(id));
            return array;
        }

        Value RegExpPresent(Value regex) => Call("__tsnet_regexp_present", "i1", regex);

        void RequireRegExpReceiver(int id, Value regex, Node member, bool write = false)
        {
            if (!owner.captures.MissingRegExpValues.Contains(id)) return;
            Effect(write ? "__tsnet_require_field_receiver" : "__tsnet_require_property_receiver",
                RegExpPresent(regex), Literal(member.name));
        }

        Value PackStringOrRegExp(Value argument, Node call)
        {
            const string union = MlirCapturePlan.StringOrRegExpStorage;
            if (argument.Type == MlirCapturePlan.RegExpStorage)
                return Call("__tsnet_union_regexp", union, argument);
            if (argument.Type != "!tsnet.string" && argument.Addition == null)
                throw RejectTyped(call, "The call needs a string or a proven regex");
            var text = Convert(argument, "!tsnet.string", call);
            if (text.Defined != null) text = ProveString(text, Defined(text));
            return Call("__tsnet_union_string", union, text);
        }

        Value ConstructTypedRegExp(Node node)
        {
            var pattern = StringOperandOr(node.children, "");
            var flags = StringOperandOr(node.children == 0 ? 0 : N(node.children).next, "");
            return Call("__tsnet_regexp_create", MlirCapturePlan.RegExpStorage, pattern, flags);
        }

        bool TrySharedRegExpOperand(int id, out Value value)
        {
            value = default;
            if (!owner.NoDynamic || !owner.captures.RegExpConstructions.Contains(id)) return false;
            int pattern = N(id).children;
            if (pattern == 0 || N(pattern) is not { kind: NodeKind.String } text) return false;
            if (text.next != 0 && (N(text.next) is not { kind: NodeKind.String, next: 0 } flags ||
                text_size(get_token(flags.token, C).text, C) != 0)) return false;

            value = Call("__tsnet_regexp_shared_plain_literal", MlirCapturePlan.RegExpStorage, StringOperandOr(pattern, ""));
            return true;
        }

        Value ReadTypedRegExp(Node node, MlirCapturePlan.RegExpMember member)
        {
            var receiver = Expression(node.left);
            RequireRegExpReceiver(node.left, receiver, node);
            return member == MlirCapturePlan.RegExpMember.Source
                ? Call("__tsnet_regexp_source", "!tsnet.string", receiver)
                : Unpack(Call("__tsnet_regexp_last_index", "!tsnet.number", receiver));
        }

        Value WriteTypedRegExp(Node node)
        {
            var member = N(node.left);
            var receiver = Expression(member.left);
            var value = node.right != 0 && N(node.right).kind == NodeKind.Undefined
                ? MissingRegExpIndex(N(node.right)) : Convert(Expression(node.right), "f64", node);
            RequireRegExpReceiver(member.left, receiver, member, write: true);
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
            var member = N(node.left);
            var receiver = TrySharedRegExpOperand(member.left, out var literal) ? literal : Expression(member.left);
            RequireRegExpReceiver(member.left, receiver, member);
            return InvokeTypedRegExp(receiver, node, exec);
        }

        Value InvokeTypedRegExp(Value receiver, Node node, bool exec)
        {
            var text = StringOperandOr(node.children, "undefined");
            return exec ? Call("__tsnet_regexp_exec", MlirCapturePlan.RegExpMatchStorage, receiver, text)
                : Call("__tsnet_regexp_test", "i1", receiver, text);
        }

        Value MatchVariantRegExp(Node node, MlirPlainClasses.RecordVariantRead plan, bool exec) =>
            WithRecordVariantField(N(N(node.left).left), plan, (record, field) =>
            {
                if (field.Storage == MlirCapturePlan.RegExpStorage)
                    return InvokeTypedRegExp(ReadClrField(record, field), node, exec);
                if (!exec)
                    RequireRecordReceiver(ReadClrField(record, field), N(node.left).name);
                DiscardExpression(node.children);
                return exec ? Call("__tsnet_match_missing", MlirCapturePlan.RegExpMatchStorage)
                    : Call("__tsnet_regexp_test_unavailable", "i1");
            });

        Value MatchStringRegExp(Node node, bool exec)
        {
            var (regex, text) = StringRegExpOperands(node);
            return exec ? Call("__tsnet_regexp_exec", MlirCapturePlan.RegExpMatchStorage, regex, text)
                : Call("__tsnet_regexp_test", "i1", regex, text);
        }

        Value MatchGlobalStringRegExp(Node node)
        {
            var (regex, text) = StringRegExpOperands(node);
            return Call("__tsnet_regexp_global_match", MlirCapturePlan.StringArrayStorage, regex, text);
        }

        Value SearchStringRegExp(Node node)
        {
            var (regex, text) = StringRegExpOperands(node);
            return Call("__tsnet_regexp_search", "f64", regex, text);
        }

        (Value Regex, Value Text) StringRegExpOperands(Node node)
        {
            var member = N(node.left);
            var text = Convert(Expression(member.left), "!tsnet.string", member);
            if (text.Defined != null)
                Effect("__tsnet_require_property_receiver", Defined(text), Literal(member.name));
            var regex = TrySharedRegExpOperand(node.children, out var literal) ? literal : Expression(node.children);
            return (regex, text);
        }

        void BindRegExpMatchPattern(Node pattern)
        {
            var match = Expression(pattern.left);
            Effect("__tsnet_match_require_iterable", match);
            int index = 0;
            for (int child = pattern.children; child != 0; child = N(child).next, index++)
            {
                var binding = N(child);
                if (binding.kind == NodeKind.Undefined) continue;
                var value = Unpack(Call("__tsnet_match_capture", "!tsnet.optional_string", match, Pack(Constant(index))));
                if (binding.left != 0)
                    value = Merge(Defined(value), () => value with { Defined = null },
                        () => StringOperand(binding.left), binding);
                Store(binding.symbol, value, initialize: true);
                initialized.Add(binding.symbol);
            }
        }

        void AllocateRegExpCaptureOverrides(int symbol)
        {
            if (!owner.captures.MutableRegExpCaptures.TryGetValue(symbol, out var indices)) return;
            foreach (uint index in indices)
            {
                Line($"%capture_written_{symbol}_{index} = \"tsnet.local\"() : () -> memref<1xi1>");
                Line($"%capture_override_{symbol}_{index} = \"tsnet.local\"() : () -> memref<1x!tsnet.string>");
                Line($"%capture_defined_{symbol}_{index} = \"tsnet.local\"() : () -> memref<1xi1>");
            }
        }

        void ResetRegExpCaptureOverrides(int symbol)
        {
            if (!owner.captures.MutableRegExpCaptures.TryGetValue(symbol, out var indices)) return;
            var cleared = Boolean(false);
            var empty = Text("");
            foreach (uint index in indices)
            {
                Line($"memref.store {cleared.Name}, %capture_written_{symbol}_{index}[%zero_index] : memref<1xi1>");
                Line($"memref.store {empty.Name}, %capture_override_{symbol}_{index}[%zero_index] : memref<1x!tsnet.string>");
                Line($"memref.store {cleared.Name}, %capture_defined_{symbol}_{index}[%zero_index] : memref<1xi1>");
            }
        }

        Value WriteRegExpCapture(Node assignment, uint index)
        {
            var target = N(assignment.left);
            var receiver = Expression(target.left);
            int symbol = N(target.left).symbol;
            var value = N(assignment.right).kind == NodeKind.Undefined
                ? StringOperand(assignment.right) : Expression(assignment.right);
            if (value.Addition != null) value = Convert(value, "!tsnet.string", assignment);
            if (value.Type != "!tsnet.string")
                throw RejectTyped(assignment, "A typed capture needs a string or undefined");
            if (index == 0) Effect("__tsnet_match_require_capture_write", receiver);
            else Effect("__tsnet_match_require_numbered_capture_write", receiver, Constant(index));
            Line($"memref.store {value.Name}, %capture_override_{symbol}_{index}[%zero_index] : memref<1x!tsnet.string>");
            Line($"memref.store {Defined(value).Name}, %capture_defined_{symbol}_{index}[%zero_index] : memref<1xi1>");
            Line($"memref.store {Boolean(true).Name}, %capture_written_{symbol}_{index}[%zero_index] : memref<1xi1>");
            return value;
        }

        Value ReadTypedRegExpMatch(Node node, MlirCapturePlan.RegExpMatchMember member, bool captureLength = false)
        {
            var receiver = Expression(node.left);
            if (member == MlirCapturePlan.RegExpMatchMember.OptionalCapture)
                return Merge(Call("__tsnet_match_present", "i1", receiver),
                    () => ReadCapture(N(node.children).right), () => StringOperand(0), node);
            if (member == MlirCapturePlan.RegExpMatchMember.Capture) return ReadCapture(node.right);
            return member switch
            {
                MlirCapturePlan.RegExpMatchMember.Index => Call("__tsnet_match_index", "f64", receiver),
                MlirCapturePlan.RegExpMatchMember.Length => ReadLength(),
                _ => Call("__tsnet_match_input", "!tsnet.string", receiver)
            };

            Value ReadCapture(int keyId)
            {
                int symbol = N(node.left).symbol;
                if (MlirCapturePlan.RegExpCaptureIndex(keyId, C) is uint index &&
                    CaptureOverrides(symbol).Contains(index))
                {
                    return Merge(CaptureWritten(symbol, index), () => ReadOverride(index), ReadOriginal, node);
                }
                return ReadOriginal();

                Value ReadOverride(uint index)
                {
                    var value = CaptureOverride(symbol, index);
                    return captureLength ? StringLength(value) : value;
                }

                Value ReadOriginal()
                {
                    var index = N(keyId).kind == NodeKind.Undefined
                        ? MissingRegExpIndex(N(keyId)) : Convert(Expression(keyId), "f64", node);
                    var key = Pack(index);
                    return captureLength ? Call("__tsnet_match_capture_length", "f64", receiver, key)
                        : Unpack(Call("__tsnet_match_capture", "!tsnet.optional_string", receiver, key));
                }
            }

            Value ReadLength()
            {
                var length = Call("__tsnet_match_length", "f64", receiver);
                int symbol = N(node.left).symbol;
                foreach (uint index in CaptureOverrides(symbol))
                {
                    if (index == 0) continue;
                    var extent = Constant((double)index + 1);
                    var larger = Instruction($"arith.cmpf olt, {length.Name}, {extent.Name} : f64", "i1");
                    var written = CaptureWritten(symbol, index);
                    var extend = Instruction($"arith.andi {larger.Name}, {written.Name} : i1", "i1");
                    length = Instruction($"arith.select {extend.Name}, {extent.Name}, {length.Name} : f64", "f64");
                }
                return length;
            }
        }

        uint[] CaptureOverrides(int symbol) => owner.captures.MutableRegExpCaptures.GetValueOrDefault(symbol) ??
            owner.captures.ForwardedRegExpCaptures.GetValueOrDefault(symbol) ?? [];

        Value CaptureWritten(int symbol, uint index) => owner.captures.ForwardedRegExpCaptures.ContainsKey(symbol)
            ? new($"%arg_capture_written_{symbol}_{index}", "i1")
            : Instruction($"memref.load %capture_written_{symbol}_{index}[%zero_index] : memref<1xi1>", "i1");

        Value CaptureOverride(int symbol, uint index)
        {
            if (owner.captures.ForwardedRegExpCaptures.ContainsKey(symbol))
                return new($"%arg_capture_text_{symbol}_{index}", "!tsnet.string", Defined: $"%arg_capture_defined_{symbol}_{index}");
            var value = Instruction(
                $"memref.load %capture_override_{symbol}_{index}[%zero_index] : memref<1x!tsnet.string>", "!tsnet.string");
            return value with
            {
                Defined = Instruction($"memref.load %capture_defined_{symbol}_{index}[%zero_index] : memref<1xi1>", "i1").Name,
            };
        }

        IEnumerable<string> RegExpCaptureParameters(Node function)
        {
            if (owner.captures.ForwardedRegExpCaptures.Count == 0) yield break;
            foreach (var parameter in owner.SourceParameters(function))
            {
                int symbol = parameter.symbol;
                if (!owner.captures.ForwardedRegExpCaptures.TryGetValue(symbol, out var indices)) continue;
                foreach (uint index in indices)
                {
                    yield return $"%arg_capture_written_{symbol}_{index}: i1";
                    yield return $"%arg_capture_text_{symbol}_{index}: !tsnet.string";
                    yield return $"%arg_capture_defined_{symbol}_{index}: i1";
                }
            }
        }

        void AppendRegExpCaptureArguments(Node[] parameters, List<int> inputIds, List<Value> arguments)
        {
            if (owner.captures.ForwardedRegExpCaptures.Count == 0) return;
            for (int position = 0; position < parameters.Length; position++)
            {
                if (!owner.captures.ForwardedRegExpCaptures.TryGetValue(parameters[position].symbol, out var indices)) continue;
                var actual = N(inputIds[position]);
                int symbol = actual.kind == NodeKind.Name ? actual.symbol : 0;
                var available = CaptureOverrides(symbol);
                foreach (uint index in indices)
                {
                    bool hasSlot = available.Contains(index);
                    var value = hasSlot ? CaptureOverride(symbol, index) : StringOperand(0);
                    arguments.Add(hasSlot ? CaptureWritten(symbol, index) : Boolean(false));
                    arguments.Add(value with { Defined = null });
                    arguments.Add(Defined(value));
                }
            }
        }
    }
}
