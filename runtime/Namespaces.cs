using System.Numerics;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

public static partial class Js
{
    sealed class ConsoleNamespace : JsDescriptorObject
    {
        internal ConsoleNamespace()
        {
            DefineMethod(PropertyKey(ToStringTagSymbol), "console", false);
            foreach (string name in new[] { "log", "info", "debug" })
                DefineOwn(name, new JsFunction((FunctionBody)(static args => { Log(args); return Undefined; }), null, name, 0));
            foreach (string name in new[] { "warn", "error" })
                DefineOwn(name, new JsFunction((FunctionBody)(static args => { WriteConsole(ConsoleMessage(args), true); return Undefined; }), null, name, 0));
            foreach (string name in new[] { "group", "groupCollapsed" })
                DefineOwn(name, new JsFunction((FunctionBody)ConsoleGroup, null, name, 0));
            DefineOwn("groupEnd", new JsFunction((FunctionBody)ConsoleGroupEnd, null, "groupEnd", 0));
            DefineOwn("clear", new JsFunction((FunctionBody)ConsoleClear, null, "clear", 0));
            var labels = new ConsoleLabels();
            DefineOwn("count", new JsFunction((FunctionBody)labels.Count, null, "count", 0));
            DefineOwn("countReset", new JsFunction((FunctionBody)labels.Reset, null, "countReset", 0));
            DefineOwn("time", new JsFunction((FunctionBody)labels.Start, null, "time", 0));
            DefineOwn("timeLog", new JsFunction((FunctionBody)(args => labels.Elapsed(args, false)), null, "timeLog", 0));
            DefineOwn("timeEnd", new JsFunction((FunctionBody)(args => labels.Elapsed(args, true)), null, "timeEnd", 0));
            DefineOwn("assert", new JsFunction((FunctionBody)(static args => {
                if (!Truthy(FunctionArgument(args, 0))) {
                    string message = args.Length > 1 ? ": " + ConsoleMessage(args[1..]) : "";
                    WriteConsole("Assertion failed" + message, true);
                }
                return Undefined;
            }), null, "assert", 0));
        }
    }
    sealed class PerformanceNamespace : EventTargetValue
    {
        static readonly TsObject Prototype = CreatePrototype();
        internal override TsObject PropertyPrototype => TryExplicitPrototype(out var value) ? value : Prototype;
        static TsObject CreatePrototype()
        {
            var prototype = new JsClassInstance {ParentPrototype = (TsObject)EventConstructors.Target.Get("prototype")};
            prototype.DefineOwn("now", new JsFunction((FunctionBody)(static _ => Now()), (RawNumberFunction0)Now, "now", 0));
            prototype.DefineClassAccessor("timeOrigin", new CollectionMethod("get timeOrigin", 0, (receiver, _) => {
                if (receiver is not PerformanceNamespace) throw new InvalidOperationException("Performance receiver required");
                return PerformanceClock.Origin;
            }), 1);
            prototype.DefineOwn("toJSON", new CollectionMethod("toJSON", 0, (receiver, _) => {
                if (receiver is not PerformanceNamespace performance) throw new InvalidOperationException("Performance receiver required");
                var result = new JsDynamicObject();
                result.DefineOwn("timeOrigin", performance.Get("timeOrigin"));
                return result;
            }));
            prototype.DefineMethod(PropertyKey(ToStringTagSymbol), "Performance", false);
            return prototype;
        }
    }
    class NativeNamespaceFunction(string name, FunctionBody body, int length, object numeric = null) : JsFunction(body, numeric, name, length)
    {
        internal override bool IsReadOnlyOwnProperty(string key) => key == "prototype" || base.IsReadOnlyOwnProperty(key);
        public override object Set(string key, object value) => key == "prototype" ? throw new InvalidOperationException("Function prototype is read-only") : base.Set(key, value);
        readonly HashSet<string> hidden = new();
        internal override void Define(Descriptor descriptor) { base.Define(descriptor); hidden.Remove(descriptor.Key); }
        public override bool DeleteOwn(string key) { bool removed = base.DeleteOwn(key); if (removed) hidden.Remove(key); return removed; }
        internal override bool ForInEnumerable(string key) => !hidden.Contains(key) && base.ForInEnumerable(key);
        internal void Member(string name, object value) { DefineOwn(name, value); hidden.Add(name); }
        public override object OwnKeys() { var keys = (JsArray)base.OwnKeys(); var result = new JsArray(0); for (uint i = 0; i < keys.Length(); i++) { var key = keys.ElementAt(i); if (!hidden.Contains((string)key)) result.Append(key); } return result; }
    }
    sealed class NumberNamespace : NativeNamespaceFunction
    {
        internal NumberNamespace() : base("Number", static args => args.Length == 0 ? 0d : ExplicitNumber(FunctionArgument(args, 0)), 1, (RawNumberFunction1)(static value => value))
        {
            var prototype = new JsBoxedPrimitive(0d, true);
            prototype.DefineHidden("constructor", this);
            prototype.DefineHidden("valueOf", PrimitiveMethod(0d, false));
            prototype.DefineHidden("toString", PrimitiveMethod(0d, true));
            prototype.DefineHidden("toLocaleString", new NumberLocaleFunction());
            prototype.DefineHidden("toFixed", new NumberFixedFunction());
            prototype.DefineHidden("toExponential", new NumberPrecisionFunction(false));
            prototype.DefineHidden("toPrecision", new NumberPrecisionFunction(true));
            UseObjectPrototype(prototype);
            Member("parseInt", NumberParsers.Integer); Member("parseFloat", NumberParsers.Float);
            Member("isNaN", NumberPredicateFunction(0)); Member("isFinite", NumberPredicateFunction(1)); Member("isInteger", NumberPredicateFunction(2)); Member("isSafeInteger", NumberPredicateFunction(3));
            Member("NaN", double.NaN); Member("POSITIVE_INFINITY", double.PositiveInfinity); Member("NEGATIVE_INFINITY", double.NegativeInfinity); Member("MAX_SAFE_INTEGER", 9007199254740991d); Member("MIN_SAFE_INTEGER", -9007199254740991d); Member("EPSILON", Math.Pow(2, -52)); Member("MAX_VALUE", double.MaxValue); Member("MIN_VALUE", double.Epsilon);
        }
        internal override bool IsReadOnlyOwnProperty(string key) => key is "NaN" or "POSITIVE_INFINITY" or "NEGATIVE_INFINITY" or "MAX_SAFE_INTEGER" or "MIN_SAFE_INTEGER" or "EPSILON" or "MAX_VALUE" or "MIN_VALUE" || base.IsReadOnlyOwnProperty(key);
        internal override bool OwnPropertyConfigurable(string key) => key is not ("NaN" or "POSITIVE_INFINITY" or "NEGATIVE_INFINITY" or "MAX_SAFE_INTEGER" or "MIN_SAFE_INTEGER" or "EPSILON" or "MAX_VALUE" or "MIN_VALUE") && base.OwnPropertyConfigurable(key);
        public override double? InvokeNumber0() => 0d;
        public override object Construct(object[] arguments) => new JsBoxedPrimitive(arguments.Length == 0 ? 0d : ExplicitNumber(arguments[0]));
        internal override bool CanInitializeDerived => true;
        internal override object InitializeDerived(object instance, object[] arguments)
        {
            var result = (TsObject)Construct(arguments);
            result.SetPrototype(((TsObject)instance).PropertyPrototype); return result;
        }
        internal override object InitializeDerived(object instance, object[] arguments, JsFunction newTarget)
        {
            var result = (TsObject)Construct(arguments);
            result.SetPrototype(ConstructionPrototype(newTarget)); return result;
        }
    }
    static object ObjectValue(object value) => IsNullish(value) ? new JsDynamicObject() : ToObject(value);
    sealed class ObjectConstructorFunction() : NativeNamespaceFunction("Object", static args => ObjectValue(FunctionArgument(args, 0)), 1)
    {
        public override object Construct(object[] arguments) => ObjectValue(FunctionArgument(arguments, 0));
        internal override bool CanInitializeDerived => true;
        // Object used as a base constructor initializes the subclass allocation;
        // unlike a direct Object(value) call, it does not return the argument.
        internal override object InitializeDerived(object instance, object[] arguments) => instance;
    }
    static object PrimitiveConstructorValue(object[] arguments, bool text) => text ? arguments.Length == 0 ? "" : arguments[0] is JsSymbol symbol ? symbol.Display : StringValue(arguments[0]) : BoxBoolean(Truthy(FunctionArgument(arguments, 0)));
    sealed class PrimitiveConstructorFunction : NativeNamespaceFunction
    {
        readonly bool text;
        internal PrimitiveConstructorFunction(string name, bool text) : base(name, args => PrimitiveConstructorValue(args, text), 1)
        {
            this.text = text;
            var prototype = new JsBoxedPrimitive(text ? "" : BoxBoolean(false), true);
            if (text)
            {
                DefineStringFormatting(prototype); DefineStringBoundaries(prototype); DefineStringHtml(prototype);
                Member("raw", new JsFunction((FunctionBody)StringRaw, null, "raw", 1));
                Member("fromCharCode", new JsFunction((FunctionBody)StringFromCharCode, null, "fromCharCode", 1));
                Member("fromCodePoint", new JsFunction((FunctionBody)StringFromCodePoint, null, "fromCodePoint", 1));
            }
            prototype.DefineHidden("constructor", this);
            prototype.DefineHidden("valueOf", PrimitiveMethod(prototype.Value, false));
            prototype.DefineHidden("toString", PrimitiveMethod(prototype.Value, true));
            UseObjectPrototype(prototype);
        }
        public override object Construct(object[] arguments)
        {
            if (text && FunctionArgument(arguments, 0) is JsSymbol) throw new InvalidOperationException("Cannot convert a symbol to a string");
            return new JsBoxedPrimitive(PrimitiveConstructorValue(arguments, text));
        }
        internal override bool CanInitializeDerived => true;
        internal override object InitializeDerived(object instance, object[] arguments)
        {
            var result = (TsObject)Construct(arguments);
            result.SetPrototype(((TsObject)instance).PropertyPrototype); return result;
        }
        internal override object InitializeDerived(object instance, object[] arguments, JsFunction newTarget)
        {
            var result = (TsObject)Construct(arguments);
            result.SetPrototype(ConstructionPrototype(newTarget)); return result;
        }
    }
    static object SetObjectPrototype(object target, object prototype)
    {
        RequireObject(target);
        if (prototype is not null && prototype is not TsObject) throw new InvalidOperationException("Prototype must be an object or null");
        if (target is TsObject obj) obj.SetPrototype(prototype as TsObject);
        return target;
    }
    static NativeNamespaceFunction ObjectNamespace()
    {
        var result = new ObjectConstructorFunction();
        result.UseObjectPrototype(DefaultClassObjectPrototype);
        DefaultClassObjectPrototype.DefineMethod("constructor",result);
        result.Member("create", new JsFunction((FunctionBody)(static args => ObjectCreate(FunctionArgument(args, 0), FunctionArgument(args, 1))), null, "create", 2));
        result.Member("defineProperty", new JsFunction((FunctionBody)(static args => ObjectDefineProperty(FunctionArgument(args, 0), FunctionArgument(args, 1), FunctionArgument(args, 2))), null, "defineProperty", 3));
        result.Member("defineProperties", new JsFunction((FunctionBody)(static args => ObjectDefineProperties(FunctionArgument(args, 0), FunctionArgument(args, 1))), null, "defineProperties", 2));
        result.Member("fromEntries", new JsFunction((FunctionBody)(static args => ObjectFromEntries(FunctionArgument(args, 0))), null, "fromEntries", 1));
        result.Member("groupBy", new JsFunction((FunctionBody)(static args => ObjectGroupBy(FunctionArgument(args, 0), FunctionArgument(args, 1))), null, "groupBy", 2));
        result.Member("assign", new ObjectAssignFunction());
        result.Member("is", new JsFunction((FunctionBody)(static args => BoxBoolean(SameValue(FunctionArgument(args, 0), FunctionArgument(args, 1)))), null, "is", 2));
        result.Member("isExtensible", new JsFunction((FunctionBody)(static args => BoxBoolean(ObjectExtensible(FunctionArgument(args, 0)))), null, "isExtensible", 1));
        result.Member("preventExtensions", new JsFunction((FunctionBody)(static args => ObjectPreventExtensions(FunctionArgument(args, 0))), null, "preventExtensions", 1));
        result.Member("seal", new JsFunction((FunctionBody)(static args => SetObjectIntegrity(FunctionArgument(args, 0), false)), null, "seal", 1));
        result.Member("freeze", new JsFunction((FunctionBody)(static args => SetObjectIntegrity(FunctionArgument(args, 0), true)), null, "freeze", 1));
        result.Member("isSealed", new JsFunction((FunctionBody)(static args => BoxBoolean(ObjectIntegrity(FunctionArgument(args, 0), false))), null, "isSealed", 1));
        result.Member("isFrozen", new JsFunction((FunctionBody)(static args => BoxBoolean(ObjectIntegrity(FunctionArgument(args, 0), true))), null, "isFrozen", 1));
        result.Member("getOwnPropertyDescriptor", new JsFunction((FunctionBody)(static args => ObjectOwnDescriptor(FunctionArgument(args, 0), FunctionArgument(args, 1))), null, "getOwnPropertyDescriptor", 2));
        result.Member("getOwnPropertyDescriptors", new JsFunction((FunctionBody)(static args => ObjectOwnDescriptors(FunctionArgument(args, 0))), null, "getOwnPropertyDescriptors", 1));
        result.Member("getOwnPropertySymbols", new JsFunction((FunctionBody)(static args => SymbolPropertyKeys(ToObject(FunctionArgument(args, 0)).OwnPropertyNames())), null, "getOwnPropertySymbols", 1));
        result.Member("getOwnPropertyNames", new JsFunction((FunctionBody)(static args => StringPropertyKeys(ToObject(FunctionArgument(args, 0)).OwnPropertyNames())), null, "getOwnPropertyNames", 1));
        result.Member("keys", GetObjectKeysFunction()); result.Member("values", GetObjectValuesFunction()); result.Member("entries", GetObjectEntriesFunction());
        result.Member("hasOwn", new JsFunction((FunctionBody)(static args => BoxBoolean(HasOwn(FunctionArgument(args, 0), FunctionArgument(args, 1)))), null, "hasOwn", 2));
        result.Member("getPrototypeOf", new JsFunction((FunctionBody)(static args => ToObject(FunctionArgument(args, 0)).PropertyPrototype), null, "getPrototypeOf", 1));
        result.Member("setPrototypeOf", new JsFunction((FunctionBody)(static args => SetObjectPrototype(FunctionArgument(args, 0), FunctionArgument(args, 1))), null, "setPrototypeOf", 2)); return result;
    }
    // IDs match compiler/il_builtins.cs. Built-in global bindings are fixed;
    // their members are still read normally and may be replaced by user code.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static object BuiltinNamespaceById(int id) => id switch
    {
        0 => RuntimeNamespaces.Promise,
        1 => RuntimeNamespaces.Map,
        2 => RuntimeNamespaces.Set,
        3 => RuntimeNamespaces.Array,
        4 => RuntimeNamespaces.Object,
        5 => RuntimeNamespaces.Number,
        6 => RuntimeNamespaces.String,
        7 => RuntimeNamespaces.Boolean,
        8 => RuntimeNamespaces.Math,
        9 => RuntimeNamespaces.Reflect,
        10 => RuntimeNamespaces.Json,
        11 => RuntimeNamespaces.Console,
        12 => RuntimeNamespaces.Performance,
        _ => Undefined
    };
    static class RuntimeNamespaces
    {
        internal static readonly TsObject Intl = CreateIntlNamespace();
        internal static readonly TsObject Reflect = CreateReflectNamespace();
        internal static readonly TsObject Json = CreateJsonNamespace();
        internal static readonly TsObject Console = new ConsoleNamespace();
        internal static readonly TsObject ArrayBuffer = new BinaryBufferConstructor();
        internal static readonly TsObject DataView = new BinaryViewConstructor();
        internal static readonly TsObject URL = new UrlConstructor();
        internal static readonly TsObject URLSearchParams = new SearchParamsConstructor();
        internal static readonly TsObject Blob = new BlobConstructor();
        internal static readonly TsObject File = new FileConstructor();
        internal static readonly TsObject DOMException = new DomExceptionConstructor();
        internal static readonly TsObject CryptoType = new CryptoConstructorFunction(false), SubtleCryptoType = new CryptoConstructorFunction(true);
        internal static readonly TsObject Crypto = new CryptoValue(false), SubtleCrypto = new CryptoValue(true);
        internal static readonly TsObject TextEncoder = new TextEncoderConstructor();
        internal static readonly TsObject TextDecoder = new TextDecoderConstructor();
        internal static readonly TsObject Math = new MathNamespace();
        internal static readonly TsObject Performance = new PerformanceNamespace();
        internal static readonly JsFunction Object = ObjectNamespace();
        internal static readonly JsFunction Number = new NumberNamespace();
        internal static readonly JsFunction BigInt = new BigIntFunction();
        internal static readonly JsFunction String = new PrimitiveConstructorFunction("String", true);
        internal static readonly JsFunction Boolean = new PrimitiveConstructorFunction("Boolean", false);
        internal static readonly JsFunction Array = new ArrayConstructorFunction();
        internal static readonly JsFunction Promise = new PromiseConstructorFunction();
        internal static readonly JsFunction Date = new DateConstructor();
        internal static readonly JsFunction RegExp = new RegExpConstructor();
        internal static readonly JsFunction Map = new CollectionConstructor(false);
        internal static readonly JsFunction Set = new CollectionConstructor(true);
        internal static readonly JsFunction Symbol = new SymbolFunction();
        internal static readonly JsFunction Iterator = new IteratorConstructor();
        internal static readonly JsFunction DisposableStack = new DisposableStackConstructor(false);
        internal static readonly JsFunction AsyncDisposableStack = new DisposableStackConstructor(true);
        internal static readonly JsFunction FinalizationRegistry = new FinalizationRegistryConstructor();
        internal static readonly JsFunction WeakRef = new WeakRefConstructor();
        internal static readonly JsFunction WeakMap = new WeakCollectionConstructor(false);
        internal static readonly JsFunction WeakSet = new WeakCollectionConstructor(true);
        internal static readonly JsFunction QueueMicrotask = CreateQueueMicrotask();
    }
    internal static JsFunction GetObjectConstructor() => RuntimeNamespaces.Object;
    public static void ConsoleLog(object[] args) => CallMethod(RuntimeNamespaces.Console.Get("log"), RuntimeNamespaces.Console, args);
    public static double PerformanceNow() => CallMethodNumber0(RuntimeNamespaces.Performance.Get("now"), RuntimeNamespaces.Performance).GetValueOrDefault(double.NaN);
    public static object BuiltinNamespace(string name) => name == "__globalReference" ? AmbientGlobals.Reference : name == "Proxy" ? ProxyBuiltins.Constructor : name == "ReadableStreamDefaultController" ? CustomControllerMethods.Constructor : name == "ReadableStreamBYOBReader" ? ByobReaderMethods.Constructor : name == "ReadableStreamBYOBRequest" ? ByobRequestMethods.Constructor : name == "ReadableByteStreamController" ? ByteControllerMethods.Constructor : name == "CountQueuingStrategy" ? QueuingStrategies.Count : name == "ByteLengthQueuingStrategy" ? QueuingStrategies.Bytes : name == "WritableStream" ? WritableBuiltins.Stream : name == "WritableStreamDefaultWriter" ? WritableBuiltins.Writer : name == "WritableStreamDefaultController" ? WritableBuiltins.Controller : name == "TransformStream" ? TransformBuiltins.Stream : name == "TransformStreamDefaultController" ? TransformBuiltins.Controller : name == "TextEncoderStream" ? TextEncodingStreams.Encoder : name == "TextDecoderStream" ? TextEncodingStreams.Decoder : name == "CompressionStream" ? CompressionStreams.Constructor : name == "DecompressionStream" ? DecompressionStreams.Constructor : name == "ReadableStream" ? ReadableStreams.Constructor : name == "ReadableStreamDefaultReader" ? BufferedReaderMethods.Constructor : name == "Function" ? FunctionPrototypeState.Constructor : name == "fetch" ? FetchFunctions.Value : name == "FormData" ? FormDataConstructors.Value : name == "Request" ? RequestConstructors.Value : name == "Response" ? ResponseConstructors.Value : name == "Headers" ? HeaderConstructors.Value : name == "CryptoKey" ? CryptoKeys.Constructor : name == "Atomics" ? AtomicsNamespace.Value : name == "SharedArrayBuffer" ? SharedBuffers.Constructor : name == "AbortController" ? AbortConstructors.Controller : name == "AbortSignal" ? AbortConstructors.Signal : name == "Event" ? EventConstructors.Event : name == "CustomEvent" ? EventConstructors.Custom : name == "EventTarget" ? EventConstructors.Target : name == "globalThis" ? GlobalEnvironment.Value : name == "__legacyParam" ? LegacyDecoratorFunctions.Parameter : name == "__legacyClass" ? LegacyDecoratorFunctions.Class : name == "__legacyMember" ? LegacyDecoratorFunctions.Member : name == "__asyncGeneratorCreate" ? AsyncGeneratorFunctions.Create : name == "__asyncGeneratorDelegate" ? AsyncGeneratorFunctions.Delegate : name == "__decoratorPlan" ? DecoratorFunctions.Create : name == "__decoratorStore" ? DecoratorFunctions.Store : name == "__decoratorMember" ? DecoratorFunctions.Configure : name == "__decoratorApply" ? DecoratorFunctions.Apply : name == "__decoratorRun" ? DecoratorFunctions.Run : name == "__decoratorInit" ? DecoratorFunctions.Init : name == "__decoratorAfter" ? DecoratorFunctions.After : name == "__decoratorDone" ? DecoratorFunctions.Done : name == "__generatorCreate" ? GeneratorFunctions.Create : name == "__generatorYield" ? GeneratorFunctions.Yield : name == "__generatorDelegate" ? GeneratorFunctions.Delegate : name == "__classKey" ? ClassDefinitionFunctions.Key : name == "__classMethod" ? ClassDefinitionFunctions.Method : name == "__classAccessor" ? ClassDefinitionFunctions.Accessor : name == "__classPrivateToken" ? ClassDefinitionFunctions.PrivateToken : name == "__classPrivate" ? ClassDefinitionFunctions.Private : name == "__moduleRegistry" ? DynamicModuleFunctions.Registry : name == "__moduleCreate" ? DynamicModuleFunctions.Create : name == "__moduleDepend" ? DynamicModuleFunctions.Depend : name == "__moduleAlias" ? DynamicModuleFunctions.Alias : name == "__moduleRun" ? DynamicModuleFunctions.Run : name == "__moduleImport" ? DynamicModuleFunctions.Import : name == "__usingAddAsync" ? UsingFunctions.AddAsync : name == "__usingDisposeAsync" ? UsingFunctions.DisposeAsync : name == "__usingStack" ? UsingFunctions.Stack : name == "__usingAdd" ? UsingFunctions.Add : name == "__usingError" ? UsingFunctions.Error : name == "__usingDispose" ? UsingFunctions.Dispose : name == "BigInt" ? RuntimeNamespaces.BigInt : name == "Symbol" ? RuntimeNamespaces.Symbol : name == "Iterator" ? RuntimeNamespaces.Iterator : name == "__importMeta" ? ImportMetaFunction.Value : name == "DisposableStack" ? RuntimeNamespaces.DisposableStack : name == "AsyncDisposableStack" ? RuntimeNamespaces.AsyncDisposableStack : name == "FinalizationRegistry" ? RuntimeNamespaces.FinalizationRegistry : name == "WeakRef" ? RuntimeNamespaces.WeakRef : name == "__templateText" ? TemplateTextFunction.Value : name == "__templateObject" ? TemplateObjectFunction.Value : name == "Date" ? RuntimeNamespaces.Date : name == "RegExp" ? RuntimeNamespaces.RegExp : name == "Intl" ? RuntimeNamespaces.Intl : name == "Reflect" ? RuntimeNamespaces.Reflect : name == "JSON" ? RuntimeNamespaces.Json : name == "escape" ? LegacyEscapes.Escape : name == "unescape" ? LegacyEscapes.Unescape : name == "atob" ? Base64Functions.Decode : name == "btoa" ? Base64Functions.Encode : name == "encodeURI" ? UriFunctions.Encode : name == "encodeURIComponent" ? UriFunctions.EncodeComponent : name == "decodeURI" ? UriFunctions.Decode : name == "decodeURIComponent" ? UriFunctions.DecodeComponent : name == "isNaN" ? GlobalNumberPredicates.IsNaN : name == "isFinite" ? GlobalNumberPredicates.IsFinite : name == "parseInt" ? NumberParsers.Integer : name == "parseFloat" ? NumberParsers.Float : name == "WeakMap" ? RuntimeNamespaces.WeakMap : name == "WeakSet" ? RuntimeNamespaces.WeakSet : name == "Map" ? RuntimeNamespaces.Map : name == "Set" ? RuntimeNamespaces.Set : name == "Promise" ? RuntimeNamespaces.Promise : name == "queueMicrotask" ? RuntimeNamespaces.QueueMicrotask : name == "Array" ? RuntimeNamespaces.Array : System.Array.IndexOf(TypedArrayNames, name) >= 0 ? GetTypedArrayConstructor(name) : name == "ArrayBuffer" ? RuntimeNamespaces.ArrayBuffer : name == "DataView" ? RuntimeNamespaces.DataView : name == "setTimeout" ? TimerFunctions.Timeout : name == "setInterval" ? TimerFunctions.Interval : name == "clearTimeout" || name == "clearInterval" ? TimerFunctions.Clear(name) : name == "structuredClone" ? StructuredCloneFunction.Value : name == "crypto" ? RuntimeNamespaces.Crypto : name == "Crypto" ? RuntimeNamespaces.CryptoType : name == "SubtleCrypto" ? RuntimeNamespaces.SubtleCryptoType : name == "DOMException" ? RuntimeNamespaces.DOMException : name == "File" ? RuntimeNamespaces.File : name == "Blob" ? RuntimeNamespaces.Blob : name == "URL" ? RuntimeNamespaces.URL : name == "URLSearchParams" ? RuntimeNamespaces.URLSearchParams : name == "TextEncoder" ? RuntimeNamespaces.TextEncoder : name == "TextDecoder" ? RuntimeNamespaces.TextDecoder : name == "Math" ? RuntimeNamespaces.Math : name == "console" ? RuntimeNamespaces.Console : name == "performance" ? RuntimeNamespaces.Performance : name == "Object" ? RuntimeNamespaces.Object : name == "Number" ? RuntimeNamespaces.Number : name == "String" ? RuntimeNamespaces.String : name == "Boolean" ? RuntimeNamespaces.Boolean : Undefined;
}
