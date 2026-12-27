#if OTHER_VERSION
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]
#endif

namespace Moving;

public class Packet(int value)
{
    public int Value { get; } = value;
    public sealed class Tag(int code) { public int Code { get; } = code; }
}

public class Box<T>(T item) { public T Item { get; } = item; }
public static class Extras { public static int Code(this Packet item) => item.Value; }

#if DESTINATION
public sealed class Unrelated { }
#endif
