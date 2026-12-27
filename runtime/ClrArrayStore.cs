using System;

public static class ClrArrayStore
{
    public static void Set(Array array, int i, int j, object value)
    {
        try { array.SetValue(value, i, j); }
        catch (InvalidCastException) { throw new ArrayTypeMismatchException(); }
    }

    public static void Set(Array array, int i, int j, int k, object value)
    {
        try { array.SetValue(value, i, j, k); }
        catch (InvalidCastException) { throw new ArrayTypeMismatchException(); }
    }

    public static void Set(Array array, int[] indices, object value)
    {
        try { array.SetValue(value, indices); }
        catch (InvalidCastException) { throw new ArrayTypeMismatchException(); }
    }
}
