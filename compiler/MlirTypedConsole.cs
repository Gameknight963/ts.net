namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    const string ConsoleStrings = "memref<?x!tsnet.string>";

    sealed partial class Body
    {
        Value LogTypedArguments(Node call)
        {
            var arguments = new List<Value>();
            for (int id = call.children; id != 0; id = N(id).next)
            {
                if (N(id).kind == NodeKind.Spread)
                    throw RejectTyped(N(id), "Spread console arguments require the compatibility path");
                arguments.Add(Expression(id));
            }

            if (arguments.Count == 0)
                Effect("__tsnet_log_string", Text(""));
            else
            {
                var count = Instruction($"arith.constant {arguments.Count} : index", "index");
                var strings = Instruction($"memref.alloc({count.Name}) : {ConsoleStrings}", ConsoleStrings);
                for (int i = 0; i < arguments.Count; i++)
                {
                    var text = ConsoleText(arguments[i], call);
                    var index = Instruction($"arith.constant {i} : index", "index");
                    Line($"memref.store {text.Name}, {strings.Name}[{index.Name}] : {ConsoleStrings}");
                }
                Effect("__tsnet_log_string", Call("__tsnet_join_strings", "!tsnet.string", Text(" "), strings));
            }
            return new("", "void");
        }

        Value ConsoleText(Value value, Node call)
        {
            if (value.Missing || value.Type == "void") return Text("undefined");
            if (value.Type == "!tsnet.optional_string") value = Unpack(value);
            if (value.Type == PrimitiveValueStorage)
                return Call("__tsnet_primitive_console_text", "!tsnet.string", value);
            if (value.Addition is {} addition)
                return Merge(addition.IsString, () => Concat(addition.Left, addition.Right, call), () => Text("NaN"), call);
            if (value.Type is "!tsnet.string" or "i1") return StringValue(value, call);
            if (value.Type != "f64")
                throw RejectTyped(call, "Console arguments must have typed scalar values");

            var text = Call("__tsnet_console_number_text", "!tsnet.string", value);
            if (value.Defined == null) return text;
            var missing = Text("undefined");
            return Instruction($"arith.select {value.Defined}, {text.Name}, {missing.Name} : !tsnet.string", "!tsnet.string");
        }
    }
}
