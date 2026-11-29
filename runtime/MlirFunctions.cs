using System;

public delegate object MlirFunctionBody(object environment, object receiver, object arguments);
public delegate object MlirNumber1Body(object environment, object receiver, double? value);

public static partial class Js
{
    class MlirCallable(MlirFunctionBody body, object environment, string name, int length, string source)
        : JsMethodFunction(null, null, name, length)
    {
        TsObject home;
        internal override void SetObjectHome(TsObject value) => home = value;
        protected object Environment => environment;
        protected object Receiver(object receiver) => home == null ? receiver : new JsObjectMethodReceiver(home, receiver);
        public override object InvokeWithReceiver(object receiver, object[] arguments)
            => body(environment, Receiver(receiver), arguments);
        public override string GetSourceText() => source;
    }
    sealed class MlirNumber1Callable(MlirFunctionBody body, MlirNumber1Body numberBody, object environment, string name, int length, string source)
        : MlirCallable(body, environment, name, length, source)
    {
        public override object InvokeReceiverNumber1(object receiver, double? value) => numberBody(Environment, Receiver(receiver), value);
        public override object InvokeReceiverArgument1(object receiver, object value) => InvokeReceiverNumber1(receiver, MlirCheckedNumber(value));
        public override object InvokeArgument1(object value) => InvokeReceiverArgument1(Undefined, value);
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
    static readonly FunctionBody MlirClassAllocator = static _ => new JsClassInstance();
    public static object MlirCreateClass(string name, object fields, object constructor, object parent, bool derived, string source)
        => new JsClassFunction(name, MlirClassAllocator, fields, constructor, parent, derived) { DeclaredSource = source };
    public static object MlirPrivateMember(string name, int kind) => new JsPrivateMember(name, (JsPrivateKind)kind);
}
