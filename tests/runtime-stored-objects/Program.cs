using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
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
        for(int i=0;i<args.Length;i++) {
            bool native=args[i]=="--native",methods=args[i]=="--methods",literals=args[i]=="--literals",push=args[i]=="--push";
            CheckGeneratedTypes(native||methods||literals||push?args[++i]:args[i],native,methods,literals,push);
        }
        Console.WriteLine("PASS stored object contracts and CLR fallbacks");
    }
    static void CheckGeneratedTypes(string path,bool requireNative,bool requireMethods,bool requireLiterals,bool requirePush)
    {
        using var file=File.OpenRead(path);using var pe=new PEReader(file);var reader=pe.GetMetadataReader();
        string Name(EntityHandle handle)=>handle.IsNil?"":handle.Kind switch {
            HandleKind.TypeReference=>reader.GetString(reader.GetTypeReference((TypeReferenceHandle)handle).Name),
            HandleKind.TypeDefinition=>reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)handle).Name),_=>""
        };
        int count=0,nativeCount=0,ordinaryClassCount=0,methodCount=0,capturedMethods=0;var fieldKinds=new HashSet<byte>();var nativeHelpers=new HashSet<string>();
        foreach(var handle in reader.TypeDefinitions) {
            var type=reader.GetTypeDefinition(handle);
            var contracts=type.GetInterfaceImplementations().Select(item=>Name(reader.GetInterfaceImplementation(item).Interface)).ToArray();
            bool dynamic=contracts.Contains(nameof(IStoredDynamicObject)),instance=contracts.Contains(nameof(IStoredClassInstance));
            string name=reader.GetString(type.Name);
            if(Name(type.BaseType)==nameof(JsMethodFunction)) {
                methodCount++;
                Check((type.Attributes&TypeAttributes.Sealed)!=0,"generated method must be sealed: "+name);
                if(type.GetFields().Count>0)capturedMethods++;
                Check(type.GetFields().All(field=>(reader.GetFieldDefinition(field).Attributes&FieldAttributes.InitOnly)!=0),"method capture cells must be readonly: "+name);
                var overrides=type.GetMethods().Select(method=>reader.GetString(reader.GetMethodDefinition(method).Name)).ToHashSet();
                Check(overrides.IsSupersetOf(new[]{"InvokeWithReceiver","InvokeReceiver0","InvokeReceiverNumber1","InvokeReceiverArgument1","InvokeReceiverNumber2"}),"typed method entries: "+name);
            }
            if(name.StartsWith("NativeClass",StringComparison.Ordinal)) {
                nativeCount++;
                Check(!dynamic&&!instance,"native fields cannot use ordinary storage contracts: "+name);
                Check(Name(type.BaseType)==nameof(JsNumericClassInstance),"native field runtime base: "+name);
                Check((type.Attributes&TypeAttributes.Sealed)!=0&&type.GetFields().Count>0,"native fields must be sealed and contain CLR fields: "+name);
                var methods=type.GetMethods().Select(method=>reader.GetString(reader.GetMethodDefinition(method).Name)).ToHashSet();
                nativeHelpers.UnionWith(methods);
                Check(methods.IsSupersetOf(new[]{"NumericFieldIndex","ReadNumericField","WriteNumericField","CopyNumericFields"}),"native field accessors: "+name);
                foreach(var field in type.GetFields()) {
                    byte[] signature=reader.GetBlobBytes(reader.GetFieldDefinition(field).Signature);
                    Check(signature.Length==2&&signature[0]==0x06,"native field signature: "+name);
                    fieldKinds.Add(signature[1]);
                }
            }
            if(!dynamic&&!instance)continue;
            count++;
            if(instance)ordinaryClassCount++;
            Check(dynamic!=instance&&Name(type.BaseType)==(dynamic?nameof(JsDynamicObject):nameof(JsClassInstance)),"generated storage family: "+name);
            Check((type.Attributes&TypeAttributes.Sealed)!=0,"generated storage type must be sealed: "+name);
            Check(type.GetFields().Count==0,"generated storage type adds fields: "+name);
            Check(type.GetMethods().All(method=>reader.GetString(reader.GetMethodDefinition(method).Name)==".ctor"),"generated storage type adds methods: "+name);
        }
        Check(count>0,"no generated storage contracts in "+path);
        if(requireNative) {
            Check(nativeCount>0,"eligible fixture did not generate native fields");
            Check(fieldKinds.IsSupersetOf(new byte[]{0x0d,0x0e,0x02,0x1c}),"expected double/string/bool/object fields");
            Check(ordinaryClassCount>0,"inherited class did not retain ordinary storage");
            Check(nativeHelpers.Contains("AllocateKnown"),"missing known-class allocation helper");
            Check(reader.TypeDefinitions.Any(handle=>reader.GetTypeDefinition(handle).GetMethods().Any(method=>reader.GetString(reader.GetMethodDefinition(method).Name).StartsWith("ConstructKnown",StringComparison.Ordinal))),"missing direct constructor call helper");
            foreach(string access in new[]{"ReadNumber","ReadBoolean","ReadValue","WriteNumber","WriteValue","DefineNumber","DefineValue"})
                Check(nativeHelpers.Any(name=>name.StartsWith(access,StringComparison.Ordinal)),"missing guarded field helper: "+access);
        }
        if(requireMethods) {
            Check(methodCount>0&&capturedMethods>0,"eligible methods and captured methods were not generated");
            Check(reader.MemberReferences.Any(handle=> {
                var member=reader.GetMemberReference(handle);
                return reader.GetString(member.Name)==".ctor"&&Name(member.Parent)==nameof(JsReceiverFunction);
            }),"ineligible methods did not retain receiver-function fallback");
        }
        if(requireLiterals||requirePush)CheckGeneratedCalls(pe,reader,requireLiterals,requirePush);
    }
    static void CheckGeneratedCalls(PEReader pe,MetadataReader reader,bool requireLiterals,bool requirePush)
    {
        var codes=typeof(OpCodes).GetFields(BindingFlags.Public|BindingFlags.Static).Where(field=>field.FieldType==typeof(OpCode))
            .Select(field=>(OpCode)field.GetValue(null)!).ToDictionary(code=>unchecked((ushort)code.Value));
        string MethodName(EntityHandle handle)=>handle.Kind switch {
            HandleKind.MethodDefinition=>reader.GetString(reader.GetMethodDefinition((MethodDefinitionHandle)handle).Name),
            HandleKind.MemberReference=>reader.GetString(reader.GetMemberReference((MemberReferenceHandle)handle).Name),
            HandleKind.MethodSpecification=>MethodName(reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method),_=>""
        };
        List<(OpCode Code,string Name)> Instructions(MethodDefinition method)
        {
            var result=new List<(OpCode,string)>();byte[] bytes=pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
            for(int offset=0;offset<bytes.Length;) {
                ushort key=bytes[offset++];if(key==0xfe)key=(ushort)(0xfe00|bytes[offset++]);
                OpCode code=codes[key];int size=code.OperandType switch {
                    OperandType.InlineNone=>0,OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar=>1,
                    OperandType.InlineVar=>2,OperandType.InlineI8 or OperandType.InlineR=>8,
                    OperandType.InlineSwitch=>4+4*BitConverter.ToInt32(bytes,offset),_=>4
                };
                string name=code.OperandType==OperandType.InlineMethod?MethodName(MetadataTokens.EntityHandle(BitConverter.ToInt32(bytes,offset))):"";
                result.Add((code,name));offset+=size;
            }
            return result;
        }
        int literalCalls=0,wideCalls=0,bodyFreeCalls=0,fallbackCalls=0,pushCalls=0,pushHelpers=0;
        foreach(var handle in reader.MethodDefinitions) {
            var method=reader.GetMethodDefinition(handle);string name=reader.GetString(method.Name);
            if(requirePush&&(name=="PushValue"||name=="Body"||name.Contains("_f",StringComparison.Ordinal))) {
                var calls=Instructions(method).Where(item=>item.Code==OpCodes.Call||item.Code==OpCodes.Callvirt).Select(item=>item.Name).ToHashSet();
                if(name=="PushValue") {
                    pushHelpers++;
                    Check(calls.IsSupersetOf(new[]{"IsArrayBuiltin","ArrayPushOne","CallMethodArgument"}),"push helper needs identity guard, builtin and fallback");
                } else if(calls.Contains("PushValue"))pushCalls++;
            }
            if(name=="AllocateLiterals") {
                var instructions=Instructions(method);var calls=instructions.Where(item=>item.Code==OpCodes.Call||item.Code==OpCodes.Callvirt).ToArray();
                Check(calls.Count(item=>item.Name is "InitializeDirectClass" or "InitializeDirectClassWide")==1,"literal allocation needs one final header");
                Check(instructions.Any(item=>item.Code==OpCodes.Stfld),"literal allocation must store CLR fields");
                Check(!calls.Any(item=>item.Name.Contains("DefineClass",StringComparison.Ordinal)||item.Name.Contains("_f",StringComparison.Ordinal)),"literal allocation must avoid runtime definitions and source bodies");
                if(calls.Any(item=>item.Name=="InitializeDirectClassWide"))wideCalls++;
            }
            if(!name.StartsWith("ConstructKnown",StringComparison.Ordinal))continue;
            var targets=Instructions(method).Where(item=>item.Code==OpCodes.Call||item.Code==OpCodes.Callvirt).Select(item=>item.Name).ToArray();
            if(targets.Contains("AllocateLiterals")) {
                literalCalls++;
                if(!targets.Any(target=>target.Contains("_f",StringComparison.Ordinal)))bodyFreeCalls++;
            }
            if(targets.Contains("AllocateKnown")&&targets.Any(target=>target.Contains("_f",StringComparison.Ordinal)))fallbackCalls++;
        }
        if(requireLiterals) {
            Check(literalCalls>0&&wideCalls>0&&bodyFreeCalls>0,"literal and wide paths must actually be generated");
            Check(fallbackCalls>0,"effectful or nonprimitive initializers must retain source-body calls");
        }
        if(requirePush)Check(pushHelpers>0&&pushCalls>0,"source program must actually call guarded push helper");
    }
}

