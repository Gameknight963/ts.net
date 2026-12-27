using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace Example;

public static class WideNumbers
{
    public const ulong Maximum = ulong.MaxValue;
    public const long Precise = 9_007_199_254_740_993L;
    public static void Clear(ref Wide value) => value = Wide.Zero;
    public static Wide Accept(Wide value) => value;
    public static WideMask Mask(WideMask value) => value;
    public static nint[] Addresses(params nint[] values) => values;
    public static nuint LastAddress() => nuint.MaxValue;
    public static int Width(nint value) => 1;
    public static int Width(long value) => 2;
    public static long Default(long value = Precise) => value;
    public static ulong DefaultUnsigned(ulong value = Maximum) => value;
    public static long Echo(long value) => value;
    public static ulong Unsigned(ulong value) => value;

    public static ulong[] Values(params ulong[] values) => values;
    public static T[] Same<T>(T[] values) => values;
    public static long[][] Rows() => [[Precise]];
    public static long[,] Matrix() => new long[1, 2];

    internal static void Check()
    {
        nint address = nint.MaxValue;
        nint[] addresses = [0];
        if (Config.Wide.advance(address) != nint.MinValue || Config.Wide.half(nuint.MaxValue) != (nuint)nint.MaxValue ||
            Config.Wide.update(ref address, addresses) != nint.MinValue || address != -3 || addresses[0] != nint.MinValue)
            throw new Exception("Incorrect native integer operation");
        MethodInfo update = typeof(Config.Wide).GetMethod("update");
        OpCode[] operations = IlInstructions.Read(update.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (update.ReturnType != typeof(nint) || update.GetParameters()[0].ParameterType != typeof(nint).MakeByRefType() ||
            !operations.Contains(OpCodes.Ldind_I) || !operations.Contains(OpCodes.Stind_I) ||
            !operations.Contains(OpCodes.Ldelem_I) || !operations.Contains(OpCodes.Stelem_I))
            throw new Exception("Expected native integer reference and array access");
        ParameterInfo[] parameters = typeof(Config.Wide).GetMethod("bounds").GetParameters();
        if (!Config.Wide.bounds() || Config.Wide.bounds(high: 0) || !Config.Wide.localBounds() ||
            !Equals(parameters[0].DefaultValue, long.MinValue) || !Equals(parameters[1].DefaultValue, Maximum))
            throw new Exception("Incorrect 64-bit parameter defaults");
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
        ulong[] values = [Maximum, 0];
        if (Config.Wide.bump(values, 0) != 0 || values[0] != 0) throw new Exception("Lost UInt64 array mutation");
        long[] row = [0];
        long[,] matrix = Matrix();
        if (Config.Wide.copy(row, matrix) != row || row[0] != Precise || matrix[0, 1] != Precise + 1)
            throw new Exception("Incorrect Int64 array storage");
        MethodInfo divide = typeof(Config.Wide).GetMethod("divide");
        OpCode[] body = IlInstructions.Read(divide.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (divide.ReturnType != typeof(ulong) || divide.GetParameters().Any(p => p.ParameterType != typeof(ulong)) ||
            !body.Contains(OpCodes.Div_Un) || body.Contains(OpCodes.Conv_R8) || body.Contains(OpCodes.Box))
            throw new Exception("Expected direct unsigned 64-bit division");
    }
}
