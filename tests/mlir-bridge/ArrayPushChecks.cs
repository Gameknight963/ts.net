static class ArrayPushChecks
{
    internal static void Check()
    {
        var push = (JsFunction)new JsArray(0).Get("push");
        Func<JsArray>[] factories = [() => new JsArray(0), () => new NumberArray(0),
            () => new TaggedArray(0), () => new ReversibleArray(0)];
        object[] values = [7d, -0d, double.NaN, Js.Undefined, null!, "item", new JsArray(0)];
        foreach (var factory in factories)
        foreach (object value in values)
        foreach (double length in new[] { 0d, 3d, 4294967294d, 4294967295d })
        {
            var direct = factory(); var general = factory();
            direct.Set("length", length); general.Set("length", length);
            var actual = Invoke(() => push.InvokeReceiverArgument1(direct, value));
            var expected = Invoke(() => push.InvokeWithReceiver(general, [value]));
            if (actual.Error != expected.Error || actual.Value?.GetType() != expected.Value?.GetType() ||
                !Same(actual.Value, expected.Value) || direct.Length() != general.Length())
                throw new Exception("Single-item push result changed: " + direct.GetType().Name + "/" + length);
            string key = length.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            if (!Same(direct.Get(key), general.Get(key)) || direct.HasOwn(key) != general.HasOwn(key))
                throw new Exception("Single-item push storage changed: " + direct.GetType().Name + "/" + length);
        }
        Console.WriteLine("PASS single-item push matches general push across array storage and length boundaries");
    }

    static bool Same(object? left, object? right) => left is double a && right is double b
        ? BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b) : Equals(left, right);

    static (object? Value, string? Error) Invoke(Func<object> action)
    {
        try { return (action(), null); }
        catch (Exception error) { return (null, error.GetType().Name + ":" + error.Message); }
    }
}
