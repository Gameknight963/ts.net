using System;

namespace Example;

public static class References
{
    public static void Double(in int input, out int output) => output = input * 2;

    public static int Change(ref int left, ref int right)
    {
        left++;
        right += left;
        return left;
    }

    public static void Update(ref double amount, ref bool flag, ref string text)
    {
        amount *= 2;
        flag = !flag;
        text += "!";
    }

    public static void Check()
    {
        int value = 4;
        Config.References.relay(in value, out int result);
        if (result != 8) throw new Exception("Forwarding in/out failed");
        Config.References.twice(-1, out result);
        if (result != 0) throw new Exception("Early return did not assign the output");
        System.Reflection.ParameterInfo[] signature = typeof(Config.References).GetMethod("twice").GetParameters();
        if (!signature[0].IsIn || !signature[1].IsOut ||
            !signature[0].IsDefined(typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute), false))
            throw new Exception("Missing in/out metadata");
        if (Config.References.forward(ref value) != 10 || value != 10)
            throw new Exception("A forwarded ref lost its alias");
        double amount = 1.25;
        bool flag = false;
        string text = "ok";
        Config.References.update(ref amount, ref flag, ref text);
        if (amount != 2.5 || !flag || text != "ok!")
            throw new Exception("Ref writes were lost");
        try
        {
            Config.References.beforeFailure(ref value, 0);
            throw new Exception("Expected division by zero");
        }
        catch (DivideByZeroException) when (value == 42) { }
    }
}
