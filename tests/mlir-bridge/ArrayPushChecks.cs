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
        CheckTypedMixedPush();
        Console.WriteLine("PASS single-item push matches general push across array storage and length boundaries");
    }

    static void CheckTypedMixedPush()
    {
        var array = TypedNumberStringArray.Create(0);
        PrimitiveValue[] values =
        [
            PrimitiveValue.Number(3), PrimitiveValue.String(""), PrimitiveValue.Null(),
            PrimitiveValue.Boolean(false), PrimitiveValue.Undefined(), PrimitiveValue.String("last")
        ];
        if (TypedNumberStringArray.PushNumber(array, 3) != 1 || TypedNumberStringArray.PushString(array, "") != 2)
            throw new Exception("Mixed push did not advance the length");
        for (int i = 2; i < values.Length; i++)
            if (TypedNumberStringArray.PushPrimitive(array, values[i]) != i + 1)
                throw new Exception("Mixed push did not advance the length while growing");
        for (int i = 0; i < values.Length; i++)
            if (!PrimitiveValue.StrictEquals(TypedNumberStringArray.ReadValue(array, i), values[i]))
                throw new Exception("Mixed push lost an element while growing");
        TypedNumberStringArray.DiscardPop(array);
        if (TypedNumberStringArray.Length(array) != values.Length - 1 ||
            !PrimitiveValue.IsUndefined(TypedNumberStringArray.ReadValue(array, values.Length - 1)))
            throw new Exception("Mixed pop did not remove the trailing entry");

        var sparse = TypedNumberStringArray.Create(uint.MaxValue - 1);
        if (TypedNumberStringArray.PushNumber(sparse, 7) != uint.MaxValue ||
            !PrimitiveValue.StrictEquals(TypedNumberStringArray.ReadValue(sparse, uint.MaxValue - 1), PrimitiveValue.Number(7)) ||
            !PrimitiveValue.IsUndefined(TypedNumberStringArray.ReadValue(sparse, uint.MaxValue - 2)))
            throw new Exception("Mixed push lost the last valid array index or its preceding hole");
        var overflow = Invoke(() => TypedNumberStringArray.PushString(sparse, "overflow"));
        if (overflow.Error != "InvalidOperationException:Invalid array length" ||
            TypedNumberStringArray.Length(sparse) != uint.MaxValue ||
            !PrimitiveValue.StrictEquals(TypedNumberStringArray.ReadValue(sparse, uint.MaxValue), PrimitiveValue.String("overflow")))
            throw new Exception("Mixed push did not write the non-index property before reporting overflow");
    }

    static bool Same(object? left, object? right) => left is double a && right is double b
        ? BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b) : Equals(left, right);

    static (object? Value, string? Error) Invoke(Func<object> action)
    {
        try { return (action(), null); }
        catch (Exception error) { return (null, error.GetType().Name + ":" + error.Message); }
    }
}
