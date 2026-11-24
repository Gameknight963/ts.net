using System;

public partial class JsFunction
{
    private static readonly object UncreatedPrototype = new();
    private static readonly object NullPrototypeValue = new();
    internal bool sourceConstructor;
    internal bool UsesNewTarget;
    internal object ConstructionReceiver(object receiver, object target) => UsesNewTarget ? new JsConstructionReceiver(receiver, target) : receiver;
    internal virtual bool CanInitializeDerived => sourceConstructor;
    internal virtual object InitializeDerived(object instance, object[] arguments)
    {
        if (!CanInitializeDerived) throw new InvalidOperationException("Base constructor is unsupported");
        object returned = InvokeWithReceiver(ConstructionReceiver(instance, ((JsClassInstance)instance).Owner), arguments);
        return returned is TsObject ? returned : instance;
    }
    internal virtual object InitializeDerived(object instance, object[] arguments, JsFunction newTarget)
    {
        ((TsObject)instance).SetPrototype(ConstructionPrototype(newTarget));
        if (!sourceConstructor) return InitializeDerived(instance, arguments);
        object returned = InvokeWithReceiver(ConstructionReceiver(instance, newTarget), arguments);
        return returned is TsObject ? returned : instance;
    }
    internal virtual object ConstructWithNewTarget(object[] arguments, JsFunction newTarget)
    {
        if (ReferenceEquals(this, newTarget)) return Construct(arguments);
        if (!CanInitializeDerived) throw new InvalidOperationException("Value is not a constructor");
        TsObject instance = this is JsClassFunction klass ? klass.Allocate() : constructFactory != null ? (TsObject)constructFactory(Array.Empty<object>()) : new JsDynamicObject();
        return InitializeDerived(instance, arguments, newTarget);
    }
    internal TsObject ConstructionPrototype(JsFunction newTarget)
    {
        // Classes have a non-writable, non-configurable prototype property.
        // A proxy is a different function type and still uses the ordinary Get.
        if (newTarget is JsClassFunction klass) return klass.Prototype;
        if (newTarget.Get("prototype") is TsObject prototype) return prototype;
        return sourceConstructor || this is JsClassFunction ? Js.DefaultClassObjectPrototype : Get("prototype") as TsObject ?? Js.DefaultClassObjectPrototype;
    }
    internal void MarkOrdinaryPrototype() => ordinaryPrototype = UncreatedPrototype;
    internal void UseObjectPrototype(TsObject prototype) => ordinaryPrototype = prototype;
    internal bool HasObjectPrototype(TsObject prototype) => ReferenceEquals(ordinaryPrototype, prototype);
    internal object BeginOrdinaryConstruction()
    {
        if (!sourceConstructor) throw new InvalidOperationException("Value is not a constructor");
        var instance = constructFactory != null ? (TsObject)constructFactory(Array.Empty<object>()) : new JsDynamicObject();
        TsObject prototype = ReadOrdinaryPrototype() as TsObject ?? Js.DefaultClassObjectPrototype;
        // Compiler-provided factories return fresh objects. Their initial
        // prototype cannot form a cycle with an existing object.
        instance.InitializeFreshPrototype(prototype);
        return ConstructionReceiver(instance, this);
    }
    private object ConstructOrdinary(object[] arguments)
    {
        object receiver = BeginOrdinaryConstruction();
        object returned = InvokeWithReceiver(receiver, arguments);
        return returned is TsObject ? returned : Js.ResolveThis(receiver);
    }
    private bool OrdinaryHasInstance(object value)
    {
        if (value is not TsObject instance) return false;
        object prototype = Get("prototype");
        if (prototype is not TsObject target) throw new InvalidOperationException("Function has no object prototype");
        return Js.PrototypeContains(instance, target);
    }
    private object ReadOrdinaryPrototype()
    {
        if (ReferenceEquals(ordinaryPrototype, UncreatedPrototype)) ordinaryPrototype = new FunctionPrototypeObject(this);
        return ReferenceEquals(ordinaryPrototype, NullPrototypeValue) ? null : ordinaryPrototype;
    }
    private sealed class FunctionPrototypeObject : JsDynamicObject
    {
        internal FunctionPrototypeObject(JsFunction owner) => DefineMethod("constructor", owner);
    }

}

public static partial class Js
{
    // Used only after proving a fresh, unescaped ordinary constructor and a
    // body whose primitive assignments cannot change the prototype chain.
    public static bool CanInitializeFreshFunctionField(string name)
    {
        var prototype = DefaultClassObjectPrototype;
        return prototype.PropertyPrototype is null && !prototype.HasOwn(name);
    }
    public static object BeginOrdinaryConstruction(object target) => ((JsFunction)target).BeginOrdinaryConstruction();
    public static object FinishOrdinaryConstruction(object returned, object receiver) => returned is TsObject ? returned : ResolveThis(receiver);
    public static object Construct0(object target) => target is JsFunction function
        ? function.Construct0() : throw new InvalidOperationException("Value is not a constructor");
    public static object ConstructArgument(object target, object value) => target is JsFunction function
        ? function.ConstructArgument(value) : throw new InvalidOperationException("Value is not a constructor");
    public static object ConstructNumberArgument(object target, double? value) => target is JsFunction function
        ? function.ConstructNumber1(value) : throw new InvalidOperationException("Value is not a constructor");
    public static object ConstructNumberArguments(object target, double? first, double? second) => target is JsFunction function
        ? function.ConstructNumber2(first, second) : throw new InvalidOperationException("Value is not a constructor");

    public static object MarkFunctionPrototype(object value) { var fn = (JsFunction)value; fn.MarkOrdinaryPrototype(); fn.sourceConstructor = true; return value; }
    public static object MarkFunctionPrototype(object value, object factory) { var fn = (JsFunction)value; fn.MarkOrdinaryPrototype(); fn.sourceConstructor = true; fn.constructFactory = (FunctionBody)factory; return value; }
}
