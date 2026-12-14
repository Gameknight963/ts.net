using Tsnet.Mlir;

namespace Tsnet.Compiler;

using static CompilerFunctions;

internal sealed partial class MlirFrontend
{
    void DeclareStringArrays()
    {
        if (!NoDynamic) return;
        module.AppendLine("""
          func.func private @__tsnet_new_string_array(!tsnet.number) -> !tsnet.string_array
          func.func private @__tsnet_spread_string_array(!tsnet.optional_string) -> !tsnet.string_array
          func.func private @__tsnet_missing_string_array() -> !tsnet.string_array
          func.func private @__tsnet_string_array_is_missing(!tsnet.string_array) -> i1
          func.func private @__tsnet_split_text(!tsnet.string, !tsnet.optional_string, !tsnet.number) -> !tsnet.string_array
          func.func private @__tsnet_split_regexp(!tsnet.string, !tsnet.regexp, !tsnet.number) -> !tsnet.string_array
          func.func private @__tsnet_split_regexp_whole_capture(!tsnet.string, !tsnet.regexp, !tsnet.number) -> !tsnet.string_array
          func.func private @__tsnet_split_union(!tsnet.string, !tsnet.string_or_regexp, !tsnet.number) -> !tsnet.string_array
          func.func private @__tsnet_slice_string_array(!tsnet.string_array, !tsnet.number, !tsnet.number) -> !tsnet.string_array
          func.func private @__tsnet_at_string_array(!tsnet.string_array, !tsnet.number) -> !tsnet.optional_string
          func.func private @__tsnet_includes_string_array(!tsnet.string_array, !tsnet.optional_string, !tsnet.number) -> i1
          func.func private @__tsnet_shift_string_array(!tsnet.string_array) -> !tsnet.optional_string
          func.func private @__tsnet_splice_string_array_tail(!tsnet.string_array, !tsnet.number, i1) -> !tsnet.string_array
          func.func private @__tsnet_string_array_length(!tsnet.string_array) -> f64
          func.func private @__tsnet_set_string_array_length(!tsnet.string_array, f64)
          func.func private @__tsnet_read_string_array(!tsnet.string_array, !tsnet.number) -> !tsnet.optional_string
          func.func private @__tsnet_write_string_array(!tsnet.string_array, !tsnet.number, !tsnet.optional_string)
          func.func private @__tsnet_push_string_array(!tsnet.string_array, !tsnet.optional_string) -> f64
          func.func private @__tsnet_try_append_string_range(!tsnet.string_array, !tsnet.string_array, f64, f64) -> i1
          func.func private @__tsnet_try_append_nonempty_string_range(!tsnet.string_array, !tsnet.string_array, f64, f64) -> i1
          func.func private @__tsnet_pop_string_array(!tsnet.string_array) -> !tsnet.optional_string
          func.func private @__tsnet_join_string_array(!tsnet.string_array, !tsnet.string) -> !tsnet.string
          func.func private @__tsnet_require_string_array(!tsnet.string_array, !tsnet.string) -> !tsnet.string_array
          func.func private @__tsnet_require_string_array_index(!tsnet.string_array, !tsnet.number) -> !tsnet.string_array
          func.func private @__tsnet_require_string_array_iterable(!tsnet.string_array) -> !tsnet.string_array
          func.func private @__tsnet_string_array_iteration_length(!tsnet.string_array) -> i32
          func.func private @__tsnet_read_string_array_iteration(!tsnet.string_array, i32) -> !tsnet.optional_string
          func.func private @__tsnet_write_string_array_iteration(!tsnet.string_array, i32, !tsnet.string)
        """);
    }

    static void BindStringArrays(Dictionary<string, MlirExternalBinding> bindings)
    {
        foreach (var (symbol, method) in new (string, string)[]
        {
            ("new_string_array", "Create"), ("spread_string_array", "SpreadText"),
            ("missing_string_array", "Missing"), ("string_array_is_missing", "IsMissing"),
            ("split_text", "Split"), ("slice_string_array", "Slice"),
            ("at_string_array", "At"), ("includes_string_array", "Includes"),
            ("shift_string_array", "Shift"), ("splice_string_array_tail", "SpliceTail"),
            ("string_array_length", "Length"), ("set_string_array_length", "SetLength"), ("read_string_array", "Read"),
            ("write_string_array", "Write"), ("push_string_array", "Push"), ("pop_string_array", "Pop"),
            ("try_append_string_range", "TryAppendRange"),
            ("try_append_nonempty_string_range", "TryAppendNonEmptyRange"),
            ("join_string_array", "Join"), ("require_string_array", "RequireReceiver"),
            ("require_string_array_index", "RequireIndexReceiver"), ("require_string_array_iterable", "RequireIterable"),
            ("string_array_iteration_length", "IterationLength"), ("read_string_array_iteration", "ReadIterationElement"),
            ("write_string_array_iteration", "WriteIterationElement")
        })
            bindings.Add($"__tsnet_{symbol}", new("Tsnet.Runtime", "", "TypedStringArray", method));
        bindings.Add("__tsnet_split_regexp", new("Tsnet.Runtime", "", "TypedRegExp", "Split"));
        bindings.Add("__tsnet_split_regexp_whole_capture", new("Tsnet.Runtime", "", "TypedRegExp", "SplitWithWholeCapture"));
        bindings.Add("__tsnet_split_union", new("Tsnet.Runtime", "", "StringOrRegExp", "Split"));
    }

    sealed partial class Body
    {
        bool CanBeMissingStringRow(Value value, int source) => value.Type == StringArrayStorage &&
            (owner.captures.StringRowReads.Contains(source) ||
                owner.captures.NullableStringRowBindings.Contains(N(source).symbol));

        Value CheckStringRow(Value value, int source, string property) => CanBeMissingStringRow(value, source)
            ? Call("__tsnet_require_string_array", StringArrayStorage, value, Text(property)) : value;

        bool IsStringArrayConstruction(int id, Node node) => owner.captures.StringArrayConstructions.Contains(id) ||
            owner.NoDynamic && node.kind is (NodeKind.Construct or NodeKind.Call) &&
            node.left != 0 && N(node.left) is { kind: NodeKind.BuiltinNamespace } target && owner.Op(target) == "Array" &&
            MlirCapturePlan.HasStringArrayElements(node, C) && MlirCapturePlan.StringArrayArguments(node.children, C);

        Value StringOperand(int id, bool allowRegExp = false)
        {
            if (allowRegExp && TrySharedRegExpOperand(id, out var literal)) return literal;
            if (id != 0)
            {
                var source = N(id);
                if (source.kind != NodeKind.Undefined)
                {
                    var value = Expression(id);
                    if (allowRegExp && value.Type is MlirCapturePlan.RegExpStorage or MlirCapturePlan.StringOrRegExpStorage)
                        return value;
                    return Convert(value, "!tsnet.string", source);
                }
                if (source.left != 0) Expression(source.left);
            }
            return Text("") with { Defined = Boolean(false).Name };
        }

        (Value First, Value Second) BoundedArguments(int first, Node call, bool firstIsSeparator = false, bool exactNumbers = false)
        {
            int second = first == 0 ? 0 : N(first).next;
            for (int id = first; id != 0; id = N(id).next)
                if (N(id).kind == NodeKind.Spread)
                    throw RejectTyped(N(id), "Spread arguments require the compatibility path");
            var firstValue = firstIsSeparator ? StringOperand(first, allowRegExp: true) : OptionalNumberOperand(first, call, exactNumbers);
            if (Paired(firstValue.Type)) firstValue = Pack(firstValue);
            var secondValue = Pack(OptionalNumberOperand(second, call, exactNumbers));
            EvaluateIgnoredArguments(second == 0 ? 0 : N(second).next);
            return (firstValue, secondValue);
        }

        void EvaluateIgnoredArguments(int first)
        {
            for (int id = first; id != 0; id = N(id).next)
            {
                if (owner.captures.IgnoredCallbackArrows.Contains(id)) continue;
                var node = N(id);
                if (node.kind == NodeKind.Spread)
                    throw RejectTyped(node, "Spread arguments require the compatibility path");
                DiscardExpression(id);
            }
        }

        Value NewStringArray(Value length) => Call("__tsnet_new_string_array", StringArrayStorage, Pack(length));

        Value StringArrayLiteral(Node node)
        {
            int length = 0;
            for (int item = node.children; item != 0; item = N(item).next) length++;
            var array = NewStringArray(Constant(length));
            int index = 0;
            for (int item = node.children; item != 0; item = N(item).next, index++)
            {
                if (N(item) is { kind: NodeKind.Undefined, constant: true }) continue;
                Effect("__tsnet_write_string_array", array, Pack(Constant(index)), Pack(StringArrayElement(item)));
            }
            return array;
        }

        Value StringArrayConstructor(Node node)
        {
            if (node.children == 0) return NewStringArray(Constant(0));
            var first = N(node.children);
            if (first.next == 0 && first.type != 0 && get_type(first.type, C).kind == TypeKind.Number)
                return NewStringArray(Convert(Expression(node.children), "f64", first));

            var values = new List<Value>();
            for (int item = node.children; item != 0; item = N(item).next) values.Add(Pack(StringArrayElement(item)));
            var array = NewStringArray(Constant(values.Count));
            for (int index = 0; index < values.Count; index++)
                Effect("__tsnet_write_string_array", array, Pack(Constant(index)), values[index]);
            return array;
        }
    }
}
