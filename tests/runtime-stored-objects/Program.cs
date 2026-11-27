using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

sealed class PlainDynamic:JsDynamicObject,IStoredDynamicObject { }
sealed class PlainClass:JsClassInstance,IStoredClassInstance { }
sealed class OtherDynamic:JsDynamicObject
{
    public override object Get(string key)=>key=="x"?7d:base.Get(key);
    public override object GetWithReceiver(string key,object receiver)=>key=="x"?7d:base.GetWithReceiver(key,receiver);
    public override double? GetNumberProperty(string key)=>key=="x"?8d:base.GetNumberProperty(key);
    public override bool HasOwn(string key)=>key=="virtual"||base.HasOwn(key);
}
sealed class OtherClass:JsClassInstance
{
    public override object Get(string key)=>key=="x"?7d:base.Get(key);
    public override object GetWithReceiver(string key,object receiver)=>key=="x"?7d:base.GetWithReceiver(key,receiver);
    public override double? GetNumberProperty(string key)=>key=="x"?8d:base.GetNumberProperty(key);
    public override bool HasOwn(string key)=>key=="virtual"||base.HasOwn(key);
}
// A marker on the wrong runtime family must not pass a same-kind guard.
sealed class WrongFamily:JsClassInstance,IStoredDynamicObject { }
static class Program
{
    static void Check(bool condition,string name) {if(!condition)throw new Exception(name);}
    static object ObjectCall(string name,params object[] args) {object obj=Js.BuiltinNamespace("Object");return Js.CallMethod(Js.Get(obj,name),obj,args);}
    static void Define(object value,string name,params (string,object)[] fields)
    {
        var descriptor=new JsDynamicObject();
        foreach(var (key,field) in fields)descriptor.DefineOwn(key,field);
        ObjectCall("defineProperty",value,name,descriptor);
    }
    static int Main(string[] args)
    {
        try {Run(args);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
    }
    static void Run(string[] args)
    {
        foreach(TsObject value in new TsObject[]{new PlainDynamic(),new PlainClass()}) {
            Js.SetNumber(value,"x",1);
            object token=Js.BeginNumberPropertyWrite(value,"x");
            Check(token!=null,"marked data write");Js.FinishNumberPropertyWrite(token,4);
            Check(Js.GetNumber(value,"x")==4,"marked read");
            Check(Js.AddNumberProperty(value,"x",1,false)==5,"marked update");
            int reads=0;
            Define(value,"x",("get",new JsFunction((FunctionBody)(_=>{reads++;return 9d;}),null,"get x",0)),("configurable",true));
            Check(Js.BeginNumberPropertyWrite(value,"x")==null,"accessor cannot borrow storage");
            Check(Js.GetNumber(value,"x")==9&&reads==1,"accessor is observed");
            Define(value,"x",("value",8d),("writable",false),("enumerable",false),("configurable",true));
            bool rejected=false;try{Js.SetNumber(value,"x",3);}catch(InvalidOperationException){rejected=true;}
            Check(rejected,"readonly descriptor");
        }
        foreach(TsObject value in new TsObject[]{new OtherDynamic(),new OtherClass()}) {
            value.DefineOwn("x",1d);
            Check((double)Js.Get(value,"x")==7&&Js.GetNumber(value,"x")==8,"CLR read overrides");
            Check(value.HasOwn("virtual"),"CLR membership override");
            Check(Js.BeginNumberPropertyWrite(value,"x")==null,"unmarked CLR write fallback");
            Check(Js.AddNumberProperty(value,"x",1,false)==9,"unmarked CLR numeric fallback");
        }
        var wrong=new WrongFamily();wrong.DefineOwn("x",1d);
        Check(Js.BeginNumberPropertyWrite(wrong,"x")==null,"wrong-family marker");
        var parent=new PlainDynamic();int sets=0;
        Define(parent,"value",("set",new JsFunction((FunctionBody)(_=>{sets++;return Js.GetUndefined();}),null,"set value",1)));
        var child=new PlainDynamic();ObjectCall("setPrototypeOf",child,parent);Js.SetNumber(child,"value",2);
        Check(sets==1&&!child.HasOwn("value"),"inherited setter");
        object json=Js.BuiltinNamespace("JSON");
        Check((string)Js.CallMethod(Js.Get(json,"stringify"),json,new object[]{wrong})=="{\"x\":1}","wrong-family JSON fallback");
        foreach(string path in args)CheckGeneratedTypes(path);
        Console.WriteLine("PASS stored object contracts and CLR fallbacks");
    }
    static void CheckGeneratedTypes(string path)
    {
        using var file=File.OpenRead(path);using var pe=new PEReader(file);var reader=pe.GetMetadataReader();
        string Name(EntityHandle handle)=>handle.Kind switch {
            HandleKind.TypeReference=>reader.GetString(reader.GetTypeReference((TypeReferenceHandle)handle).Name),
            HandleKind.TypeDefinition=>reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)handle).Name),_=>""
        };
        int count=0;
        foreach(var handle in reader.TypeDefinitions) {
            var type=reader.GetTypeDefinition(handle);
            var contracts=type.GetInterfaceImplementations().Select(item=>Name(reader.GetInterfaceImplementation(item).Interface)).ToArray();
            bool dynamic=contracts.Contains(nameof(IStoredDynamicObject)),instance=contracts.Contains(nameof(IStoredClassInstance));
            if(!dynamic&&!instance)continue;
            count++;string name=reader.GetString(type.Name);
            Check(dynamic!=instance&&Name(type.BaseType)==(dynamic?nameof(JsDynamicObject):nameof(JsClassInstance)),"generated storage family: "+name);
            Check((type.Attributes&TypeAttributes.Sealed)!=0,"generated storage type must be sealed: "+name);
            Check(type.GetFields().Count==0,"generated storage type adds fields: "+name);
            Check(type.GetMethods().All(method=>reader.GetString(reader.GetMethodDefinition(method).Name)==".ctor"),"generated storage type adds methods: "+name);
        }
        Check(count>0,"no generated storage contracts in "+path);
    }
}

