using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    Vector<int> scalarFunctionParents;

    sealed partial class Body
    {
        bool scalarFunctionFallback;

        bool TryScalarFunctionLoop(int entry, Node loop)
        {
            if (scalarFunctionFallback || function is not { right: 0, internal_continuation: false } ||
                protectedScope != null || loop.kind != NodeKind.For || loop.fourth == 0 || loop.right == 0 ||
                owner.captures.Scopes.ContainsKey(entry)) return false;
            var body = N(loop.fourth);
            int first = body.kind == NodeKind.Block ? body.children : loop.fourth;
            if (first == 0 || N(first) is not { kind: NodeKind.Variable, left: > 0 } item ||
                N(item.left) is not { kind: NodeKind.Assert, left: > 0 } assertion ||
                N(assertion.left).kind != NodeKind.Construct) return false;

            bool Local(int symbol) => slots.ContainsKey(symbol) && !Captured(symbol);
            var parents = owner.scalarFunctionParents ??= il_node_parents(C);
            var test = N(loop.right);
            if (test.kind != NodeKind.Binary || test.right == 0) return false;
            var upper = N(test.right);
            if (upper.kind == NodeKind.Name && (!Local(upper.symbol) || !initialized.Contains(upper.symbol))) return false;
            int counter = CountedLoopCounter(entry, C, parents, Local, _ => false, false);
            if (counter == 0 || !AnalyzeScalarFunctionLoop(entry, counter, C, parents, Local, null, out var proof) ||
                proof.Constructor.Defaults != null) return false;
            // The constructor and reader cannot mutate any lexical binding.
            // The accumulator is the only other assignment in the loop.
            if (upper.kind == NodeKind.Name && upper.symbol == proof.Accumulator) return false;
            var binding = N(il_loop_binding(entry, C));
            if (binding.constant || IsVar(binding) ||
                BitConverter.DoubleToInt64Bits(number(get_token(N(binding.left).token, C).text, C)) != 0) return false;

            var limit = NumericValue(Expression(test.right), upper);
            var zero = Constant(0);
            var maximum = Constant(1048576);
            var positive = Instruction($"arith.cmpf ogt, {limit.Name}, {zero.Name} : f64", "i1");
            var bounded = Instruction($"arith.cmpf ole, {limit.Name}, {maximum.Name} : f64", "i1");
            var eligible = Instruction($"arith.andi {positive.Name}, {bounded.Name} : i1", "i1");
            string guards = Label(), fast = Label(), fallback = Label(), done = Label();
            Line($"cf.cond_br {eligible.Name}, ^{guards}, ^{fallback}");
            Mark(guards);
            var plainFields = Boolean(true);
            foreach (int member in proof.Members) {
                var allowed = Call("__tsnet_fresh_function_field", "i1", Literal(get_field(member, C).name));
                plainFields = Instruction($"arith.andi {plainFields.Name}, {allowed.Name} : i1", "i1");
            }
            Line($"cf.cond_br {plainFields.Name}, ^{fast}, ^{fallback}");
            var before = new HashSet<int>(initialized);
            Mark(fast);
            var count = Call("__tsnet_packed_loop_limit", "i32", limit);
            PositiveCountLoop(counter, count, index => {
                var arguments = proof.Constructor.Arguments.Select(argument =>
                    (argument.Symbol, argument.Argument, Value: Expression(argument.Argument))).ToArray();
                foreach (var (symbol, source, value) in arguments)
                    packedValues.Add(symbol, Convert(value, "f64", N(source)));
                var fields = new Dictionary<int, Value>();
                foreach (var (name, value) in proof.Constructor.Assignments)
                    fields[field(item.type, name, C)] = Convert(Expression(value), "f64", N(value));
                foreach (var (read, member) in proof.Reads) packedReads.Add(read, (fields[member], index, "f64"));
                Statement(proof.Tail);
                packedReads.Clear();
                foreach (var (symbol, _, _) in arguments) packedValues.Remove(symbol);
            });
            Jump(done);
            initialized = before;
            Mark(fallback);
            scalarFunctionFallback = true;
            try { Statement(entry); }
            finally { scalarFunctionFallback = false; }
            Jump(done);
            Mark(done);
            return true;
        }
    }
}
