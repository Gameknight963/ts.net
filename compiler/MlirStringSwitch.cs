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

            int Length(int index)
            {
                int text = get_token(N(clauses[index].left).token, C).text;
                byte[] bytes = new byte[text_size(text, C)];
                for (int i = 0; i < bytes.Length; ++i) bytes[i] = text_byte(text, i, C);
                return global::AssemblyPlan.DecodeText(bytes).Length;
            }

            var groups = cases.GroupBy(Length).OrderByDescending(group => group.Count()).ToArray();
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
                EmitSwitchComparisons(discriminant, clauses, labels, groups[i], unmatched);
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
