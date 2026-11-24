using System.Reflection;
using System.Text;

static class ByReferences
{
    internal static void Check()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true)) {
            void Command(int code, int id, params int[] values) {
                writer.Write(code); writer.Write(id);
                foreach (int value in values) writer.Write(value);
            }
            void Text(string value) {byte[] bytes = Encoding.UTF8.GetBytes(value); writer.Write(bytes.Length); writer.Write(bytes);}
            void Instruction(int method, int code, int operand = 0) => Command(8, method, code, operand);
            void Method(int id, int result, int[] parameters, string name) {
                Command(5, id, 3, 0x96, result, parameters.Length);
                foreach (int parameter in parameters) writer.Write(parameter);
                Text(name);
            }
            writer.Write(0x314c4954); Text("ByRefTests");
            Command(1, 1); Text("System.Runtime"); Text("System"); Text("Object");
            Command(1, 2); Text(typeof(ByReferenceTargets).Assembly.GetName().Name!); Text(""); Text(nameof(ByReferenceTargets));
            Command(2, 3, 0x181); Text("ByRefChecks"); writer.Write(1);
            Command(17, 4, -3); Command(17, 5, -10);
            Command(6, 6, 2, 0, -1, 1, 4); Text("Increment");
            Command(6, 7, 2, 0, -1, 1, 5); Text("Increment");
            Method(10, -3, [], "Local"); Command(7, 10, -3);
            Command(9, 10); writer.Write(2d);
            Instruction(10, 0xfe0e, 0); Instruction(10, 0xfe0d, 0); Instruction(10, 0x28, 6);
            Instruction(10, 0xfe0c, 0); Instruction(10, 0x2a);
            Method(11, -3, [-3], "Argument");
            Instruction(11, 0xfe0a, 0); Instruction(11, 0x28, 6); Instruction(11, 0xfe09, 0); Instruction(11, 0x2a);
            Method(12, -10, [-10], "NullableLocal"); Command(7, 12, -10);
            Instruction(12, 0xfe09, 0); Instruction(12, 0xfe0e, 0); Instruction(12, 0xfe0d, 0);
            Instruction(12, 0x28, 7); Instruction(12, 0xfe0c, 0); Instruction(12, 0x2a);
            Method(13, -10, [-10], "NullableArgument");
            Instruction(13, 0xfe0a, 0); Instruction(13, 0x28, 7); Instruction(13, 0xfe09, 0); Instruction(13, 0x2a);
            Method(14, -6, [], "Main"); Instruction(14, 0x20); Instruction(14, 0x2a);
            Method(15, -1, [4], "Set");
            Command(18, 15, 1, (int)ParameterAttributes.Out);
            Instruction(15, 0xfe09, 0); Command(9, 15); writer.Write(9d);
            Instruction(15, 0x57); Instruction(15, 0x2a);
            Method(16, -3, [], "IndirectStore"); Command(7, 16, -3);
            Command(19, 16, (int)MethodImplAttributes.NoInlining);
            Instruction(16, 0xfe0d, 0); Instruction(16, 0x28, 15);
            Instruction(16, 0xfe0c, 0); Instruction(16, 0x2a);
            Method(17, -1, [-3, 4], "SecondOut");
            Command(18, 17, 2, (int)ParameterAttributes.Out);
            Instruction(17, 0xfe09, 1); Instruction(17, 0xfe09, 0); Instruction(17, 0x57); Instruction(17, 0x2a);
            Method(18, -3, [], "SecondStore"); Command(7, 18, -3);
            Command(9, 18); writer.Write(11d);
            Instruction(18, 0xfe0d, 0); Instruction(18, 0x28, 17);
            Instruction(18, 0xfe0c, 0); Instruction(18, 0x2a);
            Command(11, 14);
        }
        stream.Position = 0;
        byte[] image = new AssemblyPlan(new BinaryReader(stream)).Build();
        var type = Assembly.Load(image).GetType("ByRefChecks")!;
        if ((type.GetMethod("IndirectStore")!.GetMethodImplementationFlags() & MethodImplAttributes.NoInlining) == 0 ||
            (type.GetMethod("Argument")!.GetMethodImplementationFlags() & MethodImplAttributes.NoInlining) != 0)
            throw new Exception("Method implementation flags leaked or were omitted");
        if (type.GetMethod("IndirectStore")!.CreateDelegate<Func<double>>()() != 9)
            throw new Exception("Indirect double store did not update its target");
        if (type.GetMethod("SecondStore")!.CreateDelegate<Func<double>>()() != 11 ||
            !type.GetMethod("Set")!.GetParameters()[0].IsOut ||
            !type.GetMethod("SecondOut")!.GetParameters()[1].IsOut ||
            type.GetMethod("SecondOut")!.GetParameters()[0].IsOut ||
            type.GetMethod("Argument")!.GetParameters()[0].IsOut ||
            type.GetMethod("NullableArgument")!.GetParameters()[0].IsOut ||
            type.GetMethod("IndirectStore")!.GetParameters().Length != 0)
            throw new Exception("Parameter annotations leaked between methods or positions");
        if (type.GetMethod("Local")!.CreateDelegate<Func<double>>()() != 5 ||
            type.GetMethod("Argument")!.CreateDelegate<Func<double, double>>()(4) != 7)
            throw new Exception("Managed double references did not update local/argument storage");
        foreach (string method in new[] {"NullableLocal", "NullableArgument"}) {
            var invoke = type.GetMethod(method)!.CreateDelegate<Func<double?, double?>>();
            if (invoke(null) != 3 || invoke(4) != 7) throw new Exception("Managed nullable references changed storage");
        }
        Console.WriteLine("PASS managed by-reference signatures and local/argument addresses");
    }
}

public static class ByReferenceTargets
{
    public static void Increment(ref double value) => value += 3;
    public static void Increment(ref double? value) => value = (value ?? 0) + 3;
}
