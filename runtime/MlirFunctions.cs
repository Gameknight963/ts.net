using System;
using System.Runtime.CompilerServices;

public delegate object MlirFunctionBody(object environment, object receiver, object arguments);
public delegate object MlirNumber1Body(object environment, object receiver, double? value);
public delegate double? MlirNumberToNumberBody(object environment, object receiver, double? value);
public delegate double? MlirNumber0Body(object environment, object receiver);
public delegate double? MlirNumberCaptureBody(double captured, double? value);
public delegate double? MlirValueNumber2Body(object environment, object receiver, object first, double? second);

public abstract class MlirCallableBase(object environment, string name, int length, string source)
    : JsMethodFunction(null, null, name, length)
{
    TsObject home;
    internal override void SetObjectHome(TsObject value) => home = value;
    protected object Environment => environment;
    protected object Receiver(object receiver) => home == null ? receiver : new JsObjectMethodReceiver(home, receiver);
    public override string GetSourceText() => source;
}

public class MlirCallable(MlirFunctionBody body, object environment, string name, int length, string source)
    : MlirCallableBase(environment, name, length, source)
{
    public override object InvokeWithReceiver(object receiver, object[] arguments)
        => body(Environment, Receiver(receiver), arguments);
    public override object InvokeArgument1(object value) => InvokeReceiverArgument1(Js.Undefined, value);
    public override object InvokeContinuation(object value) => InvokeReceiverArgument1(Js.Undefined, value);
}

public abstract class MlirNumberPairCallable : MlirCallable
{
    protected MlirNumberPairCallable(MlirFunctionBody body, object environment, string name, int length, string source, bool ordinary)
        : base(body, environment, name, length, source)
    {
        if (ordinary) Js.MarkFunctionPrototype(this);
    }
    public sealed override bool SupportsArrayNumber() => true;
    public sealed override bool SupportsNumberResult() => true;
    public abstract override double? InvokeNumber2(double? first, double? second);
    public sealed override object InvokeArrayNumber(object receiver, double first, double second, object source) =>
        Js.BoxNumber(InvokeNumber2(first, second));
}

public class MlirNumberToNumberCallable(MlirFunctionBody body, MlirNumberToNumberBody numberBody, object environment, string name, int length, string source)
    : MlirCallable(body, environment, name, length, source)
{
    internal double? Number(object receiver, double? value) => numberBody(Environment, Receiver(receiver), value);
    internal object EnvironmentIfAdapterMatches(MlirNumberToNumberBody expected) =>
        ReferenceEquals(numberBody, expected) ? Environment : null;
    public override object InvokeReceiverNumber1(object receiver, double? value) => Js.BoxNumber(Number(receiver, value));
    public override object InvokeReceiverArgument1(object receiver, object value) => InvokeReceiverNumber1(receiver, Js.MlirCheckedNumber(value));
}

public class MlirNumber1Callable(MlirFunctionBody body, MlirNumber1Body numberBody, object environment, string name, int length, string source)
    : MlirCallable(body, environment, name, length, source)
{
    public override object InvokeReceiverNumber1(object receiver, double? value) => numberBody(Environment, Receiver(receiver), value);
    public override object InvokeReceiverArgument1(object receiver, object value) => InvokeReceiverNumber1(receiver, Js.MlirCheckedNumber(value));
}

public abstract class MlirArrayValue1Callable : MlirNumber1Callable
{
    protected MlirArrayValue1Callable(MlirFunctionBody body, MlirNumber1Body numberBody, object environment, string name, int length, string source, bool ordinary)
        : base(body, numberBody, environment, name, length, source)
    {
        if (ordinary) Js.MarkFunctionPrototype(this);
    }
    public sealed override bool SupportsArrayNumber() => true;
    public abstract override object InvokeArrayNumber(object receiver, double first, double second, object source);
}

public abstract class MlirArrayNumber1Callable : MlirNumberToNumberCallable
{
    protected MlirArrayNumber1Callable(MlirFunctionBody body, MlirNumberToNumberBody numberBody, object environment, string name, int length, string source, bool ordinary)
        : base(body, numberBody, environment, name, length, source)
    {
        if (ordinary) Js.MarkFunctionPrototype(this);
    }
    public sealed override bool SupportsArrayNumber() => true;
    public sealed override bool SupportsNumberResult() => true;
    public abstract override double? InvokeNumber2(double? first, double? second);
    public sealed override object InvokeArrayNumber(object receiver, double first, double second, object source) =>
        Js.BoxNumber(InvokeNumber2(first, second));
}

public static partial class Js
{
    sealed class MlirValue1Callable(MlirFunctionBody body, MlirFunctionBody valueBody, object environment, string name, int length, string source)
        : MlirCallable(body, environment, name, length, source)
    {
        internal object EnvironmentIfAdapterMatches(MlirFunctionBody expected) =>
            ReferenceEquals(valueBody, expected) ? Environment : null;
        public override object InvokeReceiverArgument1(object receiver, object value) => valueBody(Environment, Receiver(receiver), value);
    }
    // This shape has no observable arguments. General calls still evaluate
    // their arguments, then box the same numeric result as a typed call.
    sealed class MlirNumber0Callable(MlirNumber0Body body, object environment, string name, int length, string source)
        : MlirCallableBase(environment, name, length, source)
    {
        internal double? Number(object receiver) => body(Environment, Receiver(receiver));
        public override object InvokeWithReceiver(object receiver, object[] arguments) => BoxNumber(Number(receiver));
        public override object InvokeReceiver0(object receiver) => BoxNumber(Number(receiver));
        public override object InvokeReceiverArgument1(object receiver, object value) => InvokeReceiver0(receiver);
        public override object InvokeArgument1(object value) => InvokeReceiver0(Undefined);
        public override object InvokeContinuation(object value) => InvokeReceiver0(Undefined);
        public override double? InvokeMethodNumber0(object receiver) => Number(receiver);
    }
    sealed class MlirNumberFieldCallable(MlirNumber0Body body, object environment, string name, int length, string source, string fieldName)
        : MlirCallableBase(environment, name, length, source)
    {
        internal string Field => fieldName;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal double? Number(object receiver) => receiver is JsNumericClassInstance instance && instance.TryReadOwnRawNumber(fieldName, out double value)
            ? value : body(Environment, Receiver(receiver));
        public override object InvokeWithReceiver(object receiver, object[] arguments) => BoxNumber(Number(receiver));
        public override object InvokeReceiver0(object receiver) => BoxNumber(Number(receiver));
        public override object InvokeReceiverArgument1(object receiver, object value) => InvokeReceiver0(receiver);
        public override object InvokeArgument1(object value) => InvokeReceiver0(Undefined);
        public override object InvokeContinuation(object value) => InvokeReceiver0(Undefined);
        public override double? InvokeMethodNumber0(object receiver) => Number(receiver);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object MlirClassProjectionMethod(object row, object previous, string method, string field)
    {
        if (row is not JsNumericClassInstance instance || instance.ProjectionLayoutToken() is not { } layout)
            return Undefined;
        if (ReferenceEquals(layout, previous)) return layout;

        return MatchClassProjectionMethod(instance, method, field, layout);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static object MatchClassProjectionMethod(JsNumericClassInstance row, string method, string field, object layout)
        => GetClassMethodData(row, method) is MlirNumberFieldCallable callable && callable.Field == field
            ? layout : Undefined;
    sealed class MlirFixedNumberCallable(double value, string name, string source) : JsMethodFunction(null, null, name, 0)
    {
        internal double Number => value;
        public override string GetSourceText() => source;
        public override object InvokeWithReceiver(object receiver, object[] arguments) => BoxNumber(value);
        public override object InvokeReceiver0(object receiver) => BoxNumber(value);
        public override object InvokeReceiverArgument1(object receiver, object argument) => BoxNumber(value);
        public override object InvokeArgument1(object argument) => BoxNumber(value);
        public override object InvokeContinuation(object argument) => BoxNumber(value);
        public override double? InvokeMethodNumber0(object receiver) => value;
    }
    sealed class MlirNumericCaptureCallable(MlirNumberCaptureBody body, double captured, string name, string source)
        : JsMethodFunction(null, null, name, 1)
    {
        internal double? Number(double? value) => body(captured, value);
        public override string GetSourceText() => source;
        public override object InvokeWithReceiver(object receiver, object[] arguments) => InvokeArgument1(FunctionArgument(arguments, 0));
        public override object InvokeReceiverNumber1(object receiver, double? value) => BoxNumber(Number(value));
        public override object InvokeReceiverArgument1(object receiver, object value) => InvokeArgument1(value);
        public override object InvokeArgument1(object value) => BoxNumber(Number(MlirCheckedNumber(value)));
        public override object InvokeContinuation(object value) => InvokeArgument1(value);
    }
    sealed class MlirValueNumber2Callable(MlirFunctionBody body, MlirValueNumber2Body numberBody, object environment, string name, int length, string source)
        : MlirCallable(body, environment, name, length, source)
    {
        internal object EnvironmentIfAdapterMatches(MlirValueNumber2Body expected) =>
            ReferenceEquals(numberBody, expected) ? Environment : null;
        internal double? Number(object receiver, object first, double? second, bool isMethod) =>
            numberBody(Environment, Receiver(isMethod ? SuperReceiver(receiver) : Undefined), first, second);
        public override double? InvokeValueNumber(object receiver, object first, double? second, bool isMethod) =>
            Number(receiver, first, second, isMethod);
        public override double? InvokeValuePairNumber(object receiver, object first, object second, bool isMethod) =>
            Number(receiver, first, MlirCheckedNumber(second), isMethod);
    }

    public static object MlirFunction(MlirFunctionBody body, object environment, string name, int length, string source, bool ordinary)
    {
        var function = new MlirCallable(body, environment, name, length, source);
        return ordinary ? MarkFunctionPrototype(function) : function;
    }
    public static object MlirFunctionNumber1(MlirFunctionBody body, MlirNumber1Body numberBody, object environment, string name, int length, string source, bool ordinary)
    {
        var function = new MlirNumber1Callable(body, numberBody, environment, name, length, source);
        return ordinary ? MarkFunctionPrototype(function) : function;
    }
    public static object MlirFunctionNumberToNumber(MlirFunctionBody body, MlirNumberToNumberBody numberBody, object environment, string name, int length, string source, bool ordinary)
    {
        var function = new MlirNumberToNumberCallable(body, numberBody, environment, name, length, source);
        return ordinary ? MarkFunctionPrototype(function) : function;
    }
    public static object MlirCallFunctionNumber1(object target, double? value) => target switch {
        MlirNumber1Callable function => function.InvokeReceiverNumber1(Undefined, value),
        MlirNumberToNumberCallable function => BoxNumber(function.Number(Undefined, value)),
        MlirNumericCaptureCallable function => BoxNumber(function.Number(value)),
        _ => CallFunctionArgument(target, BoxNumber(value))
    };
    public static object MlirCallMethodNumber1(object target, object receiver, double? value) => target switch {
        MlirNumber1Callable function => function.InvokeReceiverNumber1(SuperReceiver(receiver), value),
        MlirNumberToNumberCallable function => BoxNumber(function.Number(SuperReceiver(receiver), value)),
        MlirNumericCaptureCallable function => BoxNumber(function.Number(value)),
        _ => CallMethodArgument(target, receiver, BoxNumber(value))
    };
    public static double? MlirInvokeNumber1(object target, double? value) => target switch {
        MlirNumberToNumberCallable function => function.Number(Undefined, value),
        MlirNumericCaptureCallable function => function.Number(value),
        _ => MlirCheckedNumber(MlirCallFunctionNumber1(target, value))
    };
    public static object MlirKnownNumberClosureEnvironment(object target, MlirNumberToNumberBody expected) =>
        target is MlirNumberToNumberCallable actual ? actual.EnvironmentIfAdapterMatches(expected) : null;
    public static object MlirKnownNumberClosureEnvironment(object target, MlirValueNumber2Body expected) =>
        target is MlirValueNumber2Callable actual ? actual.EnvironmentIfAdapterMatches(expected) : null;
    public static object MlirKnownValueClosureEnvironment(object target, MlirFunctionBody expected) =>
        target is MlirValue1Callable actual ? actual.EnvironmentIfAdapterMatches(expected) : null;
    public static double? MlirInvokeMethodNumber1(object target, object receiver, double? value) => target switch {
        MlirNumberToNumberCallable function => function.Number(SuperReceiver(receiver), value),
        MlirNumericCaptureCallable function => function.Number(value),
        _ => MlirCheckedNumber(MlirCallMethodNumber1(target, receiver, value))
    };
    public static double? MlirInvokeMethodArgumentNumber(object target, object receiver, object value) =>
        ReferenceEquals(target, ArrayMethods.Push)
            ? ArrayPushOne(SuperReceiver(receiver), value)
            : MlirCheckedNumber(CallMethodArgument(target, receiver, value));

    public static object MlirFunctionValue1(MlirFunctionBody body, MlirFunctionBody valueBody, object environment, string name, int length, string source, bool ordinary)
    {
        var function = new MlirValue1Callable(body, valueBody, environment, name, length, source);
        return ordinary ? MarkFunctionPrototype(function) : function;
    }
    public static object MlirFunctionNumber0(MlirNumber0Body body, object environment, string name, int length, string source, bool ordinary)
    {
        var function = new MlirNumber0Callable(body, environment, name, length, source);
        return ordinary ? MarkFunctionPrototype(function) : function;
    }
    public static object MlirFunctionNumberField(MlirNumber0Body body, object environment, string name, int length, string source, string field) =>
        new MlirNumberFieldCallable(body, environment, name, length, source, field);
    public static object MlirFixedNumberFunction(double value, string name, string source) => new MlirFixedNumberCallable(value, name, source);
    public static object MlirNumericCaptureFunction(MlirNumberCaptureBody body, double captured, string name, string source) =>
        new MlirNumericCaptureCallable(body, captured, name, source);
    public static object MlirFunctionValueNumber2(MlirFunctionBody body, MlirValueNumber2Body numberBody, object environment, string name, int length, string source, bool ordinary)
    {
        var function = new MlirValueNumber2Callable(body, numberBody, environment, name, length, source);
        return ordinary ? MarkFunctionPrototype(function) : function;
    }
    public static double? MlirInvokeValueNumber(object target, object receiver, object first, double? second, bool isMethod)
    {
        if (target is MlirValueNumber2Callable function) return function.Number(receiver, first, second, isMethod);
        if (target is MathExtremeFunction extreme) return extreme.Apply(Number(first), NumberValue(second));
        var arguments = new[] { first, BoxNumber(second) };
        return MlirCheckedNumber(isMethod ? CallMethod(target, receiver, arguments) : CallFunction(target, arguments));
    }
    public static double? MlirInvokeNumberPair(object target, object receiver, double? first, double? second, bool isMethod)
    {
        if (target is MlirNumberPairCallable function) return function.InvokeNumber2(first, second);
        if (target is MathExtremeFunction extreme) return extreme.Apply(NumberValue(first), NumberValue(second));
        return MlirInvokeValueNumber(target, receiver, BoxNumber(first), second, isMethod);
    }
    public static double? MlirInvokeNumber0(object target) => target switch {
        MlirNumber0Callable function => function.Number(Undefined),
        MlirNumberFieldCallable field => field.Number(Undefined),
        MlirFixedNumberCallable fixedNumber => fixedNumber.Number,
        _ => MlirCheckedNumber(CallFunction0(target))
    };
    public static double? MlirInvokeMethodNumber0(object target, object receiver) => target switch {
        MlirNumberFieldCallable field => field.Number(SuperReceiver(receiver)),
        MlirNumber0Callable function => function.Number(SuperReceiver(receiver)),
        MlirFixedNumberCallable fixedNumber => fixedNumber.Number,
        _ => MlirCheckedNumber(CallMethod0(target, receiver))
    };
    public static object MlirArgument(object arguments, int index) => FunctionArgument((object[])arguments, index);
    public static object MlirRest(object arguments, int index) => FunctionRest((object[])arguments, index, false);
    public static object MlirRawArguments(object arguments) => JsFunctionMethod.ApplyArguments(arguments);
    public static object MlirArgumentsReceiver(object receiver, object arguments)
    {
        var source = (object[])arguments;
        var values = new object[source.Length + 1];
        values[0] = receiver; Array.Copy(source, 0, values, 1, source.Length);
        return new JsArgumentsReceiver(receiver, values);
    }
    internal static readonly FunctionBody MlirClassAllocator = static _ => new JsClassInstance();
    public static object MlirCreateClass(string name, object fields, object constructor, object parent, bool derived, string source)
        => new JsClassFunction(name, MlirClassAllocator, fields, constructor, parent, derived) { DeclaredSource = source };
    public static object MlirPrivateMember(string name, int kind) => new JsPrivateMember(name, (JsPrivateKind)kind);
}
