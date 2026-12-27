using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

internal static class VolatileFields
{
    internal static void Check(string path)
    {
        MethodInfo method = Assembly.LoadFrom(path).GetType("Sync.Operations", true).GetMethod("change");
        Func<Example.Signals, int> change = method.CreateDelegate<Func<Example.Signals, int>>();
        Example.Signals signal = new() { Value = 8 };
        if (change(signal) != 9 || !Example.Signals.Done || signal.Snapshot() != 11)
            throw new Exception("Field mutations did not reach the C# caller");

        Dictionary<ushort, OpCode> codes = [];
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            if (field.GetValue(null) is OpCode code) codes[unchecked((ushort)code.Value)] = code;

        HashSet<OpCode> accesses = [];
        bool prefix = false;
        byte[] il = method.GetMethodBody().GetILAsByteArray();
        for (int offset = 0; offset < il.Length;)
        {
            ushort key = il[offset++];
            if (key == 0xfe) key = (ushort)(0xfe00 | il[offset++]);
            OpCode op = codes[key];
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
            offset += op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
                _ => 4
            };
        }
        if (!accesses.SetEquals([OpCodes.Ldfld, OpCodes.Stfld, OpCodes.Ldsfld, OpCodes.Stsfld]))
            throw new Exception("Missing volatile field access");
    }
}
