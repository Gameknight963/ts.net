using System;

public abstract partial class JsNumericClassInstance
{
    internal bool MatchesDirectScalarLayout(int count, int references) =>
        count is >= 1 and <= 4 && (uint)references < (1u << count) &&
        DirectScalarLayout() == ((count << 4) | references);

    internal void InitializeScalarFields(JsClassFunction owner, int count, int references,
        double n0, double n1, double n2, double n3, object r0, object r1, object r2, object r3)
    {
        Set(0, n0, r0);
        if (count > 1) Set(1, n1, r1);
        if (count > 2) Set(2, n2, r2);
        if (count > 3) Set(3, n3, r3);
        InitializeDirectClass(owner, (1 << (count * 2)) - 1);

        void Set(int index, double number, object value)
        {
            if ((references & (1 << index)) == 0) WriteNumericField(index, number);
            else TryWriteReferenceField(index, value);
        }
    }
}

public sealed partial class JsClassFunction
{
    internal object TryConstructScalarFields(int count, int references,
        double n0, double n1, double n2, double n3, object r0, object r1, object r2, object r3)
    {
        if (derived || Prototype is not JsNumericClassInstance prototype ||
            !prototype.MatchesDirectScalarLayout(count, references)) return Js.Undefined;
        var instance = (JsNumericClassInstance)factory(Array.Empty<object>());
        instance.InitializeScalarFields(this, count, references, n0, n1, n2, n3, r0, r1, r2, r3);
        return instance;
    }
}

public static partial class Js
{
    public static bool MlirClassStringArgument(object value) => value is string;

    public static object MlirDirectClassPrototype(object target) =>
        target is JsClassFunction klass && klass.CanPackKnownArray() ? klass.Prototype : null;

    public static object MlirConstructScalarFields(object target, int count, int references,
        double n0, double n1, double n2, double n3, object r0, object r1, object r2, object r3)
        => target is JsClassFunction klass
            ? klass.TryConstructScalarFields(count, references, n0, n1, n2, n3, r0, r1, r2, r3)
            : Undefined;
}
