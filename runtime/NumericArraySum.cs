using System;

public sealed partial class TaggedArray
{
    internal double? TrySumNumbers(double? initial)
    {
        if (TryTags(length) == null || length > numbers.Length) return null;
        double sum = Js.NumberValue(initial);
        bool found = false;
        for (int i = 0; i < (int)length; i++)
            if (tags[i] == 1) {sum += numbers[i]; found = true;}
        // With no additions, preserve undefined and negative zero as well.
        return found ? sum : initial;
    }
}

public static partial class Js
{
    // Called after intrinsic iterator selection, for a body with no user calls.
    public static double? TrySumNumericArray(object receiver, double? initial) =>
        receiver is TaggedArray array ? array.TrySumNumbers(initial) : null;

    public static double? MlirTrySumPureArray(object receiver, double initial, bool invoke)
    {
        if (receiver is not JsArray array || array.GetType() != typeof(JsArray) && (invoke || array is not (NumberArray or TaggedArray)))
            return null;
        double length = array.Length();
        if (length <= 0 || length > int.MaxValue) return null;
        int count = (int)length;
        double sum = initial;
        if (!invoke && array.CanUseElementStorage) {
            var packed = array switch {
                NumberArray numeric => numeric.TryPacked(count),
                TaggedArray tagged => tagged.TryPackedNumbers(count),
                _ => null
            };
            if (packed != null) {
                foreach (double value in packed.AsSpan(0, count)) sum += value;
                return sum;
            }
        }
        if (array.ClassElementStorage() is not { } storage) return null;
        if (invoke) {
            foreach (object value in storage.AsSpan(0, count)) {
                if (value is not MlirFixedNumberCallable callable) return null;
                sum += callable.Number.GetValueOrDefault(double.NaN);
            }
        } else {
            foreach (object value in storage.AsSpan(0, count)) {
                if (value is not double number) return null;
                sum += number;
            }
        }
        return sum;
    }
}
