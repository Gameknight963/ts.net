using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace Example
{
    public interface ICounts
    {
        const int Start = 3;
        static int Count { get; set; }
        static int Delta = 2;
        static readonly int Limit = 20;
        static int Add(int n) => Count += n;
        int Read();
    }
}

internal static class VolatileFields
{
    internal static void Check(string path)
    {
        MethodInfo method = Assembly.LoadFrom(path).GetType("Sync.Operations", true).GetMethod("change");
        Func<Example.Signals, int> change = method.CreateDelegate<Func<Example.Signals, int>>();
        Example.Signals signal = new() { Value = 8 };
        if (change(signal) != 9 || !Example.Signals.Done || signal.Snapshot() != 11)
            throw new Exception("Field mutations did not reach the C# caller");

        MethodInfo update = method.DeclaringType.GetMethod("update");
        Func<Example.ICounts, int> apply = update.CreateDelegate<Func<Example.ICounts, int>>();
        Example.ICounts counter = (Example.ICounts)Activator.CreateInstance(method.Module.Assembly.GetType("Sync.Counter", true));
        if (apply(counter) != 8 || Example.ICounts.Count != 8 || Example.ICounts.Delta != 5)
            throw new Exception("Incorrect static interface access");
        HashSet<string> operations = [];
        byte[] body = update.GetMethodBody().GetILAsByteArray();
        foreach ((OpCode op, int offset) in IlInstructions.Read(body))
        {
            if (op != OpCodes.Call && op != OpCodes.Ldsfld && op != OpCodes.Stsfld) continue;
            MemberInfo member = update.Module.ResolveMember(BitConverter.ToInt32(body, offset));
            if (member.DeclaringType == typeof(Example.ICounts)) operations.Add(op.Name + " " + member.Name);
        }
        if (!operations.SetEquals(["call set_Count", "stsfld Delta", "ldsfld Delta", "call Add", "ldsfld Limit", "call get_Count"]))
            throw new Exception("Expected direct interface calls and static field operations");

        HashSet<OpCode> accesses = [];
        bool prefix = false;
        byte[] il = method.GetMethodBody().GetILAsByteArray();
        foreach ((OpCode op, int offset) in IlInstructions.Read(il))
        {
            if (op.OperandType == OperandType.InlineField)
            {
                int token = BitConverter.ToInt32(il, offset);
                FieldInfo field = method.Module.ResolveField(token);
                if (field.DeclaringType == typeof(Example.Signals))
                {
                    bool expected = field.Name != nameof(Example.Signals.Normal);
                    byte[] signature = method.Module.ResolveSignature(token);
                    if (prefix != expected || (signature[1] == 0x1f) != expected)
                        throw new Exception($"Incorrect volatile prefix or required modifier for {field.Name}");
                    if (expected) accesses.Add(op);
                }
            }
            else if (prefix) throw new Exception("Misplaced volatile prefix");
            prefix = op == OpCodes.Volatile;
        }
        if (!accesses.SetEquals([OpCodes.Ldfld, OpCodes.Stfld, OpCodes.Ldsfld, OpCodes.Stsfld]))
            throw new Exception("Missing volatile field access");
    }
}
