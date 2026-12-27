using System;

namespace Example;

public delegate void Handler(int value);
public delegate TResult Mapper<T, TResult>(T value);

public sealed class Signal
{
    public event Handler Changed;
    public int Total;
    public Handler Capture() => Add;
    public Mapper<int, string> Format() => value => "value=" + value;
    public void Fire(int value) => Changed?.Invoke(value);
    void Add(int value) => Total += value;

    public static void Check(Type api)
    {
        Func<Signal, Handler, Handler> wire = api.GetMethod("wire").CreateDelegate<Func<Signal, Handler, Handler>>();
        Func<Mapper<int, string>, int, string> convert = api.GetMethod("convert").CreateDelegate<Func<Mapper<int, string>, int, string>>();
        Signal signal = new();
        Handler handler = signal.Capture();
        Handler result = wire(signal, handler);
        signal.Fire(10);
        Broadcast.Fire(100);
        if (!ReferenceEquals(handler, result) || signal.Total != 21 || convert(signal.Format(), 7) != "value=7")
            throw new Exception("Incorrect delegate identity, invocation or event removal");
    }
}

public interface IReport { }

public class ReportBase
{
    public static int Default() => 3;
    public int Read() => 4;
}

public class Report : ReportBase, IReport { }

public static class ReportExtensions
{
    public static int Read(this IReport report, Handler handler)
    {
        handler(2);
        return 5;
    }
}

public static class Broadcast
{
    public static event Handler Changed;
    public static void Fire(int value) => Changed?.Invoke(value);
}
