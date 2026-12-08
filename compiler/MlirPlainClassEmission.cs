namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value[] EvaluateArguments(int first)
        {
            var values = new List<Value>();
            for (int id = first; id != 0; id = N(id).next) values.Add(Expression(id));
            return values.ToArray();
        }

        Value ConstructPlainClass(Node node, MlirPlainClasses.Construction plan)
        {
            Line($"\"tsnet.static_check\"() {{slot = \"{plan.ClassSymbol}\"}} : () -> ()");
            var arguments = EvaluateArguments(node.children);
            string type = owner.PlainClassType(plan.Fields);
            var instance = Instruction($"\"tsnet.clr_record_new\"() : () -> {type}", type);
            foreach (var field in plan.Fields) WriteClrField(instance, field, Expression(field.Initializer), node);
            foreach (var assignment in plan.Assignments)
                WriteClrField(instance, plan.Fields.First(field => field.Name == assignment.Field),
                    arguments[assignment.Argument], node);
            return instance;
        }

        Value ConstructLiteralRecord(Node node, MlirPlainClasses.Field[] fields)
        {
            string type = owner.PlainClassType(fields);
            var instance = Instruction($"\"tsnet.clr_record_new\"() : () -> {type}", type);
            foreach (var field in fields)
            {
                var value = Expression(field.Initializer);
                // The planner accepts string literals and conditionals with a string literal on every path.
                if (field.Storage == "!tsnet.string") value = value with { Defined = null };
                WriteClrField(instance, field, value, node);
            }
            return instance;
        }

        Value MissingRecord(string type) =>
            Instruction($"\"tsnet.clr_record_missing\"() : () -> {type}", type);

        Value CompareRecords(Node node, bool negate)
        {
            var left = Expression(node.left);
            var right = Expression(node.right);
            var equal = Instruction($"\"tsnet.clr_record_equal\"({left.Name}, {right.Name}) : ({left.Type}, {right.Type}) -> i1", "i1");
            return negate ? Not(equal) : equal;
        }

        void WriteClrField(Value instance, MlirPlainClasses.Field field, Value value, Node node)
        {
            value = field.Storage switch
            {
                "!tsnet.number" => Pack(Convert(value, "f64", node)),
                "!tsnet.optional_boolean" => Pack(Convert(value, "i1", node)),
                "!tsnet.string" when value.Defined != null => ProveString(value, Defined(value)),
                _ => Expect(value, field.Storage, node)
            };
            Line($"\"tsnet.clr_record_write\"({instance.Name}, {value.Name}) {{field = \"{owner.LiteralBytes(field.Name)}\"}} : ({instance.Type}, {field.Storage}) -> ()");
        }

        Value CreateClrList(int literal, Node node, string type)
        {
            string capacity = owner.clrListCapacities.TryGetValue(literal, out int estimate)
                ? $" {{capacity = {estimate} : i32}}" : "";
            var list = Instruction($"\"tsnet.clr_list_new\"(){capacity} : () -> {type}", type);
            for (int id = node.children; id != 0; id = N(id).next) AppendClrList(list, Expression(id));
            return list;
        }

        void AppendClrList(Value list, Value instance) =>
            Line($"\"tsnet.clr_list_append\"({list.Name}, {instance.Name}) : ({list.Type}, {instance.Type}) -> ()");

        Value ClrListCount(Value list) => FromInt32(Instruction(
            $"\"tsnet.clr_list_count\"({list.Name}) : ({list.Type}) -> i32", "i32"), false);

        Value PushClrList(Node node)
        {
            var list = Expression(N(node.left).left);
            // Argument expressions can read the list before push modifies it.
            foreach (var argument in EvaluateArguments(node.children)) AppendClrList(list, argument);
            return ClrListCount(list);
        }

        Value ReadClrList(Node node, string type, bool nullOnMissing = false)
        {
            var list = Expression(node.left);
            var key = NumericValue(Expression(node.right), node);
            var index = ToInt32(key);
            var roundTrip = FromInt32(index, false);
            var integral = Instruction($"arith.cmpf oeq, {key.Name}, {roundTrip.Name} : f64", "i1");
            var invalid = Integer(-1);
            var checkedIndex = Instruction($"arith.select {integral.Name}, {index.Name}, {invalid.Name} : i32", "i32");
            string missing = nullOnMissing ? " {null_on_missing = true}" : "";
            return Instruction($"\"tsnet.clr_list_read\"({list.Name}, {checkedIndex.Name}){missing} : ({list.Type}, i32) -> {type}", type);
        }
    }
}
