using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool TryEmitStringSwitch(Value discriminant, List<Node> clauses, string[] labels, List<int> cases,
            string unmatched)
        {
            if (discriminant.Type != "!tsnet.string" || discriminant.Addition != null || cases.Count < 6 ||
                cases.Any(index => N(clauses[index].left).kind != NodeKind.String)) return false;

            string CaseText(int index)
            {
                int text = get_token(N(clauses[index].left).token, C).text;
                byte[] bytes = new byte[text_size(text, C)];
                for (int i = 0; i < bytes.Length; ++i) bytes[i] = text_byte(text, i, C);
                return global::AssemblyPlan.DecodeText(bytes);
            }

            var texts = cases.ToDictionary(index => index, CaseText);
            var groups = cases.GroupBy(index => texts[index].Length).OrderByDescending(group => group.Count()).ToArray();
            if (groups.Length < 2 || groups[0].Count() >= cases.Count - 1) return false;

            var length = Call("__tsnet_string_dispatch_length", "i32", discriminant);
            var groupLabels = groups.Select(_ => Label()).ToArray();
            for (int i = 0; i < groups.Length; i++)
            {
                var size = Integer(groups[i].Key);
                var equal = Instruction($"arith.cmpi eq, {length.Name}, {size.Name} : i32", "i1");
                string next = Label();
                Line($"cf.cond_br {equal.Name}, ^{groupLabels[i]}, ^{next}");
                Mark(next);
            }
            Jump(unmatched);

            for (int i = 0; i < groups.Length; i++)
            {
                Mark(groupLabels[i]);
                var group = groups[i];
                int position = -1;
                IGrouping<char, int>[] split = null;
                int largest = group.Count() / 2 + 1;
                if (group.Count() >= 3)
                    for (int offset = 0; offset < group.Key; offset++)
                    {
                        var buckets = group.GroupBy(index => texts[index][offset]).ToArray();
                        if (buckets.Length < 3) continue;
                        int size = buckets.Max(bucket => bucket.Count());
                        if (size >= largest) continue;
                        (position, split, largest) = (offset, buckets, size);
                        if (largest == 1) break;
                    }
                if (split == null)
                {
                    EmitSwitchComparisons(discriminant, clauses, labels, group, unmatched);
                    continue;
                }

                var character = Call("__tsnet_string_dispatch_character", "i32", discriminant, Integer(position));
                foreach (var bucket in split)
                {
                    var key = Integer(bucket.Key);
                    var equal = Instruction($"arith.cmpi eq, {character.Name}, {key.Name} : i32", "i1");
                    string match = Label(), next = Label();
                    Line($"cf.cond_br {equal.Name}, ^{match}, ^{next}");
                    Mark(match);
                    EmitSwitchComparisons(discriminant, clauses, labels, bucket, unmatched);
                    Mark(next);
                }
                Jump(unmatched);
            }
            return true;
        }

        void EmitSwitchComparisons(Value discriminant, List<Node> clauses, string[] labels, IEnumerable<int> cases,
            string unmatched)
        {
            foreach (int index in cases)
            {
                var clause = clauses[index];
                var equal = StrictEqual(discriminant, Expression(clause.left), clause);
                string next = Label();
                Line($"cf.cond_br {equal.Name}, ^{labels[index]}, ^{next}");
                Mark(next);
            }
            Jump(unmatched);
        }
    }
}
