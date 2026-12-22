using Tsnet.Mlir;

namespace Tsnet.Compiler;

using static CompilerFunctions;

internal sealed partial class MlirFrontend
{
    void DeclareTypedStringMethods()
    {
        module.AppendLine("""
          func.func private @__tsnet_repeat_text(!tsnet.string, !tsnet.number) -> !tsnet.string
          func.func private @__tsnet_trim_text(!tsnet.string) -> !tsnet.string
          func.func private @__tsnet_trimmed_text_equals(!tsnet.string, !tsnet.string) -> i1
          func.func private @__tsnet_trim_start_text(!tsnet.string) -> !tsnet.string
          func.func private @__tsnet_trim_end_text(!tsnet.string) -> !tsnet.string
          func.func private @__tsnet_lower_text(!tsnet.string) -> !tsnet.string
          func.func private @__tsnet_upper_text(!tsnet.string) -> !tsnet.string
          func.func private @__tsnet_slice_text(!tsnet.string, !tsnet.number, !tsnet.number) -> !tsnet.string
          func.func private @__tsnet_substring_text(!tsnet.string, !tsnet.number, !tsnet.number) -> !tsnet.string
          func.func private @__tsnet_substr_text(!tsnet.string, !tsnet.number, !tsnet.number) -> !tsnet.string
          func.func private @__tsnet_require_nullable_string(!tsnet.optional_string) -> !tsnet.string
          func.func private @__tsnet_read_char_code_at(!tsnet.string, f64) -> f64
          func.func private @__tsnet_read_char_code_at_int(!tsnet.string, i32) -> f64
          func.func private @__tsnet_read_char_code_at_bounded(!tsnet.string, f64) -> f64
          func.func private @__tsnet_read_char_code_at_bounded_int(!tsnet.string, i32) -> f64
          func.func private @__tsnet_read_char_code_at_bounded_i32(!tsnet.string, f64) -> i32
          func.func private @__tsnet_scan_code_unit(!tsnet.string, f64, f64) -> f64
          func.func private @__tsnet_scan_any_code_unit(!tsnet.string, f64, f64, f64, f64) -> f64
          func.func private @__tsnet_read_char(!tsnet.string, !tsnet.number) -> !tsnet.string
          func.func private @__tsnet_read_code_point(!tsnet.string, !tsnet.number) -> !tsnet.number
          func.func private @__tsnet_read_string_index(!tsnet.optional_string, !tsnet.number) -> !tsnet.optional_string
          func.func private @__tsnet_text_index_of(!tsnet.string, !tsnet.string, !tsnet.number) -> f64
          func.func private @__tsnet_text_last_index_of(!tsnet.string, !tsnet.string, !tsnet.number) -> f64
          func.func private @__tsnet_text_includes(!tsnet.string, !tsnet.string, !tsnet.number) -> i1
          func.func private @__tsnet_text_starts_with(!tsnet.string, !tsnet.string, !tsnet.number) -> i1
          func.func private @__tsnet_text_ends_with(!tsnet.string, !tsnet.string, !tsnet.number) -> i1
          func.func private @__tsnet_replace_text(!tsnet.string, !tsnet.string, !tsnet.string) -> !tsnet.string
          func.func private @__tsnet_json_stringify_string(!tsnet.optional_string) -> !tsnet.optional_string
        """);
        if (captures.RegExpConstructions.Count != 0)
            module.AppendLine("""
              func.func private @__tsnet_replace_regexp(!tsnet.string, !tsnet.regexp, !tsnet.string) -> !tsnet.string
              func.func private @__tsnet_replace_global_literal(!tsnet.string, !tsnet.string, !tsnet.string) -> !tsnet.string
            """);
        if (captures.ReplacementCallbacks.Count != 0)
            module.AppendLine("""
              func.func private @__tsnet_replace_regexp_callback(!tsnet.string, !tsnet.regexp, !tsnet.clr_delegate<(!tsnet.optional_string) -> !tsnet.optional_string>) -> !tsnet.string
              func.func private @__tsnet_replace_regexp_offset(!tsnet.string, !tsnet.regexp, !tsnet.clr_delegate<(!tsnet.optional_string, !tsnet.number) -> !tsnet.optional_string>) -> !tsnet.string
              func.func private @__tsnet_replace_regexp_input(!tsnet.string, !tsnet.regexp, !tsnet.clr_delegate<(!tsnet.optional_string, !tsnet.number, !tsnet.optional_string) -> !tsnet.optional_string>) -> !tsnet.string
            """);
        if (captures.StringOrRegExpParameters.Count != 0)
            module.AppendLine("  func.func private @__tsnet_replace_union(!tsnet.string, !tsnet.string_or_regexp, !tsnet.string) -> !tsnet.string");
    }

    static void BindTypedStringMethods(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_repeat_text", new("Tsnet.Runtime", "", "Js", "MlirRepeatText"));
        bindings.Add("__tsnet_trim_text", new("Tsnet.Runtime", "", "Js", "MlirTrimText"));
        bindings.Add("__tsnet_trimmed_text_equals", new("Tsnet.Runtime", "", "Js", "MlirTrimmedTextEquals"));
        bindings.Add("__tsnet_trim_start_text", new("Tsnet.Runtime", "", "Js", "MlirTrimStartText"));
        bindings.Add("__tsnet_trim_end_text", new("Tsnet.Runtime", "", "Js", "MlirTrimEndText"));
        bindings.Add("__tsnet_lower_text", new("Tsnet.Runtime", "", "Js", "MlirLowerText"));
        bindings.Add("__tsnet_upper_text", new("Tsnet.Runtime", "", "Js", "MlirUpperText"));
        bindings.Add("__tsnet_slice_text", new("Tsnet.Runtime", "", "Js", "MlirSliceText"));
        bindings.Add("__tsnet_substring_text", new("Tsnet.Runtime", "", "Js", "MlirSubstringText"));
        bindings.Add("__tsnet_substr_text", new("Tsnet.Runtime", "", "Js", "MlirSubstrText"));
        bindings.Add("__tsnet_require_nullable_string", new("Tsnet.Runtime", "", "Js", "MlirRequireNullableString"));
        bindings.Add("__tsnet_read_char_code_at", new("Tsnet.Runtime", "", "Js", "MlirReadCharCodeAt"));
        bindings.Add("__tsnet_read_char_code_at_int", new("Tsnet.Runtime", "", "Js", "MlirReadCharCodeAtInt"));
        bindings.Add("__tsnet_read_char_code_at_bounded", new("Tsnet.Runtime", "", "Js", "MlirReadCharCodeAtBounded"));
        bindings.Add("__tsnet_read_char_code_at_bounded_int", new("Tsnet.Runtime", "", "Js", "MlirReadCharCodeAtBoundedInt"));
        bindings.Add("__tsnet_read_char_code_at_bounded_i32", new("Tsnet.Runtime", "", "Js", "MlirReadCharCodeAtBoundedInt32"));
        bindings.Add("__tsnet_scan_code_unit", new("Tsnet.Runtime", "", "Js", "MlirScanCodeUnit"));
        bindings.Add("__tsnet_scan_any_code_unit", new("Tsnet.Runtime", "", "Js", "MlirScanAnyCodeUnit"));
        bindings.Add("__tsnet_read_char", new("Tsnet.Runtime", "", "Js", "MlirReadChar"));
        bindings.Add("__tsnet_read_code_point", new("Tsnet.Runtime", "", "Js", "MlirReadCodePoint"));
        bindings.Add("__tsnet_read_string_index", new("Tsnet.Runtime", "", "Js", "MlirReadStringIndex"));
        bindings.Add("__tsnet_text_index_of", new("Tsnet.Runtime", "", "Js", "MlirStringIndexOf"));
        bindings.Add("__tsnet_text_last_index_of", new("Tsnet.Runtime", "", "Js", "MlirStringLastIndexOf"));
        bindings.Add("__tsnet_text_includes", new("Tsnet.Runtime", "", "Js", "MlirStringIncludes"));
        bindings.Add("__tsnet_text_starts_with", new("Tsnet.Runtime", "", "Js", "MlirStringStartsWith"));
        bindings.Add("__tsnet_text_ends_with", new("Tsnet.Runtime", "", "Js", "MlirStringEndsWith"));
        bindings.Add("__tsnet_replace_text", new("Tsnet.Runtime", "", "Js", "MlirReplaceText"));
        bindings.Add("__tsnet_json_stringify_string", new("Tsnet.Runtime", "", "Js", "MlirJsonStringifyString"));
        bindings.Add("__tsnet_replace_regexp", new("Tsnet.Runtime", "", "TypedRegExp", "Replace"));
        bindings.Add("__tsnet_replace_global_literal", new("Tsnet.Runtime", "", "TypedRegExp", "ReplaceGlobalLiteral"));
        bindings.Add("__tsnet_replace_regexp_callback", new("Tsnet.Runtime", "", "TypedRegExp", "ReplaceWithCallback"));
        bindings.Add("__tsnet_replace_regexp_offset", new("Tsnet.Runtime", "", "TypedRegExp", "ReplaceWithOffset"));
        bindings.Add("__tsnet_replace_regexp_input", new("Tsnet.Runtime", "", "TypedRegExp", "ReplaceWithOffsetAndInput"));
        bindings.Add("__tsnet_replace_union", new("Tsnet.Runtime", "", "StringOrRegExp", "Replace"));
    }

    sealed partial class Body
    {
        static string StringTransform(string method) => method switch
        {
            "trim" => "__tsnet_trim_text",
            "trimStart" => "__tsnet_trim_start_text",
            "trimEnd" => "__tsnet_trim_end_text",
            "toLowerCase" => "__tsnet_lower_text",
            "toUpperCase" => "__tsnet_upper_text",
            _ => null
        };

        static string StringSearchHelper(string method) => method switch
        {
            "indexOf" => "__tsnet_text_index_of",
            "lastIndexOf" => "__tsnet_text_last_index_of",
            "includes" => "__tsnet_text_includes",
            "startsWith" => "__tsnet_text_starts_with",
            "endsWith" => "__tsnet_text_ends_with",
            _ => null
        };

        static bool StringSearchReturnsNumber(string method) => method is "indexOf" or "lastIndexOf";

        bool TryTypedOptionalStringMethod(Node node, out Value result)
        {
            result = default;
            if (!owner.NoDynamic || node.constant || node.left == 0 || node.children == 0) return false;
            var property = N(node.children);
            if (property is not { kind: NodeKind.ChainProperty, constant: true, left: 0, next: not 0, fourth: not 0 })
                return false;
            var call = N(property.next);
            var receiverType = N(property.fourth);
            string method = owner.Text(property.name);
            string transform = StringTransform(method), search = StringSearchHelper(method);
            if (transform == null && search == null || call is not { kind: NodeKind.ChainCall, constant: false, next: 0 } ||
                receiverType.type == 0 || get_type(receiverType.type, C).kind != TypeKind.String) return false;

            var receiver = Convert(Expression(node.left), "!tsnet.string", property);
            result = Merge(Defined(receiver), () =>
            {
                if (search != null) return EmitStringSearch(call, receiver, method, search);
                EvaluateIgnoredArguments(call.children);
                return Call(transform, "!tsnet.string", receiver);
            }, () =>
            {
                if (transform != null) return StringOperand(0);
                var missing = StringSearchReturnsNumber(method) ? Constant(0) : Boolean(false);
                return missing with { Defined = Boolean(false).Name };
            }, node);
            return true;
        }

        Value EmitStringSearch(Node call, Value receiver, string method, string helper)
        {
            int search = call.children;
            int position = search == 0 ? 0 : N(search).next;
            var needle = StringOperandOr(search, "undefined");
            Value start;
            if (position == 0 || N(position).kind == NodeKind.Undefined)
                start = OptionalNumberOperand(position, call);
            else
            {
                var source = N(position);
                if (source.kind == NodeKind.Spread)
                    throw RejectTyped(source, "Spread string method arguments require the compatibility path");
                start = Expression(position);
                if (start.Type != "f64" && !start.Missing)
                    throw RejectTyped(source, "This search position requires numeric coercion through the compatibility path");
                start = Convert(start, "f64", source);
            }
            EvaluateIgnoredArguments(position == 0 ? 0 : N(position).next);
            return Call(helper, StringSearchReturnsNumber(method) ? "f64" : "i1", receiver, needle, Pack(start));
        }

        bool TryTypedStringIndex(Node node, out Value result)
        {
            result = default;
            if (!owner.NoDynamic || node is not { left: not 0, right: not 0, third: 0, fourth: 0, children: 0 }) return false;
            var source = N(node.left);
            if (source.kind == NodeKind.Name && owner.captures.ProjectedRegExpSplitBindings.Contains(source.symbol) ||
                source.kind == NodeKind.Call && owner.captures.ProjectedRegExpSplits.Contains(source.children) &&
                    MlirCapturePlan.MethodReceiver(source, "split", C) != 0)
            {
                result = Unpack(Call("__tsnet_split_capture", "!tsnet.optional_string",
                    Expression(node.left), Constant(number(get_token(N(node.right).token, C).text, C))));
                return true;
            }
            if (!HasTypedStringReceiver(node.left)) return false;
            var key = N(node.right);
            if (key.kind != NodeKind.Undefined && (key.type == 0 || get_type(key.type, C).kind != TypeKind.Number) &&
                (key.kind != NodeKind.Name || owner.captures.RegexCallbackScalars.GetValueOrDefault(key.symbol) != "f64" &&
                    !owner.captures.InferredNumericLocals.Contains(key.symbol))) return false;
            var receiver = Pack(Convert(Expression(node.left), "!tsnet.string", node));
            var index = Pack(OptionalNumberOperand(node.right, node));
            result = Unpack(Call("__tsnet_read_string_index", "!tsnet.optional_string", receiver, index));
            return true;
        }

        bool HasTypedStringReceiver(int id, int budget = 48)
        {
            var node = N(id);
            if (owner.IsStringReceiver(node) || IsProjectedPrimitiveString(id) ||
                owner.captures.PlainClasses.Reads.TryGetValue(id, out var field) &&
                    owner.ClrFieldType(field) is ("!tsnet.string" or "!tsnet.optional_string") ||
                owner.captures.IsRegExpStringRead(id)) return true;
            return budget > 0 && node is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                owner.Op(node) == "||" && HasTypedStringReceiver(node.left, budget - 1) &&
                HasTypedStringReceiver(node.right, budget - 1);
        }

        bool TryTypedJsonStringify(Node call, out Value result)
        {
            result = default;
            if (!owner.NoDynamic || call.left == 0 || call.right != 0 || call.third != 0 || call.fourth != 0 ||
                N(call.left) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } target ||
                owner.Text(target.name) != "stringify" ||
                N(target.left) is not { kind: NodeKind.BuiltinNamespace } receiver || owner.Op(receiver) != "JSON" ||
                call.children == 0 || N(call.children) is not { kind: not NodeKind.Spread, next: 0 } source)
                return false;

            var value = source.kind == NodeKind.Undefined ? StringOperand(call.children) : Expression(call.children);
            if (value.Type != "!tsnet.string" || value.Addition != null)
                throw RejectTyped(source, "JSON.stringify needs the compatibility path for this argument");
            result = Unpack(Call("__tsnet_json_stringify_string", "!tsnet.optional_string", Pack(value)));
            return true;
        }

        bool TryTypedStringMethod(int callId, Node call, out Value result)
        {
            result = default;
            if (!owner.NoDynamic || call.left == 0 || call.right != 0 || call.third != 0 || call.fourth != 0)
                return false;
            var target = N(call.left);
            if (target is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                !HasTypedStringReceiver(target.left)) return false;
            string method = owner.Text(target.name);
            bool IsDirectUint32ArrayKey()
            {
                int parent = owner.captures.Parents.at(callId);
                if (N(parent) is not { kind: NodeKind.Index, left: not 0, right: var key } access || key != callId ||
                    N(access.left) is not { kind: NodeKind.Name, symbol: not 0 } array) return false;
                if (owner.captures.TypedArrayBindings.GetValueOrDefault(array.symbol) != MlirCapturePlan.Uint32ArrayStorage)
                    return false;
                int consumerId = owner.captures.Parents.at(parent);
                var consumer = N(consumerId);
                bool HasOperator(Node node, string op) => is_text(get_token(node.token, owner.Source).text, op, owner.Source);
                bool BitwiseOperator(Node node) => HasOperator(node, "|") || HasOperator(node, "&") ||
                    HasOperator(node, "^") || HasOperator(node, "<<") || HasOperator(node, ">>") ||
                    HasOperator(node, ">>>");
                if (consumer.kind == NodeKind.Binary && (consumer.left == parent || consumer.right == parent))
                    return BitwiseOperator(consumer);
                return consumer.kind == NodeKind.Assign && (consumer.left == parent || consumer.right == parent) &&
                    (HasOperator(consumer, "|=") || HasOperator(consumer, "&=") || HasOperator(consumer, "^=") ||
                     HasOperator(consumer, "<<=") || HasOperator(consumer, ">>=") || HasOperator(consumer, ">>>="));
            }
            string transform = StringTransform(method);
            string searchHelper = StringSearchHelper(method);
            if (transform == null && searchHelper == null && method is not ("repeat" or "slice" or "substring" or "substr" or "charAt" or "charCodeAt" or
                "codePointAt" or "replace" or "split"))
                return false;

            var receiver = Convert(Expression(target.left), "!tsnet.string", target);
            if (searchHelper != null)
            {
                if (receiver.Defined != null)
                    Effect("__tsnet_require_property_receiver", Defined(receiver), Literal(target.name));
                result = EmitStringSearch(call, receiver, method, searchHelper);
                return true;
            }
            if (method == "split")
            {
                if (receiver.Defined != null)
                    Effect("__tsnet_require_property_receiver", Defined(receiver), Literal(target.name));
                var (separator, limit) = BoundedArguments(call.children, call, firstIsSeparator: true);
                if (separator.Type == MlirCapturePlan.RegExpStorage &&
                    owner.captures.ProjectedRegExpSplits.Contains(call.children))
                {
                    result = Call("__tsnet_split_first_match", MlirCapturePlan.RegExpMatchStorage, receiver, separator);
                    return true;
                }
                string helper = separator.Type switch
                {
                    MlirCapturePlan.RegExpStorage when owner.captures.WholeMatchSplitSeparators.Contains(call.children) =>
                        "__tsnet_split_regexp_whole_capture",
                    MlirCapturePlan.RegExpStorage => "__tsnet_split_regexp",
                    MlirCapturePlan.StringOrRegExpStorage => "__tsnet_split_union",
                    _ => "__tsnet_split_text"
                };
                result = Call(helper, StringArrayStorage, receiver, separator, limit);
                return true;
            }
            if (method == "replace")
            {
                if (receiver.Defined != null)
                    Effect("__tsnet_require_property_receiver", Defined(receiver), Literal(target.name));
                int search = call.children;
                int template = search == 0 ? 0 : N(search).next;
                // A direct literal has no observable regex identity or lastIndex.
                // Keep constructors, aliased literals, callbacks and extra arguments
                // on the ordinary path.
                var literal = N(search);
                int pattern = literal.children;
                int flags = pattern == 0 ? 0 : N(pattern).next;
                bool directGlobalLiteral = literal is { kind: NodeKind.Construct, regexp_literal: true } &&
                    owner.captures.RegExpConstructions.Contains(search) &&
                    pattern != 0 && N(pattern).kind == NodeKind.String &&
                    flags != 0 && N(flags) is { kind: NodeKind.String, next: 0 } flagText &&
                    owner.Op(flagText) == "g" &&
                    template != 0 && N(template) is { kind: NodeKind.String, next: 0 };
                if (directGlobalLiteral)
                {
                    result = Call("__tsnet_replace_global_literal", "!tsnet.string", receiver,
                        StringOperandOr(pattern, ""), StringOperandOr(template, ""));
                    return true;
                }
                var needle = StringOperandOr(search, "undefined", allowRegExpSearch: true);
                bool hasCallback = owner.captures.ReplacementCallbacks.TryGetValue(template, out var callback);
                Value replacement;
                if (hasCallback)
                {
                    if (needle.Type != MlirCapturePlan.RegExpStorage)
                        throw RejectTyped(N(search), "This replacement callback requires a typed RegExp");
                    Value? state = owner.captures.PlainClasses.ClosureMethods.TryGetValue(callback.symbol, out var closure)
                        ? ConstructClosureObject(N(template), closure) : null;
                    replacement = N(template).kind == NodeKind.Name
                        ? Expression(template) : CreateTypedCallback(callback, state);
                }
                else replacement = StringOperandOr(template, "undefined");
                for (int id = template == 0 ? 0 : N(template).next; id != 0; id = N(id).next)
                {
                    var extra = N(id);
                    if (extra.kind == NodeKind.Spread)
                        throw RejectTyped(extra, "Spread string method arguments require the compatibility path");
                    int expression = extra.kind == NodeKind.Undefined ? extra.left : id;
                    if (expression != 0) Expression(expression);
                }
                string helper = hasCallback ? owner.Parameters(callback).Count() switch
                {
                    2 => "__tsnet_replace_regexp_offset",
                    3 => "__tsnet_replace_regexp_input",
                    _ => "__tsnet_replace_regexp_callback"
                } : needle.Type switch
                {
                    MlirCapturePlan.RegExpStorage => "__tsnet_replace_regexp",
                    MlirCapturePlan.StringOrRegExpStorage => "__tsnet_replace_union",
                    _ => "__tsnet_replace_text"
                };
                result = Call(helper, "!tsnet.string", receiver, needle, replacement);
                return true;
            }
            if (receiver.Defined != null)
            {
                if (method is "substring" or "substr" or "charAt" or "codePointAt" || transform != null)
                    Effect("__tsnet_require_property_receiver", Defined(receiver), Literal(target.name));
                else receiver = Call("__tsnet_require_string", "!tsnet.string", receiver, Defined(receiver));
            }

            int arity = transform != null ? 0 : method is "slice" or "substring" or "substr" ? 2 : 1;
            var arguments = new List<Value>(arity);
            bool charCode = method == "charCodeAt";
            Value Missing() => charCode ? Constant(0) : Pack(Constant(0) with { Defined = Boolean(false).Name });
            for (int id = call.children, position = 0; id != 0; id = N(id).next, position++)
            {
                var source = N(id);
                if (source.kind == NodeKind.Spread)
                    throw RejectTyped(source, "Spread string method arguments require the compatibility path");
                if (source.kind == NodeKind.Undefined)
                {
                    if (source.left != 0) Expression(source.left);
                    if (position < arity) arguments.Add(Missing());
                    continue;
                }
                var value = Expression(id);
                if (position >= arity) continue;
                if (value.Type != "f64" && !value.Missing)
                    throw RejectTyped(source, "String method arguments require numeric values");
                var number = Convert(value, "f64", source);
                arguments.Add(charCode ? NumericValue(number, source) : Pack(number));
            }
            while (arguments.Count < arity) arguments.Add(Missing());
            result = method switch
            {
                _ when transform != null => Call(transform, "!tsnet.string", receiver),
                "repeat" => Call("__tsnet_repeat_text", "!tsnet.string", receiver, arguments[0]),
                "slice" => Call("__tsnet_slice_text", "!tsnet.string", receiver, arguments[0], arguments[1]),
                "substring" => Call("__tsnet_substring_text", "!tsnet.string", receiver, arguments[0], arguments[1]),
                "substr" => Call("__tsnet_substr_text", "!tsnet.string", receiver, arguments[0], arguments[1]),
                "charAt" => Call("__tsnet_read_char", "!tsnet.string", receiver, arguments[0]),
                "codePointAt" => Unpack(Call("__tsnet_read_code_point", "!tsnet.number", receiver, arguments[0])),
                _ when arguments[0].Defined == null && owner.captures.BoundedCharCodeCalls.Contains(callId) &&
                    IsDirectUint32ArrayKey() =>
                    FromInt32(Call("__tsnet_read_char_code_at_bounded_i32", "i32", receiver, arguments[0]),
                        unsigned: false),
                _ when arguments[0].Defined == null && owner.captures.BoundedCharCodeCalls.Contains(callId) =>
                    arguments[0].Int32Source != null
                        ? Call("__tsnet_read_char_code_at_bounded_int", "f64", receiver,
                            new(arguments[0].Int32Source, "i32"))
                        : Call("__tsnet_read_char_code_at_bounded", "f64", receiver, arguments[0]),
                _ => arguments[0].Defined == null && arguments[0].Int32Source != null
                    ? Call("__tsnet_read_char_code_at_int", "f64", receiver, new(arguments[0].Int32Source, "i32"))
                    : Call("__tsnet_read_char_code_at", "f64", receiver, arguments[0])
            };
            return true;
        }

        Value StringOperandOr(int id, string missing, bool allowRegExpSearch = false)
        {
            if (id == 0) return Text(missing);
            if (allowRegExpSearch && TrySharedRegExpOperand(id, out var literal)) return literal;
            var source = N(id);
            if (source.kind == NodeKind.Spread)
                throw RejectTyped(source, "Spread string arguments require the compatibility path");
            if (source.kind == NodeKind.Undefined)
            {
                if (source.left != 0) Expression(source.left);
                return Text(missing);
            }
            var argument = Expression(id);
            if (allowRegExpSearch && argument.Type is MlirCapturePlan.RegExpStorage or MlirCapturePlan.StringOrRegExpStorage)
                return argument;
            if (argument.Addition is {} addition)
                return Merge(addition.IsString, () => Concat(addition.Left, addition.Right, addition.Source),
                    () => Text("NaN"), source);
            if (argument.Type != "!tsnet.string" && !argument.Missing)
                throw RejectTyped(source, "This argument needs string coercion through the compatibility path");
            var value = Convert(argument, "!tsnet.string", source);
            if (value.Defined == null) return value;
            var fallback = Text(missing);
            return Instruction($"arith.select {value.Defined}, {value.Name}, {fallback.Name} : !tsnet.string", "!tsnet.string");
        }
    }
}
