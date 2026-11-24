using System;
using System.Runtime.CompilerServices;

public delegate object FunctionBody(object[] arguments);
public delegate double? NumberFunction0();
public delegate double? NumberFunction1(double? first);
public delegate double? NumberFunction2(double? first, double? second);
public delegate double RawNumberFunction0();
public delegate double RawNumberFunction1(double first);
public delegate double RawNumberFunction2(double first, double second);

public interface INumberArgumentFunction
{
    object InvokeNumberArgument(double? value);
}

// Compiler-proved field initializers that only read primitive bindings and
// literals. They cannot expose the fresh instance or run user code.
public interface IPureClassInitializer
{
    JsClassInstance CreateClassInstance(object owner);
}

public partial class JsFunction : JsDescriptorObject
{
    FunctionBody body => functionStateKind == FunctionStateKind.Body ? (FunctionBody)functionState :
        functionStateKind == FunctionStateKind.Combined ? ((FunctionState)functionState).Body : null;
    Delegate numeric => functionStateKind == FunctionStateKind.Numeric ? (Delegate)functionState :
        functionStateKind == FunctionStateKind.Combined ? ((FunctionState)functionState).Numeric : null;
    string name;
    internal string DisplayName => name;
    readonly int length;
    bool deletedName, deletedLength;
    bool nameSlotDeleted, lengthSlotDeleted;
    protected bool HasIntrinsicLength => !deletedLength;
    internal void ReplaceIntrinsicMetadata(string key)
    {
        if (key == "name") deletedName = true;
        else if (key == "length") deletedLength = true;
    }
    internal override TsObject PropertyPrototype => TryExplicitPrototype(out var prototype) ? prototype : Js.SharedFunctionPrototype;
    public JsFunction(object body, object numeric, string name, int length)
    {
        if (body != null) {
            functionState = (FunctionBody)body;
            functionStateKind = FunctionStateKind.Body;
        }
        if (numeric is Delegate number) {
            if (functionStateKind == FunctionStateKind.None) {
                functionState = number;
                functionStateKind = FunctionStateKind.Numeric;
            } else EnsureFunctionState().Numeric = number;
        }
        this.name = name;this.length = length;
    }
    internal override void Define(Descriptor descriptor)
    {
        object value = descriptor.Value;
        base.Define(descriptor);
        ReplaceIntrinsicMetadata(descriptor.Key);
        if (descriptor.Key == "prototype" && ordinaryPrototype != null) ordinaryPrototype = value ?? NullPrototypeValue;
    }
    internal virtual void SetObjectHome(TsObject home) { }
    public virtual object InvokeWithReceiver(object receiver,object[] arguments)=>Invoke(arguments);
    // Typed callers can pass the receiver directly; other functions retain the array fallback.
    public virtual object InvokeReceiver0(object receiver) => InvokeWithReceiver(receiver, Array.Empty<object>());
    public virtual object InvokeReceiverNumber1(object receiver, double? value) => InvokeWithReceiver(receiver, new[] {Js.BoxNumber(value)});
    public virtual object InvokeReceiverNumber2(object receiver, double? first, double? second) => InvokeWithReceiver(receiver, new[] {Js.BoxNumber(first), Js.BoxNumber(second)});
    public virtual object InvokeReceiverArgument1(object receiver, object value) => InvokeWithReceiver(receiver, new[] {value});
    public virtual object InvokeArgument1(object value) => Invoke(new[] {value});
    public virtual object GetCallProperty() => Get("call");
    public virtual object GetApplyProperty() => Get("apply");
    // Generated continuations and ordinary zero/one-argument functions can
    // override this without an argument array.
    public virtual object InvokeContinuation(object value) => InvokeWithReceiver(Js.Undefined, new[] { value });
    // Generated two-parameter functions can return numbers without boxing.
    // The default preserves receivers and observable arguments for other functions.
    public virtual double? InvokeValuePairNumber(object receiver, object first, object second) =>
        Js.Cast<double?>(InvokeWithReceiver(receiver, new[] { first, second }), "checked conversion failed");
    public virtual double? InvokeValueNumber(object receiver, object first, double? second) =>
        InvokeValuePairNumber(receiver, first, Js.BoxNumber(second));
    public virtual double? InvokeValueNumberArray(object receiver, object first, double? value) =>
        InvokeValuePairNumber(receiver, first, NumberArray.FromSingleNumber(value));
    // Generated callbacks override this only when the extra arguments and
    // receiver are unobservable. Other functions still receive all three.
    public virtual bool SupportsArrayValue() => false;
    public virtual bool SupportsArrayValueNumber() => false;
    public virtual double? InvokeArrayValueNumber(object value) =>
        Js.Cast<double?>(InvokeContinuation(value), "Array callback result is not a number");
    public virtual bool SupportsArrayReduceValueNumber() => false;
    public virtual double? InvokeArrayReduceValueNumber(double? accumulator, object value) =>
        Js.Cast<double?>(InvokeWithReceiver(Js.Undefined, new[] { Js.BoxNumber(accumulator), value }), "Array callback result is not a number");
    public virtual bool SupportsArrayNumber() => false;
    public virtual bool HasPureNumericBody() => false;
    // Arithmetic-only entry: undefined becomes NaN. Only compiler-proved pure
    // numeric bodies override this; false runs no source.
    public virtual bool TryReadPureNumber0(out double value) {value = 0; return false;}
    // Guarded arithmetic calls return their number directly.
    public virtual bool SupportsPureNumber0() => false;
    public virtual double ReadPureNumber0() => 0;
    public virtual object InvokeArrayNumber(object receiver, double first, double second, object source) =>
        InvokeWithReceiver(receiver, new[] { Js.BoxNumber(first), Js.BoxNumber(second), source });
    public virtual bool InvokeArrayNumberTruth(object receiver, double first, double second, object source) =>
        Js.Truthy(InvokeArrayNumber(receiver, first, second, source));
    public virtual double? InvokeMethodNumber0(object receiver)=>InvokeNumber0();
    public virtual double? InvokeMethodNumber1(object receiver,double? first)=>InvokeNumber1(first);
    public virtual double? InvokeMethodNumber2(object receiver,double? first,double? second)=>InvokeNumber2(first,second);
    public virtual object Construct(object[] arguments) => ConstructOrdinary(arguments);
    public virtual object Construct0() => Construct(Array.Empty<object>());
    public virtual object ConstructNumber1(double? value) => Construct(new[] {Js.BoxNumber(value)});
    public virtual object ConstructNumber2(double? first, double? second) => Construct(new[] {Js.BoxNumber(first), Js.BoxNumber(second)});
    public virtual object ConstructArgument(object value) => Construct(new[] {value});
    public virtual bool HasInstance(object value) => OrdinaryHasInstance(value);
    internal override bool IsReadOnlyOwnProperty(string key) => key == "name" && !deletedName || key == "length" && !deletedLength || base.IsReadOnlyOwnProperty(key);
    internal void InferPropertyName(string value) { name = Js.PropertyFunctionName(value); }
    public override bool HasOwn(string key) => key == "name" && !deletedName || key == "length" && !deletedLength || key == "prototype" && ordinaryPrototype != null || base.HasOwn(key);
    public override bool HasProperty(string key)=>HasOwn(key) || base.HasProperty(key);
    public override object Get(string key) => key == "prototype" && ordinaryPrototype != null ? ReadOrdinaryPrototype() : base.HasOwn(key)?base.Get(key):key == "name" && !deletedName ? name : key == "length" && !deletedLength ? (double)length : base.Get(key);
    public override object SetOwnValue(string key, object value)
    {
        if (key == "prototype" && ordinaryPrototype != null) return Set(key, value);
        return base.SetOwnValue(key, value);
    }
    public override object Set(string key, object value)
    {
        if (IsReadOnlyOwnProperty(key)) throw new InvalidOperationException("Function property is read-only");
        if (key == "prototype" && ordinaryPrototype != null) { ordinaryPrototype = value ?? NullPrototypeValue; return value; }
        return base.Set(key, value);
    }
    public override bool DeleteOwn(string key)
    {
        if (key == "prototype" && ordinaryPrototype != null) return false;
        bool removed;
        if (key == "name" && !deletedName) { deletedName = true; removed = !base.HasOwn(key) || base.DeleteOwn(key); }
        else if (key == "length" && !deletedLength) { deletedLength = true; removed = !base.HasOwn(key) || base.DeleteOwn(key); }
        else removed = base.DeleteOwn(key);
        if (removed) { if (key == "name") nameSlotDeleted = true; else if (key == "length") lengthSlotDeleted = true; }
        return removed;
    }
    public virtual object Invoke(object[] arguments) => body(arguments);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public virtual double? InvokeNumber0()
    {
        if (numeric is RawNumberFunction0 raw0) return raw0();
        if (numeric is RawNumberFunction1 raw1) return raw1(double.NaN);
        if (numeric is RawNumberFunction2 raw2) return raw2(double.NaN, double.NaN);
        if (numeric is NumberFunction0 number0) return number0();
        if (numeric is NumberFunction1 number1) return number1(null);
        if (numeric is NumberFunction2 number2) return number2(null, null);
        return Js.Cast<double?>(Invoke(Array.Empty<object>()), "Function result violates number type");
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public virtual double? InvokeNumber1(double? first)
    {
        if (numeric is RawNumberFunction1 raw1) return raw1(Js.NumberValue(first));
        if (numeric is RawNumberFunction0 raw0) return raw0();
        if (numeric is RawNumberFunction2 raw2) return raw2(Js.NumberValue(first), double.NaN);
        if (numeric is NumberFunction1 number1) return number1(first);
        if (numeric is NumberFunction0 number0) return number0();
        if (numeric is NumberFunction2 number2) return number2(first, null);
        return Js.Cast<double?>(Invoke(new[] { Js.BoxNumber(first) }), "Function result violates number type");
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public virtual double? InvokeNumber2(double? first, double? second)
    {
        if (numeric is RawNumberFunction2 raw2) return raw2(Js.NumberValue(first), Js.NumberValue(second));
        if (numeric is RawNumberFunction1 raw1) return raw1(Js.NumberValue(first));
        if (numeric is RawNumberFunction0 raw0) return raw0();
        if (numeric is NumberFunction2 number2) return number2(first, second);
        if (numeric is NumberFunction1 number1) return number1(first);
        if (numeric is NumberFunction0 number0) return number0();
        return Js.Cast<double?>(Invoke(new[] { Js.BoxNumber(first), Js.BoxNumber(second) }), "Function result violates number type");
    }
    // Generated number-returning functions support nullable numeric results.
    public virtual bool SupportsNumberResult() => false;
    // Reduce supplies an index as its third argument, so source-array
    // callbacks advertise a separate calling convention.
    public virtual bool SupportsArrayNumberSource() => false;
    public virtual bool SupportsArrayNumberResult() => false;
    // Only call after proving this own numeric element has no accessor.
    public virtual bool SupportsPackedArrayNumberResult() => false;
    public virtual double InvokePackedArrayNumberResult(double value, double index) =>
        throw new InvalidOperationException("Callback does not support packed source arrays");
    // The compiler proves masked reads; the caller guards the full numeric source and its length.
    public virtual int PackedArrayReadLength() => 0;
    public virtual double InvokePackedArrayRead(double value, int index, double[] source) =>
        throw new InvalidOperationException("Callback does not support packed array reads");
    public virtual double? InvokeArrayNumberResult(object receiver, double first, double second, object source) =>
        Js.Cast<double?>(InvokeArrayNumber(receiver, first, second, source), "Array callback result is not a number");
}

public static partial class Js
{
    public static object FunctionArgument(object[] arguments, int index) => index < arguments.Length ? arguments[index] : Undefined;
    public static object FunctionRest(object[] arguments, int index, bool numeric)
    {
        JsArray result = numeric ? new NumberArray(0) : new JsArray(0);
        for (; index < arguments.Length; index++) result.Append(arguments[index]);
        return result;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object NamePropertyFunction(object value, string name) { ((JsFunction)value).InferPropertyName(name); return value; }
    public static object CallFunction0(object target) => target is JsFunction function ? function.Invoke(Array.Empty<object>()) : throw new InvalidOperationException("Value is not callable");
    public static object CallFunction(object target, object[] arguments) => target is JsFunction function ? function.Invoke(arguments) : throw new InvalidOperationException("Value is not callable");
    public static object CallFunctionArgument(object target, object value) => target is JsFunction function
        ? function.InvokeArgument1(value) : throw new InvalidOperationException("Value is not callable");
    public static object CallFunctionNumberArgument(object target, double? value)
    {
        if (target is INumberArgumentFunction function) return function.InvokeNumberArgument(value);
        if (target is JsReceiverFunction receiverFunction) return receiverFunction.InvokeNumberArgument(Undefined, value);
        return CallFunction(target, new[] { BoxNumber(value) });
    }
    public static object CallMethodNumberArgument(object target, object receiver, double? value)
    {
        if (target is INumberArgumentFunction function) return function.InvokeNumberArgument(value);
        if (target is JsFunction method) return method.InvokeReceiverNumber1(SuperReceiver(receiver), value);
        throw new InvalidOperationException("Value is not callable");
    }
    public static object CallFunctionArguments(object target, object arguments)
    {
        int length = checked((int)Iteration.Length(arguments));
        object[] values = length == 0 ? Array.Empty<object>() : new object[length];
        for (int i = 0; i < length; i++) values[i] = Iteration.Value(arguments, i);
        return CallFunction(target, values);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? CallFunctionNumber0(object target) => target is JsFunction function ? function.InvokeNumber0() : throw new InvalidOperationException("Value is not callable");
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? CallFunctionNumber1(object target, double? first) => target is JsFunction function ? function.InvokeNumber1(first) : throw new InvalidOperationException("Value is not callable");
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? CallFunctionNumber2(object target, double? first, double? second) => target is JsFunction function ? function.InvokeNumber2(first, second) : throw new InvalidOperationException("Value is not callable");
}
