using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    enum FieldAccess { ReadNumber,ReadBoolean,ReadValue,WriteNumber,WriteValue,DefineNumber,DefineValue }
    readonly HashSet<(int Type,int Index,FieldAccess Access)> fieldAccesses=[];
    bool NativeField(int receiver,int name,out int type,out int index)
    {
        type=il_class_field_owner(receiver,c,proofs);index=-1;
        if(type==0||name==0)return false;
        var members=ClassFieldPlan.For(c).Members[type];
        for(int i=0;i<members.Count;i++)if(same(get_field(members[i],c).name,name,c)) {
            index=i;constructedClasses.Add(type);return true;
        }
        return false;
    }
    string FieldHelper(int type,int index,FieldAccess access)
    {
        fieldAccesses.Add((type,index,access));return $"NativeClass{type}.{access}{index}";
    }
    string NativeFieldRead(int id)
    {
        Node n=Node(id);
        if(!NativeField(n.left,n.name,out int type,out int index))return null;
        int fieldType=get_field(ClassFieldPlan.For(c).Members[type][index],c).type;
        FieldAccess access=Kind(fieldType)==TypeKind.Number&&Kind(n.type)==TypeKind.Number?FieldAccess.ReadNumber:
            Kind(fieldType)==TypeKind.Boolean&&Kind(n.type)==TypeKind.Boolean?FieldAccess.ReadBoolean:FieldAccess.ReadValue;
        string call=$"{FieldHelper(type,index,access)}({Box(n.left)})";
        // An Any read must see a dynamically changed value, including when
        // the class is inferred from a hidden receiver under an assertion.
        return access==FieldAccess.ReadValue?ConvertObject(call,n.type):call;
    }
    string NativeFieldWrite(int target,int value,int resultType)
    {
        Node n=Node(target);
        if(!NativeField(n.left,n.name,out int type,out int index))return null;
        bool numeric=Kind(Node(value).type)==TypeKind.Number;
        string call=$"{FieldHelper(type,index,numeric?FieldAccess.WriteNumber:FieldAccess.WriteValue)}({Box(n.left)},{(numeric?Expression(value):Box(value))})";
        if(numeric&&Kind(resultType)==TypeKind.Number)return call;
        return ConvertObject(numeric?$"Js.BoxNumber({call})":call,resultType);
    }
    string NativeFieldDefinition(int id)
    {
        Node n=Node(id);
        if(n.third!=0||n.constant||!NativeField(n.left,n.name,out int type,out int index))return null;
        bool numeric=Kind(Node(n.right).type)==TypeKind.Number;
        return $"{FieldHelper(type,index,numeric?FieldAccess.DefineNumber:FieldAccess.DefineValue)}({Box(n.left)},{(numeric?Expression(n.right):Box(n.right))});\n";
    }
    string NativeFieldHelpers(int type)
    {
        var code=new StringBuilder();
        foreach(var access in fieldAccesses.Where(item=>item.Type==type).OrderBy(item=>item.Index).ThenBy(item=>item.Access)) {
            int index=access.Index;
            int fieldType=get_field(ClassFieldPlan.For(c).Members[type][index],c).type;
            string key=Literal(Text(get_field(ClassFieldPlan.For(c).Members[type][index],c).name));
            string name=$"{access.Access}{index}";
            string guard=$"receiver is NativeClass{type} instance";
            if(access.Access is FieldAccess.ReadNumber or FieldAccess.ReadBoolean or FieldAccess.ReadValue) {
                string result=access.Access switch {FieldAccess.ReadNumber=>"double?",FieldAccess.ReadBoolean=>"bool?",_=>"object"};
                string value=$"instance.field{index}",fallback=$"Js.Get(receiver,{key})";
                if(access.Access==FieldAccess.ReadNumber)fallback=$"Js.GetNumber(receiver,{key})";
                else if(access.Access==FieldAccess.ReadBoolean)fallback=$"Js.CastBoolean({fallback},\"checked conversion failed\")";
                else value=BoxCode(value,fieldType);
                code.AppendLine($"public static {result} {name}(object receiver)=>{guard}&&instance.NumericFieldState({index})==3?{value}:{fallback};");
            } else {
                bool define=access.Access is FieldAccess.DefineNumber or FieldAccess.DefineValue;
                bool numeric=access.Access is FieldAccess.WriteNumber or FieldAccess.DefineNumber;
                string valueType=numeric?"double?":"object",result=define?"void":valueType;
                string tryMethod=$"Try{(define?"Define":"Set")}Class{(numeric?"Number":"Value")}";
                code.AppendLine($"public static {result} {name}(object receiver,{valueType} value){{");
                if(define)code.AppendLine("receiver=Js.ResolveThis(receiver);");
                code.AppendLine($"if({guard}&&instance.{tryMethod}({index},value))return{(define?"":" value")};");
                string store=define?$"Js.DefineClassField(receiver,{key},{(numeric?"Js.BoxNumber(value)":"value")});":
                    numeric?$"Js.SetNumber(receiver,{key},value);":$"Js.Set(receiver,{key},value);";
                code.AppendLine(store+(define?"":"return value;")+"}");
            }
        }
        return code.ToString();
    }
}
