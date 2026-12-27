using System;

namespace Example;

public static class References
{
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
