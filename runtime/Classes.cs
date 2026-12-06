using System;
using System.Collections.Generic;
using System.Threading;

public class JsClassInstance : JsDescriptorObject
{
    internal JsClassFunction Owner { get => ClassOwner; set => ClassOwner = value; }
    internal TsObject ParentPrototype { get => ClassParentPrototype; set => ClassParentPrototype = value; }
    internal TsObject InheritedPrototype => TryExplicitPrototype(out var value) ? value : Owner is null ? ParentPrototype : Owner.Prototype;
    internal override TsObject PropertyPrototype => InheritedPrototype;
    internal override bool HasInProperty(string key) => HasOwn(key) || InheritedPrototype is not null && InheritedPrototype.HasInProperty(key);
    public override bool HasProperty(string key) => HasOwn(key) || InheritedPrototype is not null && InheritedPrototype.HasProperty(key);
    public override object Get(string key) => GetWithReceiver(key, this);
    public override double? GetNumberProperty(string key) => UsesClassInstanceStorage
        ? GetStoredNumberWithReceiver(key, this) : base.GetNumberProperty(key);
    public override double? GetNumberWithReceiver(string key, object receiver) => UsesClassInstanceStorage
        ? GetStoredNumberWithReceiver(key, receiver) : base.GetNumberWithReceiver(key, receiver);
    // Unmarked CLR subclasses retain their HasOwn and Get overrides.
    public override object GetWithReceiver(string key, object receiver) => UsesClassInstanceStorage
        ? GetStoredWithReceiver(key, receiver)
        : TryOwnAccessor(key, out var accessor) ? accessor.Read(receiver) : HasOwn(key) ? base.Get(key) : InheritedPrototype is null ? Js.Undefined : InheritedPrototype.GetWithReceiver(key, receiver);
    public override bool TrySetNumberProperty(string key, double? value) => UsesClassInstanceStorage && TrySetStoredNumber(key, value);
    public override object Set(string key, object value) => SetWithReceiver(key, value, this);
    internal void DefineClassAccessor(string key, object function, int mode)
    {
        TryOwnAccessor(key, out var previous);
        Define(new(key, Js.Undefined, mode == 1 ? (JsFunction)function : previous?.Getter,
            mode == 2 ? (JsFunction)function : previous?.Setter, true, false, false, true));
        ((JsFunction)function).InferPropertyName((mode == 1 ? "get " : "set ") + Js.PropertyFunctionName(key));
    }
    internal void DefineField(string name, object value)
    {
        if (this is JsNumericClassInstance numeric && numeric.TryDefineNumericValue(name, value)) return;
        Js.DefineDictionaryField(this, name, value);
    }
}
public sealed partial class JsClassFunction : JsFunction
{
    PrivateMethodBrandLayout privateMethodBrands;
    internal PrivateMethodBrandLayout PrivateMethodBrands =>
        LazyInitializer.EnsureInitialized(ref privateMethodBrands);

    internal readonly ObjectPropertyState InstanceState;
    SharedClassPropertyState lastNumericState;
    Dictionary<ulong, SharedClassPropertyState> numericStates;
    internal ObjectPropertyState NumericInstanceState(ulong states)
    {
        if (states == 0) return InstanceState;
        if (lastNumericState?.States == states) return lastNumericState;
        numericStates ??= new();
        if (numericStates.TryGetValue(states, out var state)) return lastNumericState = state;
        // Bound the cache; uncommon states can still have an ordinary private header.
        state = new SharedClassPropertyState(this, states);
        if (numericStates.Count < 64) numericStates.Add(states, state);
        return lastNumericState = state;
    }

    readonly FunctionBody factory;
    internal string DeclaredSource;
    internal override string SourceText => DeclaredSource ?? Js.SourceOf(factory);
    readonly JsFunction fields;
    readonly JsFunction constructor;
    readonly HashSet<string> hidden = new();
    internal override object ForInOwnKeys() => base.ForInOwnKeys();
    internal override bool ForInEnumerable(string key) => key != "prototype" && !hidden.Contains(key) && base.ForInEnumerable(key);
    public readonly JsClassInstance Prototype;
    internal readonly JsFunction Parent;
    internal override TsObject PropertyPrototype => TryExplicitPrototype(out var value) ? value : Parent ?? base.PropertyPrototype;
    readonly bool derived;
    public JsClassFunction(string name, object factory, object fields, object constructor, object parent, bool derived)
        : base((FunctionBody)(static _ => throw new InvalidOperationException("Class constructor requires new")), null, name, constructor is JsFunction fn ? Convert.ToInt32(fn.Get("length")) : 0)
    {
        InstanceState = new SharedClassPropertyState(this);
        this.derived = derived;
        Parent = parent as JsFunction;
        if (derived && parent is not null && (Parent is null || !Parent.CanInitializeDerived)) throw Js.MakeThrown(new JsCaughtError("TypeError", "Base class must be a supported constructor"));
        object parentPrototype = Parent?.Get("prototype");
        if (Parent is not null && parentPrototype is not null && parentPrototype is not TsObject) throw Js.MakeThrown(new JsCaughtError("TypeError", "Base constructor prototype must be an object or null"));
        this.factory = (FunctionBody)factory; this.fields = (JsFunction)fields; this.constructor = constructor as JsFunction;
        Prototype = (JsClassInstance)this.factory(Array.Empty<object>());
        Prototype.ParentPrototype = Parent is not null ? (TsObject)parentPrototype : derived ? null : Js.DefaultClassObjectPrototype;
        Prototype.DefineMethod("constructor", this);
    }
    internal override void Define(Descriptor descriptor)
    {
        base.Define(descriptor);
        hidden.Remove(descriptor.Key);
    }
    public override bool DeleteOwn(string key) { if (key == "prototype") return false; bool removed = base.DeleteOwn(key); if (removed) hidden.Remove(key); return removed; }
    internal override bool IsReadOnlyOwnProperty(string key) => key == "prototype" || base.IsReadOnlyOwnProperty(key);
    public override bool HasOwn(string key) => key == "prototype" || base.HasOwn(key);
    public override bool HasProperty(string key) => HasOwn(key) || PropertyPrototype is TsObject prototype && prototype.HasProperty(key);
    public override object Get(string key) => GetWithReceiver(key, this);
    public override object GetWithReceiver(string key, object receiver) => TryOwnAccessor(key, out var accessor) ? accessor.Read(receiver) : key == "prototype" ? Prototype : HasOwn(key) ? base.Get(key) : PropertyPrototype is TsObject prototype ? prototype.GetWithReceiver(key, receiver) : Js.Undefined;
    public override double? GetNumberProperty(string key) => GetNumberWithReceiver(key, this);
    public override double? GetNumberWithReceiver(string key, object receiver) => TryOwnAccessor(key, out var accessor) ? accessor.ReadNumber(receiver)
        : key == "prototype" ? Js.Cast<double?>(Prototype, "checked conversion failed")
        : HasOwn(key) ? Js.Cast<double?>(base.Get(key), "checked conversion failed") : PropertyPrototype is TsObject prototype ? prototype.GetNumberWithReceiver(key, receiver) : null;
    public override object Set(string key, object value) => SetWithReceiver(key, value, this);
    public override object SetOwnValue(string key, object value)
    {
        if (key == "prototype") throw new InvalidOperationException("Class prototype is read-only");
        if (TryOwnAccessor(key, out _)) throw Js.MakeThrown(new JsCaughtError("TypeError", "Cannot replace accessor through assignment"));
        if (HasOwn(key) && IsReadOnlyOwnProperty(key)) throw new InvalidOperationException("Property is read-only");
        DefineOwn(key, value); return value;
    }
    internal void DefineClassAccessor(string key, object function, int mode) { if (key == "prototype") throw Js.MakeThrown(new JsCaughtError("TypeError", "Cannot redefine class prototype")); ReplaceIntrinsicMetadata(key); DefineAccessor(key, function, mode); hidden.Add(key); }
    internal new void DefineMethod(string name, object value, bool isStatic)
    {
        if (isStatic) { if (name == "prototype") throw Js.MakeThrown(new JsCaughtError("TypeError", "Cannot redefine class prototype")); ReplaceIntrinsicMetadata(name); DefineOwn(name, value); hidden.Add(name); } else Prototype.DefineMethod(name, value);
    }
    public override object OwnKeys()
    {
        var keys = (JsArray)base.OwnKeys(); var result = new JsArray(0);
        for (uint i = 0; i < keys.Length(); i++) { object key = keys.ElementAt(i); if (!hidden.Contains((string)key)) result.Append(key); }
        return result;
    }
    internal void DefineField(string key, object value) { if (key == "prototype") throw Js.MakeThrown(new JsCaughtError("TypeError", "Cannot redefine class prototype")); Js.DefineDictionaryField(this, key, value); }
    internal void InitializeFields(object instance) => fields.InvokeReceiver0(instance);
    internal object Initialize(object instance, object[] arguments) => Initialize(instance, arguments, ((JsClassInstance)instance).Owner);
    internal object Initialize(object instance, object[] arguments, JsFunction newTarget)
    {
        if (!derived)
        {
            ((TsObject)instance).SetPrototype(ConstructionPrototype(newTarget));
            InitializeFields(instance);
            object result = constructor?.InvokeWithReceiver(constructor.ConstructionReceiver(instance, newTarget), arguments);
            return result is TsObject ? result : instance;
        }
        if (constructor is null)
        {
            if (PropertyPrototype is not JsFunction parent || !parent.CanInitializeDerived) throw new InvalidOperationException("Super constructor is not callable");
            object result = parent.InitializeDerived(instance, arguments, newTarget); InitializeFields(result); return result;
        }
        var frame = new JsConstructorFrame(this, instance, newTarget);
        object returned = constructor.InvokeWithReceiver(frame, arguments);
        if (returned is TsObject) return returned;
        if (!Js.IsUndefined(returned)) throw new InvalidOperationException("Derived constructor may only return an object or undefined");
        return Js.ResolveThis(frame);
    }
    internal JsClassInstance Allocate()
    {
        JsClassInstance instance = privateMethodBrands is { } brands && ReferenceEquals(factory, Js.MlirClassAllocator)
            ? new JsPrivateMethodInstance(brands) : (JsClassInstance)factory(Array.Empty<object>());
        instance.Owner = this;
        return instance;
    }
    public override object Construct(object[] arguments) => Initialize(Allocate(), arguments);
    public override object Construct0()
    {
        if (derived) return base.Construct0();
        if (constructor is null && fields is IPureClassInitializer initializer) return initializer.CreateClassInstance(this);
        var instance = Allocate();
        instance.SetPrototype(ConstructionPrototype(this));
        InitializeFields(instance);
        object returned = constructor?.InvokeReceiver0(constructor.ConstructionReceiver(instance, this));
        return returned is TsObject ? returned : instance;
    }
    public override object ConstructNumber1(double? value)
    {
        if (derived) return base.ConstructNumber1(value);
        var instance = Allocate();
        instance.SetPrototype(ConstructionPrototype(this));
        InitializeFields(instance);
        object returned = constructor?.InvokeReceiverNumber1(constructor.ConstructionReceiver(instance, this), value);
        return returned is TsObject ? returned : instance;
    }
    public override object ConstructArgument(object value)
    {
        if (derived) return base.ConstructArgument(value);
        var instance = Allocate();
        instance.SetPrototype(ConstructionPrototype(this));
        InitializeFields(instance);
        object returned = constructor?.InvokeReceiverArgument1(constructor.ConstructionReceiver(instance, this), value);
        return returned is TsObject ? returned : instance;
    }
    public override object ConstructNumber2(double? first, double? second)
    {
        if (derived) return base.ConstructNumber2(first, second);
        var instance = Allocate();
        instance.SetPrototype(ConstructionPrototype(this));
        InitializeFields(instance);
        object returned = constructor?.InvokeReceiverNumber2(constructor.ConstructionReceiver(instance, this), first, second);
        return returned is TsObject ? returned : instance;
    }
    internal override bool CanInitializeDerived => true;
    internal bool CanConstructWithoutEffects => !derived && constructor is null && fields is IPureClassInitializer;
    internal bool CanPackArray<T>() => !derived && Parent is null && Prototype.GetType() == typeof(T);
    internal bool CanPackKnownArray() => !derived && Parent is null;
    internal override object InitializeDerived(object instance, object[] arguments) => Initialize(instance, arguments);
    internal override object InitializeDerived(object instance, object[] arguments, JsFunction newTarget) => Initialize(instance, arguments, newTarget);
    public override bool HasInstance(object value) => value is TsObject instance && Js.PrototypeContains(instance, Prototype);


}
public static partial class Js
{
    // The compiler separately proves this exact class's constructor and all array uses.
    public static bool CanPackClassArray<T>(object value) => value is JsClassFunction klass && klass.CanPackArray<T>();
    // The MLIR plan proves the exact lexical class factory before emitting this check.
    public static bool CanPackKnownClassArray(object value) => value is JsClassFunction klass && klass.CanPackKnownArray();
    public static bool CanConstructClassWithoutEffects(object value) => value is JsClassFunction klass && klass.CanConstructWithoutEffects;
    public static object CreateClass(string name, object factory, object fields, object constructor, object parent, bool derived) => new JsClassFunction(name, factory, fields, constructor, parent, derived);
    public static void DefineClassMethod(object target, string key, object method, bool isStatic, int mode)
    {
        var home = (JsClassFunction)target;
        if (mode != 0) { if (isStatic) home.DefineClassAccessor(key, method, mode); else home.Prototype.DefineClassAccessor(key, method, mode); }
        else { if (method is JsFunction fn) fn.InferPropertyName(key); home.DefineMethod(key, method, isStatic); }
    }
    public static void InitializeClass(object target, object fields) => ((JsFunction)fields).InvokeWithReceiver(target, Array.Empty<object>());
    public static void DefineClassField(object target, string key, object value) { target = ResolveThis(target); if (target is JsTemplateArray) throw MakeThrown(new JsCaughtError("TypeError", "Template strings arrays are frozen")); if (target is JsRawJson) throw MakeThrown(new JsCaughtError("TypeError", "Cannot define a field on raw JSON")); if (target is JsClassFunction fn) fn.DefineField(key, value); else if (target is JsClassInstance instance) instance.DefineField(key, value); else { if (target is JsArray array) { ApplyPropertyDefinition(array, key, new(value, null, null, true, true, true, DescriptorFields.Value | DescriptorFields.Writable | DescriptorFields.Enumerable | DescriptorFields.Configurable)); return; } if (target is JsDescriptorObject dictionary) { DefineDictionaryField(dictionary, key, value); return; } if (target is JsBoxedPrimitive boxed && boxed.IsReadOnlyOwnProperty(key)) throw MakeThrown(new JsCaughtError("TypeError", "Cannot redefine a string property")); ((TsObject)target).DefineOwn(key, value); } }
}
