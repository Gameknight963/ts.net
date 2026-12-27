using System;

namespace Example;

public delegate void Handler(int value);
public delegate TResult Mapper<T, TResult>(T value);

public class Receiver
{
    public int Calls;
    public int Total;
    public Receiver Self() { Calls++; return this; }
    public virtual void Add(int value) => Total += value;
    public string Format(double value) => "double";
    public void Wrong(float value) { }
    public static int Pick(int value) => value + 1;
    public string Format(int value) => "formatted=" + (Total + value);
    public void Wrong(double value) => Total += (int)value;
}

public sealed class Twice : Receiver
{
    public static double Pick(double value) => value + 2;
    public override void Add(int value) => Total += value * 2;
}

public class Formatter<T>
{
    public virtual T Render<U>(U value) => default;
}

public sealed class Label : Formatter<string>
{
    public override string Render<U>(U value) => "label=" + value;
}

public sealed class PairOfCallbacks(Mapper<int, int> first, Mapper<int, int> second)
{
    public Mapper<int, int> First => first;
    public Mapper<int, int> Second => second;
}

public sealed class Signal
{
    public static T Identity<T>(T value) => value;
    public static T Create<T>(T value) where T : new() => new();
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
        Func<Receiver, Handler> bind = api.GetMethod("bind").CreateDelegate<Func<Receiver, Handler>>();
        Func<Receiver, Mapper<int, string>> map = api.GetMethod("map").CreateDelegate<Func<Receiver, Mapper<int, string>>>();
        Func<Mapper<int, int>> multiplier = api.GetMethod("multiplier").CreateDelegate<Func<Mapper<int, int>>>();
        Func<Signal, int> listen = api.GetMethod("listen").CreateDelegate<Func<Signal, int>>();
        Receiver sink = new Twice();
        Handler bound = bind(sink);
        bound(5);
        bound(6);
        if (!ReferenceEquals(bound.Target, sink) || sink.Calls != 1 || sink.Total != 22 ||
            bound.Method.DeclaringType != typeof(Twice) || map(sink)(2) != "formatted=24")
            throw new Exception("Incorrect CLR delegate receiver or virtual dispatch");
        Mapper<int, int> scale = multiplier();
        if (scale.Target != null || scale(7) != 21 || listen(signal) != 7)
            throw new Exception("Incorrect static delegate or subscription removal");
        Func<Mapper<int, int>> identity = api.GetMethod("identity").CreateDelegate<Func<Mapper<int, int>>>();
        Func<Mapper<int, int>> inherited = api.GetMethod("inherited").CreateDelegate<Func<Mapper<int, int>>>();
        Func<Formatter<string>, Mapper<int, string>> render =
            api.GetMethod("render").CreateDelegate<Func<Formatter<string>, Mapper<int, string>>>();
        Mapper<int, string> label = render(new Label());
        if (identity()(4) != 4 || inherited()(4) != 5 || label(7) != "label=7" ||
            label.Method.DeclaringType != typeof(Label) || label.Method.GetGenericArguments()[0] != typeof(int))
            throw new Exception("Incorrect CLR generic delegate or inherited overload");
        Mapper<int, int> square = api.GetMethod("square").CreateDelegate<Func<Mapper<int, int>>>()();
        Mapper<byte, byte> echo = api.GetMethod("echoByte").CreateDelegate<Func<Mapper<byte, byte>>>()();
        Handler broadcast = api.GetMethod("broadcast").CreateDelegate<Func<Handler>>()();
        int received = 0;
        Handler record = (int value) => received = value;
        Broadcast.Changed += record;
        try { broadcast(41); }
        finally { Broadcast.Changed -= record; }
        if (square(7) != 49 || square.Target != null || !square.Method.IsAssembly || !square.Method.IsStatic ||
            echo(255) != 255 || echo.Method.GetParameters()[0].ParameterType != typeof(byte) ||
            echo.Method.ReturnType != typeof(byte) || received != 42 || broadcast.Method.ReturnType != typeof(void))
            throw new Exception("Incorrect CLR lambda target, signature or dispatch");
        Mapper<double, double> sum = api.GetMethod("sum").CreateDelegate<Func<double, Mapper<double, double>>>()(1);
        if (sum(1.5) != 2.5 || sum(0.5) != 3) throw new Exception("Incorrect captured number");
        Func<int, PairOfCallbacks> pair = api.GetMethod("pair").CreateDelegate<Func<int, PairOfCallbacks>>();
        PairOfCallbacks left = pair(10);
        PairOfCallbacks right = pair(30);
        if (!ReferenceEquals(left.First.Target, left.Second.Target) || ReferenceEquals(left.First.Target, right.First.Target) ||
            left.First.Method.DeclaringType.IsPublic || !left.First.Method.DeclaringType.IsSealed ||
            left.First(2) != 13 || left.Second(5) != 8 || right.Second(1) != 30 || left.First(1) != 9)
            throw new Exception("Incorrect shared or independent CLR delegate state");
        Func<Receiver, Handler> capture = api.GetMethod("capture").CreateDelegate<Func<Receiver, Handler>>();
        Receiver destination = new Twice();
        capture(destination)(8);
        if (destination.Total != 16) throw new Exception("Incorrect captured CLR object");
        Type relay = api.Assembly.GetType("Config.Relay", true);
        object bridge = Activator.CreateInstance(relay, signal);
        System.Reflection.EventInfo sent = relay.GetEvent("Sent");
        System.Reflection.EventInfo changed = relay.GetEvent("Changed");
        int delivered = 0;
        Handler listener = (int n) => delivered += n;
        sent.AddEventHandler(null, listener);
        changed.AddEventHandler(bridge, listener);
        changed.AddEventHandler(bridge, listener);
        Broadcast.Fire(1);
        signal.Fire(2);
        changed.RemoveEventHandler(bridge, listener);
        sent.RemoveEventHandler(null, listener);
        Broadcast.Fire(100);
        signal.Fire(3);
        changed.RemoveEventHandler(bridge, listener);
        signal.Fire(100);
        if (delivered != 8 || sent.EventHandlerType != typeof(Handler) || !sent.AddMethod.IsStatic ||
            changed.AddMethod.IsStatic || !changed.RemoveMethod.IsSpecialName)
            throw new Exception("Incorrect static or instance event forwarding");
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
