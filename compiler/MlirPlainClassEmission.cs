using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    int FixedRecordLength(int symbol) =>
        captures.Bindings.TryGetValue(symbol, out var binding) &&
        captures.PlainClasses.FixedRecordArrays.TryGetValue(binding.Source.left, out int count) ? count : 0;

    string RecordCollectionType(int symbol, MlirPlainClasses.Field[] fields)
    {
        if (captures.PlainClasses.SparseRecordLists.Contains(symbol))
            return NumericRecordMapType(PlainClassType(fields, list: true));
        int count = FixedRecordLength(symbol);
        return count == 0 ? PlainClassType(fields, list: true) : FixedRecordArrayType(count, PlainClassType(fields));
    }

    static string FixedRecordArrayType(int count, string element) => $"memref<{count}x{element}>";
    const string NumericRecordMap = MlirPlainClasses.NumericRecordMapStorage;
    static string NumericRecordMapType(string list) => NumericRecordMap + list["!tsnet.clr_record_list".Length..];

    IEnumerable<string> PlainClassFieldDeclarations(MlirPlainClasses.Field field)
    {
        foreach (var slot in MlirPlainClasses.RecordVariantSlots(field))
            yield return $"\"{LiteralBytes(slot.Name)}\" = {ClrFieldType(slot)}";
        if (field.OwnKeyFlag != 0) yield return $"\"{LiteralBytes(field.OwnKeyFlag)}\" = i1";
    }

    string ClrFieldType(MlirPlainClasses.Field field) =>
        field.ArraySlot != 0 ? captures.ClassArrayFieldStorage[field.ArraySlot] :
        field.StoredClosure != 0 ? PlainClassType(captures.PlainClasses.ClosureMethods[field.StoredClosure].Layout) :
        field.RecordSnapshot != 0 ? PlainClassType(captures.PlainClasses.LocalInstances[field.RecordSnapshot]) :
        field.CallbackSignature.symbol != 0 ? CallbackType(field.CallbackSignature) :
        field.CallbackSignatureType != 0 ? CallbackType(field.CallbackSignatureType) :
        field.RowLayout != null ? field.Storage switch
        {
            NumericRecordMap => NumericRecordMapType(PlainClassType(field.RowLayout, list: true)),
            "!tsnet.clr_record_map" => $"!tsnet.clr_record_map<{PlainClassFields(field.RowLayout)}>",
            "!tsnet.clr_record_list" => PlainClassType(field.RowLayout, list: true),
            _ => NestedRowType(field.RowLayout)
        } :
        field.Nested == null ? captures.PayloadFieldStorage(field) : PlainClassType(field.Nested);

    sealed partial class Body
    {
        readonly record struct RecordChoiceValue(Value Condition, Value First, Value Second, int FirstSource, int SecondSource);
        readonly Dictionary<int, RecordChoiceValue> localRecordChoices = [];

        void InitializeRecordChoice(Node binding, MlirPlainClasses.RecordChoice plan)
        {
            var choice = N(binding.left);
            var condition = Condition(choice.left);
            string firstType = owner.PlainClassType(plan.First);
            string secondType = owner.PlainClassType(plan.Second);
            string yes = Label(), no = Label(), done = Label();
            var before = initialized;
            Line($"cf.cond_br {condition.Name}, ^{yes}, ^{no}");

            Mark(yes);
            initialized = new(before);
            var first = Expect(Expression(choice.right), firstType, choice);
            var missingSecond = MissingRecord(secondType);
            Line($"cf.br ^{done}({first.Name}, {missingSecond.Name} : {firstType}, {secondType})");

            Mark(no);
            initialized = new(before);
            var second = Expect(Expression(choice.third), secondType, choice);
            var missingFirst = MissingRecord(firstType);
            Line($"cf.br ^{done}({missingFirst.Name}, {second.Name} : {firstType}, {secondType})");

            initialized = before;
            first = new Value("%v" + nextValue++, firstType);
            second = new Value("%v" + nextValue++, secondType);
            owner.module.AppendLine($"  ^{done}({first.Name}: {firstType}, {second.Name}: {secondType}):");
            terminated = false;
            localRecordChoices.Add(binding.symbol, new(condition, first, second, choice.right, choice.third));
        }

        Value ReadChosenRecordField(Node member, MlirPlainClasses.RecordChoiceRead plan)
        {
            var choice = localRecordChoices[plan.Symbol];
            return Merge(choice.Condition,
                () => Read(choice.FirstSource, choice.First, plan.First),
                () => Read(choice.SecondSource, choice.Second, plan.Second), member);

            Value Read(int source, Value receiver, MlirPlainClasses.Field field)
            {
                RequireClassReadReceiver(source, receiver, field.Name);
                return ReadClrField(receiver, field);
            }
        }

        Value ReadRecordVariantField(Node member, MlirPlainClasses.RecordVariantRead plan, int[] possibleSlots = null) =>
            WithRecordVariantField(member, plan, (record, field) => ReadClrField(record, field), possibleSlots);

        Value WithRecordVariantField(Node member, MlirPlainClasses.RecordVariantRead plan,
            Func<Value, MlirPlainClasses.Field, Value> read, int[] possibleSlots = null)
        {
            int holderSource = N(member.left).left;
            var holder = Expression(holderSource);
            RequireClassReadReceiver(holderSource, holder, plan.Slot.Name);
            var slots = MlirPlainClasses.RecordVariantSlots(plan.Slot).ToArray();
            int count = possibleSlots?.Length ?? slots.Length;
            return ReadActiveSlot(0);

            Value ReadActiveSlot(int index)
            {
                int slot = possibleSlots == null ? index : possibleSlots[index];
                var record = ReadClrField(holder, slots[slot]);
                if (index == count - 1) return read(record, plan.Members[slot]);
                var present = Not(RecordsEqual(record, MissingRecord(record.Type)));
                return Merge(present, () => read(record, plan.Members[slot]),
                    () => ReadActiveSlot(index + 1), member);
            }
        }

        void WriteRecordVariant(Value receiver, MlirPlainClasses.Field slot, int source, Node node, int target = 0)
        {
            var input = N(source);
            var slots = MlirPlainClasses.RecordVariantSlots(slot).ToArray();
            if (input.kind != NodeKind.Conditional)
            {
                Store(source);
                return;
            }
            var condition = Condition(input.left);
            var before = initialized;
            string yes = Label(), no = Label(), done = Label();
            Line($"cf.cond_br {condition.Name}, ^{yes}, ^{no}");
            Mark(yes);
            initialized = new(before);
            Store(input.right);
            Jump(done);
            Mark(no);
            initialized = new(before);
            Store(input.third);
            Jump(done);
            Mark(done);
            initialized = before;

            void Store(int expression)
            {
                int active = owner.captures.PlainClasses.RecordVariantInputs[expression];
                var value = Expression(expression);
                if (target != 0 && MayBeMissingRecordReceiver(target))
                {
                    var missing = RecordsEqual(receiver, MissingRecord(receiver.Type));
                    Effect("__tsnet_require_field_receiver", Not(missing), Literal(slot.Name));
                }
                WriteClrField(receiver, slots[active], value, node);
                for (int index = 0; index < slots.Length; index++)
                    if (index != active)
                        WriteClrField(receiver, slots[index], MissingRecord(owner.ClrFieldType(slots[index])), node);
            }
        }

        MlirPlainClasses.ClosureObject ClosureMethod =>
            function is { } fn ? owner.captures.PlainClasses.ClosureMethods.GetValueOrDefault(fn.symbol) : null;

        string ClosureReceiverType(MlirPlainClasses.ClosureObject closure) =>
            owner.PlainClassType(closure.Layout, list: closure.ListReceiver);

        Value ClosureReceiver(MlirPlainClasses.ClosureObject closure) =>
            new("%closure", ClosureReceiverType(closure));

        IEnumerable<string> ClosureParameters() => ClosureMethod is { } closure
            ? [$"%closure: {ClosureReceiverType(closure)}"] : [];

        Value ConstructClosureObject(Node node, MlirPlainClasses.ClosureObject closure)
        {
            string type = owner.PlainClassType(closure.Layout);
            var instance = Instruction($"\"tsnet.clr_record_new\"() : () -> {type}", type);
            foreach (var (field, isSelector) in closure.Initializers ?? [])
                WriteClrField(instance, field, isSelector ? Condition(field.Initializer) : Expression(field.Initializer), node);
            foreach (var (symbol, field) in closure.State)
            {
                var binding = Binding(symbol);
                var value = field.SharedCell ? ReadLocalArrowCell(binding) : Read(binding);
                if (closure.CheckedStringCaptures?.Contains(symbol) == true && value.Defined != null)
                    value = Call("__tsnet_require_string", "!tsnet.string", value with { Defined = null }, Defined(value));
                WriteClrField(instance, field, value, node);
            }
            return closure.DelegateTarget == 0
                ? instance : CreateTypedCallback(owner.functions[closure.DelegateTarget], instance);
        }

        Value ReadClosureField(Value receiver, MlirPlainClasses.Field field)
        {
            var value = ReadClrField(receiver, field);
            return field.SharedCell ? ReadClrField(value, field.Nested[0]) : value;
        }

        void WriteClosureField(Value receiver, MlirPlainClasses.Field field, Value value, Node node)
        {
            if (field.SharedCell) WriteClrField(ReadClrField(receiver, field), field.Nested[0], value, node);
            else WriteClrField(receiver, field, value, node);
        }

        Value CallConditionalClosure(Node call, MlirPlainClasses.ClosureMethodChoice choice)
        {
            var member = N(call.left);
            var receiver = Expression(member.left);
            RequireClassReadReceiver(member.left, receiver, member.name);
            return Merge(ReadClrField(receiver, choice.Selector),
                () => EmitDirectCall(call, choice.WhenTrue, closure: receiver),
                () => EmitDirectCall(call, choice.WhenFalse, closure: receiver), call);
        }

        string MemberStorage(Value receiver, MlirPlainClasses.Field field) => field.Storage switch
        {
            MlirPlainClasses.SelfRecordField => receiver.Type,
            MlirPlainClasses.SelfListField => "!tsnet.clr_record_list" + receiver.Type["!tsnet.clr_record".Length..],
            MlirPlainClasses.SelfOrderedMapField => "!tsnet.clr_ordered_record_map" + receiver.Type["!tsnet.clr_record".Length..],
            _ => owner.ClrFieldType(field)
        };

        Value ReadClrField(Value receiver, MlirPlainClasses.Field field)
        {
            if (field.Alternative != null)
                throw new MlirTypedRejectionException("Dynamic code is disabled. The selected record needs a proven field projection.");
            string storage = MemberStorage(receiver, field);
            return Unpack(Instruction($"\"tsnet.clr_record_read\"({receiver.Name}) {{field = \"{owner.LiteralBytes(field.Name)}\"}} : ({receiver.Type}) -> {storage}", storage));
        }

        Value ReadRecordProperty(int id, Node node, MlirPlainClasses.Field field)
        {
            var receiver = Expression(node.left);
            if (owner.captures.PlainClasses.RecordFieldSelections.TryGetValue(id, out var fields))
            {
                var key = StringOperand(node.right) with { Defined = null };
                return SelectField(0);

                Value SelectField(int index)
                {
                    var selected = fields[index];
                    if (index == fields.Length - 1) return ReadSelectedField(selected);
                    return Merge(StrictEqual(key, Literal(selected.Name), node),
                        () => ReadSelectedField(selected), () => SelectField(index + 1), node);
                }

                Value ReadSelectedField(MlirPlainClasses.Field selected)
                {
                    RequireClassReadReceiver(node.left, receiver, selected.Name);
                    return ReadClrField(receiver, selected);
                }
            }
            RequireClassReadReceiver(node.left, receiver, field.Name);
            if (owner.captures.PlainClasses.ConstantFieldReads.TryGetValue(id, out int initializer))
                return Expression(initializer);
            return ReadClrField(receiver, field);
        }

        Value RecordScalarShortCircuit(Node node, Value present)
        {
            var right = N(node.right);
            if (get_type(right.type, C).kind == TypeKind.Boolean)
            {
                return Merge(present, WhenPresent, () => Boolean(false) with { Defined = Boolean(false).Name }, node);
                Value WhenPresent()
                {
                    var value = Expression(node.right);
                    if (value.Type != "i1" || value.Addition != null)
                        throw RejectTyped(right, "The short-circuit result needs typed Boolean storage");
                    return value;
                }
            }
            var field = owner.captures.PlainClasses.Reads[node.right];
            return Merge(present, () => Expression(node.right), () => MissingScalarRecordProperty(field, node), node);
        }

        Value ReadOptionalRecordScalar(Node node, MlirPlainClasses.Field field)
        {
            var receiver = Expression(node.left);
            var present = Not(RecordsEqual(receiver, MissingRecord(receiver.Type)));
            return Merge(present, () => ReadClrField(receiver, field), () => MissingScalarRecordProperty(field, node), node);
        }

        Value ReadOptionalRecordListLength(Node node, MlirPlainClasses.Field field)
        {
            var receiver = Expression(node.left);
            var present = Not(RecordsEqual(receiver, MissingRecord(receiver.Type)));
            return Merge(present, () =>
            {
                var list = ReadClrField(receiver, field);
                var listPresent = Not(RecordsEqual(list, MissingRecord(list.Type)));
                return Merge(listPresent, () => ClrListCount(list),
                    () => OptionalNumberOperand(0, node), node);
            }, () => OptionalNumberOperand(0, node), node);
        }

        Value MissingScalarRecordProperty(MlirPlainClasses.Field field, Node node) =>
            field.Storage switch
            {
                "f64" or "!tsnet.number" => OptionalNumberOperand(0, node),
                "i1" or "!tsnet.optional_boolean" => Boolean(false) with { Defined = Boolean(false).Name },
                "!tsnet.string" or "!tsnet.optional_string" => StringOperand(0),
                _ => throw Error(node, "Expected a scalar record field")
            };

        Value ConstructPrototypeRecord(Node call, MlirPlainClasses.PrototypeCreation plan)
        {
            var prototype = Expression(call.children);
            string type = owner.PlainClassType(plan.Layout);
            var instance = Instruction($"\"tsnet.clr_record_new\"() : () -> {type}", type);
            foreach (var field in plan.Inherited)
                WriteClrField(instance, field, ReadClrField(prototype, field), call);
            return instance;
        }

        static string ClassParameterSlot(int classSymbol, int parameter) => $"{classSymbol}.{parameter}";

        void InitializePlainClass(int declaration, int classSymbol)
        {
            if (owner.captures.PlainClasses.ClassFactoryArguments.TryGetValue(declaration, out var arguments))
            {
                var values = new Value[arguments.Length];
                for (int i = 0; i < arguments.Length; i++)
                {
                    var argument = arguments[i];
                    var source = N(argument.Expression);
                    var value = argument.Storage == "!tsnet.optional_string" ? StringOperand(argument.Expression) :
                        source.kind == NodeKind.Undefined ? MissingArgument(source, argument.Storage) : Expression(argument.Expression);
                    var scalar = Convert(value, argument.Storage is "!tsnet.number" or "f64" ? "f64" :
                        argument.Storage == "!tsnet.optional_boolean" ? "i1" : "!tsnet.string", source);
                    values[i] = argument.Storage == "f64" ? scalar with { Defined = null } : Pack(scalar);
                }
                for (int i = 0; i < arguments.Length; i++)
                {
                    var value = values[i];
                    string slot = ClassParameterSlot(classSymbol, arguments[i].Parameter);
                    Line($"\"tsnet.static_initialize\"({value.Name}) {{slot = \"{slot}\"}} : ({value.Type}) -> ()");
                }
            }
            foreach (var (methodSymbol, value) in owner.captures.PlainClasses.StaticMethodValueMethods)
            {
                if (value.ClassSymbol != classSymbol) continue;
                var target = owner.functions[value.Method.symbol];
                var callback = CreateTypedCallback(target);
                Line($"\"tsnet.static_initialize\"({callback.Name}) {{slot = \"{methodSymbol}\"}} : ({callback.Type}) -> ()");
            }
            Line($"\"tsnet.static_mark\"() {{slot = \"{classSymbol}\"}} : () -> ()");

            Value MissingArgument(Node source, string storage)
            {
                if (source.left != 0) Expression(source.left);
                var value = storage == "!tsnet.number" ? Constant(0) : Boolean(false);
                return value with { Defined = Boolean(false).Name };
            }
        }

        Value ReadClassParameter(int classSymbol, MlirPlainClasses.Field field)
        {
            string slot = ClassParameterSlot(classSymbol, field.FactoryParameter);
            string storage = field.Storage;
            return Unpack(Instruction($"\"tsnet.static_read\"() {{slot = \"{slot}\"}} : () -> {storage}", storage));
        }

        Value[] EvaluateArguments(int first)
        {
            var values = new List<Value>();
            for (int id = first; id != 0; id = N(id).next) values.Add(Expression(id));
            return values.ToArray();
        }

        Value ConstructPlainClass(Node node, MlirPlainClasses.Construction plan, bool classChecked = false)
        {
            if (plan.ClassSymbol != 0 && !classChecked)
                Line($"\"tsnet.static_check\"() {{slot = \"{plan.ClassSymbol}\"}} : () -> ()");
            var arguments = new List<Value>();
            var constructor = plan.Body == 0 ? default : owner.functions[plan.Body];
            var parameters = plan.Body == 0 ? [] : owner.SourceParameters(constructor).ToArray();
            int callbackFirstOptions = plan.CallbackFirstOptions;
            Value firstCallback = callbackFirstOptions == 0 ? default : PlainClassArgument(node.children, parameters[1]);
            for (int argument = callbackFirstOptions == 0 ? node.children : 0; argument != 0; argument = N(argument).next)
            {
                int position = arguments.Count;
                if (plan.Body != 0)
                {
                    arguments.Add(PlainClassArgument(argument, parameters[position]));
                    continue;
                }
                bool optionalString = N(argument).kind == NodeKind.Undefined &&
                    plan.Assignments.Any(assignment => assignment.Argument == position &&
                        plan.Fields.Any(field => field.Name == assignment.Field && field.Storage == "!tsnet.optional_string"));
                arguments.Add(optionalString ? StringOperand(argument) : Expression(argument));
            }
            if (plan.Body != 0)
            {
                if (callbackFirstOptions != 0)
                {
                    arguments.Add(PlainClassArgument(callbackFirstOptions, parameters[0]));
                    arguments.Add(firstCallback);
                }
                while (arguments.Count < parameters.Length)
                    arguments.Add(PlainClassArgument(0, parameters[arguments.Count]));
            }
            string type = owner.PlainClassType(plan.Fields);
            var instance = Instruction($"\"tsnet.clr_record_new\"() : () -> {type}", type);
            foreach (var field in plan.Fields)
                if (field.Nested != null || !plan.Assignments.Any(assignment => assignment.Field == field.Name))
                {
                    if (field.Initializer == 0 && field.CallbackSignatureType != 0) continue;
                    if (field.Initializer == 0 &&
                        (field.Storage is "!tsnet.number" or "!tsnet.optional_boolean" or "!tsnet.optional_string"))
                        continue;
                    if (field.Optional && field.Storage == "!tsnet.value" &&
                        (field.Initializer == 0 || MlirCapturePlan.IsExplicitUndefined(field.Initializer, C)))
                        WriteClrField(instance, field, Undefined(), node);
                    else if (MlirCapturePlan.IsExplicitUndefined(field.Initializer, C))
                    {
                        // Null nullable numbers and booleans already represent undefined.
                        if (field.Storage == "!tsnet.optional_string")
                            WriteClrField(instance, field, StringOperand(field.Initializer), node);
                    }
                    else WriteClrField(instance, field, field.FactoryParameter == 0 ? Expression(field.Initializer) :
                        ReadClassParameter(plan.ClassSymbol, field), node);
                }
            foreach (var assignment in plan.Assignments)
                WriteClrField(instance, plan.Fields.First(field => field.Name == assignment.Field),
                    arguments[assignment.Argument], node);
            if (plan.Body != 0)
            {
                var inputs = new Value[parameters.Length + 1];
                inputs[0] = instance;
                for (int i = 0; i < parameters.Length; i++)
                {
                    inputs[i + 1] = DirectArgument(arguments[i], parameters[i], node);
                }
                Effect(owner.FunctionName(constructor), inputs);
            }
            return instance;
        }

        Value PlainClassArgument(int id, Node parameter)
        {
            if (id != 0 && N(id).kind != NodeKind.Undefined) return DirectSourceArgument(id, parameter);
            string storage = owner.StorageType(parameter);
            if (storage == "!tsnet.string") return StringOperand(id);
            if (!storage.StartsWith("!tsnet.clr_delegate<", StringComparison.Ordinal))
                return DirectSourceArgument(id, parameter);
            if (id != 0 && N(id).left != 0) DiscardExpression(N(id).left);
            return CallbackOption(default, storage);
        }

        Value ConstructLiteralRecord(int id, Node node, MlirPlainClasses.Field[] fields)
        {
            string type = owner.PlainClassType(fields);
            var instance = Instruction($"\"tsnet.clr_record_new\"() : () -> {type}", type);
            if (owner.captures.PlainClasses.RecordInitializers.TryGetValue(id, out var ordered))
            {
                foreach (var step in ordered)
                {
                    if (step.SetOwnKeyFlag != 0)
                        WriteClrField(instance, new(step.SetOwnKeyFlag, 0, "i1"), Boolean(true), node);
                    else if (step.Discard != 0) DiscardExpression(step.Discard);
                    else if (step.SpreadSource == 0) Initialize(step.Field);
                    else
                    {
                        var source = Expression(step.SpreadSource);
                        string afterSpread = null;
                        if (step.SkipMissingSpread)
                        {
                            var missing = RecordsEqual(source, MissingRecord(source.Type));
                            string spread = Label();
                            afterSpread = Label();
                            Line($"cf.cond_br {missing.Name}, ^{afterSpread}, ^{spread}");
                            Mark(spread);
                        }
                        foreach (var field in step.FieldsToCopy ?? step.SpreadFields)
                        {
                            string after = null;
                            if (field.OwnKeyFlag != 0)
                            {
                                var present = ReadClrField(source, new(field.OwnKeyFlag, 0, "i1"));
                                string copy = Label();
                                after = Label();
                                Line($"cf.cond_br {present.Name}, ^{copy}, ^{after}");
                                Mark(copy);
                            }
                            WriteClrField(instance, fields.First(target => target.Name == field.Name),
                                ReadClrField(source, field), node);
                            if (after != null) { Jump(after); Mark(after); }
                        }
                        if (afterSpread != null) { Jump(afterSpread); Mark(afterSpread); }
                    }
                }
            }
            else
                foreach (var field in fields) Initialize(field);
            return instance;

            void Initialize(MlirPlainClasses.Field field)
            {
                if (field.MethodSymbol != 0 || owner.captures.PlainClasses.ConstructorInitializedLinkedFields.Contains(field) ||
                    field.Optional && field.Initializer == 0 || field.Initializer == 0 &&
                        (field.Storage is "!tsnet.number" or "!tsnet.optional_boolean" or "!tsnet.optional_string")) return;
                if (field.Initializer == 0 && field.Storage?.StartsWith("!tsnet.clr_class<", StringComparison.Ordinal) == true) return;
                if (field.Alternative != null)
                {
                    WriteRecordVariant(instance, field, field.Initializer, node);
                    return;
                }
                var value = field.Storage switch
                {
                    MlirPlainClasses.DenseStringListStorage => CreateDenseStringList(field.Initializer),
                    PrimitiveValueStorage => PrimitiveArgument(field.Initializer),
                    { } storage when storage == "!tsnet.clr_delegate" && field.CallbackSignatureType != 0 &&
                        N(field.Initializer).kind == NodeKind.Null =>
                        CallbackOption(default, owner.CallbackType(field.CallbackSignatureType)),
                    { } storage when storage.StartsWith("!tsnet.clr_class<", StringComparison.Ordinal) &&
                        (N(field.Initializer).kind == NodeKind.Null || MlirCapturePlan.IsExplicitUndefined(field.Initializer, C)) =>
                        MissingRecord(storage),
                    _ => Expression(field.Initializer)
                };
                // The planner accepts string literals and conditionals with a string literal on every path.
                if (field.Storage == "!tsnet.string") value = value with { Defined = null };
                WriteClrField(instance, field, value, node);
            }
        }

        Value CreateDenseStringList(int initializer)
        {
            int array = N(initializer).kind == NodeKind.Assert ? N(initializer).left : initializer;
            return CreateClrList(array, N(array), MlirPlainClasses.DenseStringListStorage);
        }

        Value MissingRecord(string type) =>
            Instruction($"\"tsnet.clr_record_missing\"() : () -> {type}", type);

        Value DeleteRecursiveField(Node target, MlirPlainClasses.Field field)
        {
            var receiver = Expression(target.left);
            WriteClrField(receiver, field, MissingRecord(MemberStorage(receiver, field)), target);
            return Boolean(true);
        }

        Value CompareRecords(Node node, bool negate)
        {
            var left = Expression(node.left);
            var right = Expression(node.right);
            var equal = RecordsEqual(left, right);
            return negate ? Not(equal) : equal;
        }

        Value RecordsEqual(Value left, Value right) =>
            Instruction($"\"tsnet.clr_record_equal\"({left.Name}, {right.Name}) : ({left.Type}, {right.Type}) -> i1", "i1");

        void RequireClassReadReceiver(int source, Value receiver, int name)
        {
            if (MayBeMissingRecordReceiver(source)) RequireRecordReceiver(receiver, name);
        }

        Value ComparePrototypeMethod(Node node, MlirPlainClasses.PrototypeMethodComparison test)
        {
            if (test.PrototypeFirst) CheckClass();
            var receiver = Expression(test.Receiver);
            RequireClassReadReceiver(test.Receiver, receiver, test.Name);
            if (!test.PrototypeFirst) CheckClass();
            return Boolean(owner.Op(node) == "===");

            void CheckClass() => Line($"\"tsnet.static_check\"() {{slot = \"{test.Class}\"}} : () -> ()");
        }

        void RequireRecordReceiver(Value receiver, int name)
        {
            var missing = RecordsEqual(receiver, MissingRecord(receiver.Type));
            Effect("__tsnet_require_property_receiver", Not(missing), Literal(name));
        }

        bool MayBeMissingRecordReceiver(int source)
        {
            var classes = owner.captures.PlainClasses;
            var receiver = N(source);
            while (receiver.kind == NodeKind.Assert && classes.RecordAssertions.Contains(source))
            {
                if (classes.RecursiveRecordReads.Contains(source)) return true;
                source = receiver.left;
                receiver = N(source);
            }
            return classes.RecursiveRecordReads.Contains(source) || classes.NullableRowResultCalls.Contains(source) ||
                receiver.kind == NodeKind.Name && classes.NullableRecordBindings.Contains(receiver.symbol) ||
                classes.ExposedClosureRecordReads.TryGetValue(source, out int snapshot) &&
                    classes.NullableRecordBindings.Contains(snapshot) ||
                classes.NullableListReads.Contains(source) && !IsBoundedClassIndex(source);
        }

        void WriteClrField(Value instance, MlirPlainClasses.Field field, Value value, Node node)
        {
            if (field.Alternative != null)
                throw RejectTyped(node, "The selected record needs a proven field store");
            string storage = MemberStorage(instance, field);
            value = storage switch
            {
                "!tsnet.number" => Pack(Convert(value, "f64", node)),
                "!tsnet.optional_boolean" => Pack(Convert(value, "i1", node)),
                "!tsnet.optional_string" => Pack(Convert(value, "!tsnet.string", node)),
                PrimitiveValueStorage => PackPrimitive(value, node),
                "!tsnet.string" when value.Defined != null => ProveString(value, Defined(value)),
                ByteViewStorage or Uint16ViewStorage => field.ArraySlot == 0
                    ? AsOptionalArrayView(value, storage, node) : AsArrayView(value, storage, node),
                _ => Expect(value, storage, node)
            };
            Line($"\"tsnet.clr_record_write\"({instance.Name}, {value.Name}) {{field = \"{owner.LiteralBytes(field.Name)}\"}} : ({instance.Type}, {storage}) -> ()");
        }

        Value AssignClrField(Node node, MlirPlainClasses.Field field)
        {
            int target = N(node.left).left;
            var receiver = Expression(target);
            string op = owner.Op(node);
            if (field.Alternative != null)
            {
                WriteRecordVariant(receiver, field, node.right, node, target);
                return new("", "void", Missing: true);
            }
            if (node.kind == NodeKind.Update || op != "=")
            {
                RequireClassReadReceiver(target, receiver, field.Name);
                var previous = NumericValue(ReadClrField(receiver, field), node);
                bool update = node.kind == NodeKind.Update;
                string operation = update ? (op == "++" ? "+" : "-") : op[..^1];
                var operand = update ? Constant(1) : ArithmeticOperand(node.right, operation);
                if (operand.Type != "f64" || operand.Addition != null)
                    throw RejectTyped(node, "The field assignment needs a numeric operand");
                var next = Arithmetic(operation, previous, operand, node);
                WriteClrField(receiver, field, next, node);
                return update && !node.constant ? previous : next;
            }

            Value value;
            if (field.Storage == MlirPlainClasses.NestedRecordField && MlirCapturePlan.IsExplicitUndefined(node.right, C))
                value = MissingRecord(MemberStorage(receiver, field));
            else if (field.Storage is "!tsnet.number" or "!tsnet.optional_boolean" && MlirCapturePlan.IsExplicitUndefined(node.right, C))
                value = (field.Storage == "!tsnet.number" ? Constant(0) : Boolean(false)) with { Defined = Boolean(false).Name };
            else if (field.Storage == PrimitiveValueStorage)
                value = PrimitiveArgument(node.right);
            else if (field.Storage == "!tsnet.clr_delegate" && field.CallbackSignatureType != 0 &&
                N(node.right).kind == NodeKind.Null)
                value = CallbackOption(default, owner.CallbackType(field.CallbackSignatureType));
            else if (field.Storage == "!tsnet.optional_string")
            {
                if (N(node.right).kind == NodeKind.Undefined)
                    value = StringOperand(node.right);
                else
                {
                    value = Expression(node.right);
                    if (value.Addition != null)
                        throw RejectTyped(node, "The field assignment can produce either a string or a number");
                    value = Convert(value, "!tsnet.string", node);
                }
            }
            else
                value = Expression(node.right);
            if (field.Storage is "f64" or "i1" or "!tsnet.string")
            {
                if (value.Type != field.Storage)
                    throw RejectTyped(node, "The field assignment needs a different value representation");
                // The planner proved that this scalar is present on every path.
                value = value with { Defined = null };
            }
            if (MayBeMissingRecordReceiver(target))
            {
                var missing = RecordsEqual(receiver, MissingRecord(receiver.Type));
                Effect("__tsnet_require_field_receiver", Not(missing), Literal(field.Name));
            }
            WriteClrField(receiver, field, value, node);
            return value;
        }

        Value AssignComputedRecordField(Node node, MlirPlainClasses.Field[] fields)
        {
            var member = N(node.left);
            var receiver = Expression(member.left);
            var key = StringOperand(member.right);
            var value = Expression(node.right);
            string done = Label();
            for (int i = 0; i < fields.Length; i++)
            {
                var field = fields[i];
                string next = i + 1 == fields.Length ? null : Label();
                if (next != null)
                {
                    var match = StrictEqual(key, Literal(field.Name), member);
                    string selected = Label();
                    Line($"cf.cond_br {match.Name}, ^{selected}, ^{next}");
                    Mark(selected);
                }
                if (MayBeMissingRecordReceiver(member.left))
                    Effect("__tsnet_require_field_receiver", Not(RecordsEqual(receiver, MissingRecord(receiver.Type))),
                        Literal(field.Name));
                var stored = field.Storage == "f64" ? Expect(value, "f64", node) with { Defined = null } : value;
                WriteClrField(receiver, field, stored, node);
                Jump(done);
                if (next != null) Mark(next);
            }
            Mark(done);
            return value;
        }

        Value CreateClrList(int literal, Node node, string type)
        {
            if (owner.captures.PlainClasses.SparseRecordLiterals.Contains(literal))
            {
                string storage = NumericRecordMapType(type);
                var map = Instruction($"\"tsnet.clr_record_map_new\"() : () -> {storage}", storage);
                int index = 0;
                for (int id = node.children; id != 0; id = N(id).next, index++)
                    if (!MlirPlainClasses.IsAbsentSparseRecordItem(id, C))
                        WriteNumericRecordMap(map, Constant(index), Expression(id));
                return map;
            }
            string capacity = owner.clrListCapacities.TryGetValue(literal, out int estimate)
                ? $" {{capacity = {estimate} : i32}}" : "";
            var list = Instruction($"\"tsnet.clr_list_new\"(){capacity} : () -> {type}", type);
            for (int id = node.children; id != 0; id = N(id).next) AppendClrList(list, Expression(id));
            return list;
        }

        Value CreateFixedArray(Node node, string type)
        {
            var array = Instruction($"memref.alloc() : {type}", type);
            int index = 0;
            for (int id = node.children; id != 0; id = N(id).next)
            {
                var item = Expression(id);
                var offset = Instruction($"arith.constant {index++} : index", "index");
                Line($"memref.store {item.Name}, {array.Name}[{offset.Name}] : {type}");
            }
            return array;
        }

        void AppendClrList(Value list, Value instance) =>
            Line($"\"tsnet.clr_list_append\"({list.Name}, {instance.Name}) : ({list.Type}, {instance.Type}) -> ()");

        Value ClrListSize(Value list) => Instruction(
            $"\"tsnet.clr_list_count\"({list.Name}) : ({list.Type}) -> i32", "i32");

        Value ClrListCount(Value list) => FromInt32(ClrListSize(list), false);

        Value PopRecordList(Node call)
        {
            var member = N(call.left);
            var list = Expression(member.left);
            RequireRecordListReceiver(member.left, list, () => Literal(member.name));
            Line($"\"tsnet.clr_list_remove_last\"({list.Name}) : ({list.Type}) -> ()");
            return new("", "void");
        }

        Value SortRecordList(Node call, Node comparator)
        {
            var list = Expression(N(call.left).left);
            var compare = owner.captures.RecordSortCaptures.TryGetValue(comparator.symbol, out var array)
                ? CreateTypedCallback(comparator, Read(array)) : CreateTypedCallback(comparator);
            Line($"\"tsnet.clr_list_sort\"({list.Name}, {compare.Name}) : ({list.Type}, {compare.Type}) -> ()");
            return list;
        }

        Value CopyRecordList(Node call)
        {
            var list = Expression(N(call.left).left);
            return Instruction($"\"tsnet.clr_list_copy\"({list.Name}) : ({list.Type}) -> {list.Type}", list.Type);
        }

        Value RecordCollectionLength(Node node)
        {
            if (classListLoop is { } loop && N(node.left) is { kind: NodeKind.Name } receiver &&
                receiver.symbol == loop.Symbol) return FromInt32(loop.Count, false);
            var array = Expression(node.left);
            RequireRecordListReceiver(node.left, array, () => Literal(node.name));
            int count = owner.FixedRecordLength(N(node.left).symbol);
            return count != 0 ? Constant(count) : ClrListCount(array);
        }

        Value ReadTypedClassList(int id, Node node, string type, bool nullOnMissing)
        {
            if (owner.captures.PlainClasses.SparseRecordLists.Contains(N(node.left).symbol))
            {
                var map = Expression(node.left);
                var key = NumericRecordMapKey(node.right);
                return Instruction($"\"tsnet.clr_record_map_read\"({map.Name}, {key.Name}) : ({map.Type}, {key.Type}) -> {type}", type);
            }
            if (IsBoundedClassIndex(id) && classListLoop is { } loop)
            {
                var index = ToInt32(Expression(node.right));
                return Instruction($"\"tsnet.clr_list_read\"({loop.Array.Name}, {index.Name}) : ({loop.Array.Type}, i32) -> {type}", type);
            }
            return ReadClrList(node, type, nullOnMissing);
        }

        Value PushClrList(Node node)
        {
            var target = N(node.left);
            var list = Expression(target.left);
            RequireRecordListReceiver(target.left, list, () => Literal(target.name));
            // Argument expressions can read the list before push modifies it.
            foreach (var argument in EvaluateArguments(node.children)) AppendClrList(list, argument);
            return ClrListCount(list);
        }

        Value PushDenseStringList(Node node)
        {
            var target = N(node.left);
            var list = Expression(target.left);
            RequireRecordListReceiver(target.left, list, () => Literal(target.name));
            for (int argument = node.children; argument != 0; argument = N(argument).next)
                AppendClrList(list, Pack(StringArrayElement(argument)));
            return ClrListCount(list);
        }

        Value FindClrListItem(Node call)
        {
            var member = N(call.left);
            var list = Expression(member.left);
            RequireRecordListReceiver(member.left, list, () => Literal(member.name));
            var needle = Expression(call.children);
            var index = Instruction($"\"tsnet.clr_list_index_of\"({list.Name}, {needle.Name}) : ({list.Type}, {needle.Type}) -> i32", "i32");
            return FromInt32(index, false);
        }

        Value WriteClrList(Node assignment, int? offset)
        {
            var target = N(assignment.left);
            var list = Expression(target.left);
            if (owner.captures.PlainClasses.SparseRecordLists.Contains(N(target.left).symbol))
            {
                var key = NumericRecordMapKey(target.right);
                var item = MlirCapturePlan.IsExplicitUndefined(assignment.right, C)
                    ? MissingRecord("!tsnet.clr_record" + list.Type[NumericRecordMap.Length..])
                    : Expression(assignment.right);
                WriteNumericRecordMap(list, key, item);
                return item;
            }
            var index = offset is int constant ? Integer(constant) : ToInt32(NumericValue(Expression(target.right), target));
            var value = Expression(assignment.right);
            Line($"\"tsnet.clr_list_write\"({list.Name}, {index.Name}, {value.Name}) : ({list.Type}, i32, {value.Type}) -> ()");
            return value;
        }

        Value NumericRecordMapKey(int id)
        {
            var key = Expression(id);
            if (key is not { Type: "f64", Addition: null })
                throw RejectTyped(N(id), "A sparse record array needs a numeric index");
            return key.Defined == null && !key.Missing ? key : Pack(key);
        }

        void WriteNumericRecordMap(Value map, Value key, Value item) =>
            Line($"\"tsnet.clr_record_map_write\"({map.Name}, {key.Name}, {item.Name}) : ({map.Type}, {key.Type}, {item.Type}) -> ()");

        Value ReadClrList(Node node, string type, bool nullOnMissing = false)
        {
            var list = Expression(node.left);
            var input = Expression(node.right);
            bool primitiveKey = nullOnMissing && N(node.right).kind == NodeKind.Name &&
                owner.captures.PrimitiveIndexLocals.Contains(N(node.right).symbol);
            RequireRecordListReceiver(node.left, list, () => primitiveKey
                ? Call("__tsnet_primitive_nonstring_key_text", "!tsnet.string", input)
                : input.Defined == null
                ? Call("__tsnet_number_text", "!tsnet.string", input)
                : Merge(Defined(input), () => Call("__tsnet_number_text", "!tsnet.string", input), () => Text("undefined"), node));
            var key = primitiveKey ? Call("__tsnet_primitive_numeric_key", "f64", input) : NumericValue(input, node);
            var index = ToInt32(key);
            int count = owner.FixedRecordLength(N(node.left).symbol);
            if (count != 0 && MlirPlainClasses.RecordIndexInBounds(N(node.right), count, C))
                return LoadFixedArrayItem(list, index, type);
            var roundTrip = FromInt32(index, false);
            var integral = Instruction($"arith.cmpf oeq, {key.Name}, {roundTrip.Name} : f64", "i1");
            if (count != 0)
            {
                var size = Integer(count);
                var inRange = Instruction($"arith.cmpi ult, {index.Name}, {size.Name} : i32", "i1");
                var valid = Instruction($"arith.andi {integral.Name}, {inRange.Name} : i1", "i1");
                return Merge(valid, () => LoadFixedArrayItem(list, index, type), () => MissingRecord(type), node);
            }
            var invalid = Integer(-1);
            var checkedIndex = Instruction($"arith.select {integral.Name}, {index.Name}, {invalid.Name} : i32", "i32");
            string missing = nullOnMissing ? " {null_on_missing = true}" : "";
            return Instruction($"\"tsnet.clr_list_read\"({list.Name}, {checkedIndex.Name}){missing} : ({list.Type}, i32) -> {type}", type);
        }

        Value LoadFixedArrayItem(Value array, Value index, string element)
        {
            var offset = Instruction($"arith.index_cast {index.Name} : i32 to index", "index");
            return Instruction($"memref.load {array.Name}[{offset.Name}] : {array.Type}", element);
        }

    }
}
