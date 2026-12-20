using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    readonly Dictionary<int, (int Symbol, int Limit, int Offset)> integerLoops = [];
    readonly HashSet<int> stringLengthIntegerLoops = [];

    void PlanIntegerLoops()
    {
        var counters = new Dictionary<int, (int Loop, int Declaration, int Update)>();
        var invalid = new HashSet<int>();
        var arrayParameters = new HashSet<int>();
        var reassignedArrays = new HashSet<int>();
        for (int id = 1; id <= compiler.node_store.count(); id++) {
            var node = get_node(id, compiler);
            if (node.kind != NodeKind.For || node.left == 0 || node.right == 0 ||
                node.third == 0 || node.fourth == 0 || captures.Scopes.ContainsKey(id)) continue;
            var condition = get_node(node.right, compiler);
            if (condition.kind != NodeKind.Binary || condition.right == 0) continue;
            var upper = get_node(condition.right, compiler);
            bool stringLengthBound = FixedStringLengthSnapshot(upper);
            bool fixedArrayLength = FixedArrayLength(upper);
            if (upper.kind == NodeKind.Number) {
                if (!il_int_result(condition.right, compiler) || number(get_token(upper.token, compiler).text, compiler) < 0) continue;
            } else if (!fixedArrayLength && !stringLengthBound) {
                if (upper.kind != NodeKind.Name || !captures.Bindings.TryGetValue(upper.symbol, out var limit) ||
                    !limit.Storage.constant || limit.IsVar || limit.IsParameter || captures.Captured.Contains(upper.symbol) ||
                    StorageType(limit.Storage) != "f64") continue;
                // Version a small body when the bound needs a runtime guard.
                var body = get_node(node.fourth, compiler);
                if (body.kind == NodeKind.Block && body.children != 0) body = get_node(body.children, compiler);
                if (body.kind != NodeKind.Expression || body.next != 0) continue;
            }
            int symbol = CountedLoopHeader(id, compiler, _ => true, _ => false,
                allowLength: upper.kind == NodeKind.Property, out int declaration,
                out int offset, allowPositiveOffset: fixedArrayLength);
            if (symbol == 0) continue;
            var binding = get_node(declaration, compiler);
            if (binding.kind != NodeKind.Variable || binding.constant || binding.left == 0 ||
                !captures.Bindings.TryGetValue(binding.symbol, out var lexical) || lexical.IsVar || lexical.IsParameter ||
                captures.Captured.Contains(binding.symbol) || captures.LocalArrowCells.ContainsKey(binding.symbol) ||
                StorageType(binding) != "f64") continue;
            var initial = get_node(binding.left, compiler);
            if (initial.kind != NodeKind.Number ||
                BitConverter.DoubleToInt64Bits(number(get_token(initial.token, compiler).text, compiler)) != 0) continue;
            if (!counters.TryAdd(symbol, (id, declaration, node.third))) {
                invalid.Add(symbol);
                continue;
            }
            integerLoops.Add(id, (symbol, condition.right, offset));
            if (stringLengthBound) stringLengthIntegerLoops.Add(id);
            if (upper.kind == NodeKind.Property) {
                int receiver = get_node(upper.left, compiler).symbol;
                if (captures.Bindings[receiver].IsParameter) arrayParameters.Add(receiver);
            }
        }
        if (integerLoops.Count == 0) return;

        int[] incoming = arrayParameters.Count == 0 ? null : MlirPlainClasses.RecordIncomingEdges(compiler);
        for (int id = 1; id <= compiler.node_store.count(); id++) {
            var node = get_node(id, compiler);
            if (node.kind == NodeKind.Name && is_text(node.name, "eval", compiler)) {
                integerLoops.Clear();
                return;
            }
            if (node.kind == NodeKind.Try)
                for (int parent = captures.Parents.at(id); parent != 0; parent = captures.Parents.at(parent)) {
                    if (get_node(parent, compiler).kind == NodeKind.Function) break;
                    if (integerLoops.TryGetValue(parent, out var loop)) invalid.Add(loop.Symbol);
                }
            if (arrayParameters.Contains(node.symbol) &&
                (captures.Declarations.TryGetValue(id, out var declaration) && !declaration.IsParameter || node.kind == NodeKind.Name &&
                 (incoming[id] != 1 || !MlirPlainClasses.ReadOnlyUse(id, compiler, captures.Parents, stopAtOuterProperty: true))))
                reassignedArrays.Add(node.symbol);
            if (!counters.TryGetValue(node.symbol, out var counter)) continue;
            if (node.kind is NodeKind.Binding or NodeKind.Variable && id != counter.Declaration)
                invalid.Add(node.symbol);
            if (node.kind != NodeKind.Name) continue;
            bool within = false;
            bool target = true;
            for (int child = id, parent = captures.Parents.at(id); parent != 0; child = parent, parent = captures.Parents.at(parent)) {
                if (parent == counter.Loop) {
                    within = true;
                    break;
                }
                var context = get_node(parent, compiler);
                if (context.kind == NodeKind.Function) break;
                // The receiver and key of a property write are read values.
                if (context.kind is NodeKind.Property or NodeKind.Index) target = false;
                if (context.kind == NodeKind.Destructure ||
                    (target && context.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForIn or NodeKind.ForOf &&
                     child == context.left && parent != counter.Update)) {
                    invalid.Add(node.symbol);
                    break;
                }
            }
            if (!within) invalid.Add(node.symbol);
        }

        foreach (var (id, candidate) in integerLoops.ToArray()) {
            var limit = get_node(candidate.Limit, compiler);
            if (invalid.Contains(candidate.Symbol) ||
                limit.kind == NodeKind.Property && reassignedArrays.Contains(get_node(limit.left, compiler).symbol))
                integerLoops.Remove(id);
        }

        bool FixedStringLengthSnapshot(Node upper)
        {
            if (!NoDynamic || upper is not { kind: NodeKind.Name, symbol: not 0 } ||
                !captures.Bindings.TryGetValue(upper.symbol, out var bound) ||
                bound.IsVar || bound.IsParameter || !bound.Source.constant ||
                captures.Captured.Contains(upper.symbol) || captures.LocalArrowCells.ContainsKey(upper.symbol) ||
                captures.Declarations.Values.Count(binding => binding.Storage.symbol == upper.symbol) != 1 ||
                StorageType(bound.Storage) != "f64" || bound.Source.left == 0)
                return false;
            var length = get_node(bound.Source.left, compiler);
            if (length is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                !is_text(length.name, text_length, compiler)) return false;
            var receiver = get_node(length.left, compiler);
            return receiver.type != 0 && get_type(receiver.type, compiler).kind == TypeKind.String &&
                StorageType(receiver) == "!tsnet.string";
        }

        bool FixedArrayLength(Node upper)
        {
            if (!NoDynamic || upper is not
                { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                !is_text(upper.name, text_length, compiler) ||
                get_node(upper.left, compiler) is not { kind: NodeKind.Name, symbol: not 0 } array ||
                !captures.Bindings.TryGetValue(array.symbol, out var binding) ||
                binding.IsVar || !binding.IsParameter && !binding.Source.constant ||
                captures.Captured.Contains(array.symbol) || captures.LocalArrowArrayReferences.Contains(array.symbol) ||
                captures.LocalArrowCells.ContainsKey(array.symbol))
                return false;
            // Raw CLR arrays have a fixed length. ArrayBuffer views can change
            // length even when the binding itself is const.
            return MlirCapturePlan.OwnedIntegerStorage(captures.OwnedArrayValueStorage(upper.left, compiler));
        }
    }

    sealed partial class Body
    {
        void EmitIntegerLoop(Node loop, int symbol, Value bound, string check, string body,
            string increment, string done, HashSet<int> before)
        {
            var first = Integer(0);
            var one = Integer(1);
            Jump($"{check}({first.Name} : i32)");
            var index = new Value("%v" + nextValue++, "i32");
            Mark($"{check}({index.Name}: i32)");
            var condition = Instruction($"arith.cmpi slt, {index.Name}, {bound.Name} : i32", "i1");
            Line($"cf.cond_br {condition.Name}, ^{body}, ^{done}");
            Mark(body);
            packedValues.Add(symbol, FromInt32(index, false));
            try { Statement(loop.fourth); }
            finally { packedValues.Remove(symbol); }
            if (!terminated) Jump(increment);
            initialized = new(before);
            Mark(increment);
            var next = Instruction($"arith.addi {index.Name}, {one.Name} : i32", "i32");
            Jump($"{check}({next.Name} : i32)");
        }

        void EmitGuardedIntegerLoop(int entry, Node loop, int symbol, int limit, string done, string slowIncrement, HashSet<int> before)
        {
            var bound = NumericValue(Expression(limit), N(limit));
            var maximum = Constant(int.MaxValue);
            // LoopLimit handles NaN, nonpositive and finite positive bounds.
            // Higher positive bounds retain the ordinary double loop.
            var fits = Instruction($"arith.cmpf ule, {bound.Name}, {maximum.Name} : f64", "i1");
            string fast = Label(), slow = Label(), increment = Label();
            Line($"cf.cond_br {fits.Name}, ^{fast}, ^{slow}");
            Mark(fast);
            var count = Call("__tsnet_packed_loop_limit", "i32", bound);
            loops[entry] = (done, increment);
            EmitIntegerLoop(loop, symbol, count, Label(), Label(), increment, done, before);

            Mark(slow);
            initialized = new(before);
            loops[entry] = (done, slowIncrement);
        }
    }
}
