namespace Example;

public static class Extras
{
    public static int Increase(this Counter counter, int amount = 1) => counter.Value += amount;
    public static T Choose<T>(this Counter counter, T left, T right) => counter.Value > 0 ? left : right;
    public static string Wrap(this string text) => "[" + text + "]";
    public static int Adjust(this int value) => value + 2;
    public static T Self<T>(this T value) => value;
}

public static class Alternative
{
    public static string Wrap(this string value) => "<" + value + ">";
}
