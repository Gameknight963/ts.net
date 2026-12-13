namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    const string RecordListTypePrefix = "!tsnet.clr_record_list";
    const string ListCompletionTypePrefix = "!tsnet.record_list_result";

    static bool IsListCompletionType(string type) => type.StartsWith(ListCompletionTypePrefix, StringComparison.Ordinal);
    static string ListCompletionType(string list) => ListCompletionTypePrefix + list[RecordListTypePrefix.Length..];
    static string CompletionListType(string result) => RecordListTypePrefix + result[ListCompletionTypePrefix.Length..];

    sealed partial class Body
    {
        Value PackListCompletion(Value list, Value completed) => Instruction(
            $"\"tsnet.record_list_result_pack\"({list.Name}, {completed.Name}) : ({list.Type}, i1) -> {ListCompletionType(list.Type)}",
            ListCompletionType(list.Type));

        Value CompletionList(Value result) => Instruction(
            $"\"tsnet.record_list_result_list\"({result.Name}) : ({result.Type}) -> {CompletionListType(result.Type)}",
            CompletionListType(result.Type));

        Value CompletionFlag(Value result) => Instruction(
            $"\"tsnet.record_list_result_flag\"({result.Name}) : ({result.Type}) -> i1", "i1");

        Value ListMissing(Value list) => RecordsEqual(list, MissingRecord(list.Type));

        Value ListCompletionChoice(int left)
        {
            var input = Expression(left);
            var list = IsListCompletionType(input.Type) ? CompletionList(input) : input;
            return PackListCompletion(list, ListMissing(list));
        }

        Value ListCompletionTruthy(Value input)
        {
            var present = Not(ListMissing(CompletionList(input)));
            var complete = CompletionFlag(input);
            return Instruction($"arith.ori {present.Name}, {complete.Name} : i1", "i1");
        }

        Value CompareListToTrue(int value, bool equal)
        {
            var input = Expression(value);
            if (!IsListCompletionType(input.Type))
            {
                if (!input.Type.StartsWith(RecordListTypePrefix, StringComparison.Ordinal))
                    throw RejectTyped(N(value), "A list comparison needs the original typed record list");
                return Boolean(!equal);
            }
            var absent = ListMissing(CompletionList(input));
            var complete = CompletionFlag(input);
            var isTrue = Instruction($"arith.andi {absent.Name}, {complete.Name} : i1", "i1");
            return equal ? isTrue : Not(isTrue);
        }
    }
}
