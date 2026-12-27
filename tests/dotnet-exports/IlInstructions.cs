using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

internal static class IlInstructions
{
    internal static IEnumerable<(OpCode Code, int Operand)> Read(byte[] il)
    {
        Dictionary<ushort, OpCode> codes = [];
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            if (field.GetValue(null) is OpCode code) codes[unchecked((ushort)code.Value)] = code;

        for (int offset = 0; offset < il.Length;)
        {
            ushort key = il[offset++];
            if (key == 0xfe) key = (ushort)(0xfe00 | il[offset++]);
            OpCode op = codes[key];
            yield return (op, offset);
            offset += op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.ShortInlineR => 4,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
                _ => 4
            };
        }
    }
}
