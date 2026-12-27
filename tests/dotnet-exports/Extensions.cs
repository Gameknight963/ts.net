namespace Example;

public interface ILeft { }
public interface IRight { }
public sealed class Pair : ILeft, IRight { }

public static class Extras
{
    public static Box<T> Package<T>(this ILeft value, T item) => new(item);
    public static Pair<T, int> Package<T>(this Pair value, T item) => new(item, 3);
    public static string Side(this ILeft value) => "left";
    public static int Reset(this Counter counter, int value = 7) => counter.Value = value;
    public static string Add(this Counter counter, string label) => label + counter.Value;
    public static string Score(this Batch batch, int start) => "extension";
    public static string Score(this Batch batch, string label) => label + batch.Names;
    public static string Add(this Counter counter, int amount) => "extension";
    public static int Increase(this Counter counter, int amount = 1) => counter.Value += amount;
    public static T Choose<T>(this Counter counter, T left, T right) => counter.Value > 0 ? left : right;
    public static string Wrap(this string text) => "[" + text + "]";
    public static int Adjust(this int value) => value + 2;
    public static T Self<T>(this T value) => value;
}

public static class Alternative
{
    public static string Side(this IRight value) => "right";
    public static string Wrap(this string value) => "<" + value + ">";
}
