using System.Runtime.CompilerServices;

public static partial class Js
{
    // The compiler proves that these bodies ignore their receiver and cannot
    // invalidate cached storage. Numeric result checks still occur on invocation.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static JsFunction TryPureNumberCallback(object value) =>
        value is JsFunction function && function.HasPureNumericBody() ? function : null;

    // A separate frame prevents cold JIT spill slots from retaining obsolete
    // backing arrays when an ordinary callback discards them during fallback.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int SumPureNumberCallbacks(object source, int start, ref double total)
    {
        if (source is not JsArray array || array.ClassElementStorage() is not { } buffer) return start;
        int length = (int)array.ElementCount, next = start;
        for (; next < length; next++) {
            var callback = TryPureNumberCallback(buffer[next]);
            if (callback is null) break;
            double previous = total;
            total = previous + NumberValue(callback.InvokeNumber0());
        }
        return next;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int SumPureNumberCallbacks(object source, int start, ref double? total)
    {
        if (source is not JsArray array || array.ClassElementStorage() is not { } buffer) return start;
        int length = (int)array.ElementCount, next = start;
        for (; next < length; next++) {
            var callback = TryPureNumberCallback(buffer[next]);
            if (callback is null) break;
            double previous = NumberValue(total);
            total = WrapNumber(previous + NumberValue(callback.InvokeNumber0()));
        }
        return next;
    }

    // The compiler excludes captures and enclosing source exception handlers,
    // so a throwing invocation cannot expose this accumulator after unwinding.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int SumPureNumberCallbacksDeferred(object source, int start, ref double total)
    {
        if (source is not JsArray array || array.ClassElementStorage() is not { } buffer) return start;
        int length = (int)array.ElementCount, next = start;
        double sum = total;
        for (; next < length; next++) {
            var callback = TryPureNumberCallback(buffer[next]);
            if (callback is null) break;
            sum += NumberValue(callback.InvokeNumber0());
        }
        total = sum;
        return next;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int SumPureNumberCallbacksDeferred(object source, int start, ref double? total)
    {
        if (source is not JsArray array || array.ClassElementStorage() is not { } buffer) return start;
        int length = (int)array.ElementCount, next = start;
        double sum = NumberValue(total);
        for (; next < length; next++) {
            var callback = TryPureNumberCallback(buffer[next]);
            if (callback is null) break;
            sum += NumberValue(callback.InvokeNumber0());
        }
        if (next > start) total = WrapNumber(sum);
        return next;
    }
}
