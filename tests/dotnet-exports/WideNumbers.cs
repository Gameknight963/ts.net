using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace Example;

public static class WideNumbers
{
    public const ulong Maximum = ulong.MaxValue;
    public const long Precise = 9_007_199_254_740_993L;
    public static long Echo(long value) => value;
    public static ulong Unsigned(ulong value) => value;

    internal static void Check()
    {
        if (Config.Wide.increment(Precise) != Precise + 1 || Config.Wide.increment(long.MaxValue) != long.MinValue ||
            Config.Wide.minimum() != long.MinValue || Config.Wide.signed(0, -1) != -Precise ||
            Config.Wide.negate(Precise) != -Precise || Config.Wide.mask(-1) != 253 ||
            Config.Wide.signedShift(-8, 65) != -4)
            throw new Exception("Incorrect Int64 arithmetic");
        if (Config.Wide.max() != Maximum || Config.Wide.overflow() != 0 ||
            Config.Wide.divide(Maximum, 7) != Maximum / 7 || Config.Wide.remainder(Maximum, 7) != Maximum % 7 ||
            !Config.Wide.high(Maximum) || Config.Wide.high(long.MaxValue) ||
            Config.Wide.shift(Maximum, 127) != 0)
            throw new Exception("Incorrect UInt64 arithmetic");
        try
        {
            Config.Wide.divide(Maximum, 0);
            throw new Exception("Expected divide by zero");
        }
        catch (DivideByZeroException) { }
        try
        {
            Config.Wide.signed(unchecked(long.MinValue - Precise), -1);
            throw new Exception("Expected division overflow");
        }
        catch (OverflowException) { }
        MethodInfo divide = typeof(Config.Wide).GetMethod("divide");
        OpCode[] body = IlInstructions.Read(divide.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (divide.ReturnType != typeof(ulong) || divide.GetParameters().Any(p => p.ParameterType != typeof(ulong)) ||
            !body.Contains(OpCodes.Div_Un) || body.Contains(OpCodes.Conv_R8) || body.Contains(OpCodes.Box))
            throw new Exception("Expected direct unsigned 64-bit division");
    }
}
