using System;

namespace Example;

public static class References
{
    private static int storage;
    public static ref int Slot => ref storage;
    public static ref readonly int Current => ref storage;
    public static ref T Identity<T>(ref T input) => ref input;

    public static T Exchange<T>(ref T item, T next)
    {
        T previous = item;
        item = next;
        return previous;
    }

    public static void Replace(ref Meter item, ref Access permission, ref int[] row)
    {
        item = new Meter { Value = item.Value + 1 };
        permission = Access.All;
        row = [row.Length];
    }

    public static void ReplaceMeters(ref Meter[] items) => items = [new Meter()];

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
        byte a = 255;
        sbyte b = -128;
        short c = 32767;
        ushort d = 0;
        char e = '\uffff';
        uint f = uint.MaxValue;
        float g = 16777216;
        Config.References.step(ref a, ref b, ref c, ref d, ref e, ref f, ref g);
        if (a != 0 || b != 127 || c != -32768 || d != 65535 || e != 0 || f != 0 || g != 16777216)
            throw new Exception("Incorrect numeric reference storage");
        (string, int) pair = ("first", 1);
        if (Config.References.exchange(ref pair, ("second", 2)) != ("first", 1) || pair != ("second", 2))
            throw new Exception("Lost generic struct mutation");
        int[] row = [10, 20];
        int[] previous = row;
        int[] next = [30];
        if (Config.References.replaceRow(ref row, next) != previous || row != next)
            throw new Exception("Lost array reference identity");
        int left = 1, right = 2;
        ref readonly int view = ref Config.References.view(in left);
        Config.References.pick(ref left, ref right, true) = 3;
        Config.References.pick(ref left, ref right, false) = 4;
        if (view != 3 || left != 3 || right != 4) throw new Exception("Lost reference return identity");
        System.Reflection.ParameterInfo returned = typeof(Config.References).GetMethod("view").ReturnParameter;
        if (returned.ParameterType != typeof(int).MakeByRefType() ||
            !returned.IsDefined(typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute), false) ||
            Array.IndexOf(returned.GetRequiredCustomModifiers(), typeof(System.Runtime.InteropServices.InAttribute)) < 0)
            throw new Exception("Missing readonly return metadata");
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
