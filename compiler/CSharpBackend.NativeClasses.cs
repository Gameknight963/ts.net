using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string NativeClass(int type,string markers)
    {
        var fields=ClassFieldPlan.For(c).Members[type].Select((member,index)=>(Field:get_field(member,c),Index:index)).ToArray();
        var code=new StringBuilder($"sealed class NativeClass{type}:JsNumericClassInstance{markers} {{\n");
        foreach(var field in fields)code.AppendLine($"{(Kind(field.Field.type) switch {TypeKind.Number=>"double",TypeKind.Boolean=>"bool",TypeKind.String=>"string",_=>"object"})} field{field.Index};");
        code.AppendLine("protected override int NumericFieldIndex(string key)=>key switch {"+
            string.Concat(fields.Select(field=>$"{Literal(Text(field.Field.name))}=>{field.Index},"))+"_=>-1};");
        code.AppendLine("protected override double ReadNumericField(int index)=>index switch {"+
            string.Concat(fields.Where(field=>Kind(field.Field.type)==TypeKind.Number).Select(field=>$"{field.Index}=>field{field.Index},"))+"_=>0d};");
        code.AppendLine("protected override void WriteNumericField(int index,double value){switch(index){"+
            string.Concat(fields.Where(field=>Kind(field.Field.type)==TypeKind.Number).Select(field=>$"case {field.Index}:field{field.Index}=value;return;"))+"}}");
        var references=fields.Where(field=>Kind(field.Field.type)!=TypeKind.Number).ToArray();
        if(references.Length!=0) {
            code.AppendLine("protected override bool IsReferenceField(int index)=>index switch {"+string.Concat(references.Select(field=>$"{field.Index}=>true,"))+"_=>false};");
            code.AppendLine("protected override object ReadReferenceField(int index)=>index switch {"+
                string.Concat(references.Select(field=>$"{field.Index}=>{(Kind(field.Field.type)==TypeKind.Boolean?$"Js.BoxBoolean(field{field.Index})":$"field{field.Index}")},"))+"_=>null};");
            code.AppendLine("protected override bool TryWriteReferenceField(int index,object value){switch(index){");
            foreach(var field in references) {
                int index=field.Index;TypeKind kind=Kind(field.Field.type);
                code.AppendLine($"case {index}: {{");
                if(kind==TypeKind.Boolean)code.AppendLine($"if(value is bool boolean){{field{index}=boolean;return true;}}if(Js.IsUndefined(value)){{field{index}=false;return true;}}return false;");
                else if(kind==TypeKind.String)code.AppendLine($"if(value is string or null){{field{index}=(string)value;return true;}}if(Js.IsUndefined(value)){{field{index}=null;return true;}}return false;");
                else code.AppendLine($"field{index}=Js.IsUndefined(value)?null:value;return true;");
                code.AppendLine("}");
            }
            code.AppendLine("default:return false;}}");
        }
        code.AppendLine("protected override void CopyNumericFields(){");
        foreach(var field in fields)code.AppendLine($"CopyNumericField({field.Index},{Literal(Text(field.Field.name))});");
        foreach(var field in references)code.AppendLine($"field{field.Index}={(Kind(field.Field.type)==TypeKind.Boolean?"false":"null")};");
        code.AppendLine("}");
        code.Append(NativeFieldHelpers(type));
        code.Append(KnownAllocation(type));
        return code.AppendLine("}").ToString();
    }
}
