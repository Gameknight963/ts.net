using System.Diagnostics.CodeAnalysis;

namespace Example;

public class NamedItem
{
    public static int Trace;
    public required string Name { get; init { field = value; Trace = Trace * 10 + 3; } }
}

public sealed class Item : NamedItem
{
    public required int Rank;
    public int Size { get; init; }
    public int Count { get; set; }
    public Item(int size) { Size = size; Trace = 1; }

    [SetsRequiredMembers]
    public Item() { Name = "default"; Rank = 7; }

    public static string Caption() { Trace = Trace * 10 + 2; return "five"; }
    public static int Score() { Trace = Trace * 10 + 4; return 8; }
}

public sealed class Bundle
{
    public int Count { get; init; }
    public Bundle(params int[] values) { Count = values.Length; }
}
