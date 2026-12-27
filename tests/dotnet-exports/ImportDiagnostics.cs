using System;

namespace Example;

public static unsafe class NativeOnly
{
    public static int Run(delegate* unmanaged<int, int> fn, int value) => fn(value);
}

public sealed class MixedApi
{
    public static int Read(int value) => value;
    public static int Read(ReadOnlySpan<byte> bytes) => bytes.Length;
    public static void Write(Span<byte> bytes) => bytes.Clear();
    public ReadOnlySpan<int> Items() => [];
    public unsafe delegate*<int, int> Callback;
}
