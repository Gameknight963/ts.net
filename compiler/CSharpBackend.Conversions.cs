using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    readonly SortedSet<int> shapeChecks=[];
    readonly SortedSet<int> constructedShapes=[];
    readonly SortedSet<int> constructedClasses=[];
    string ConvertCode(string code,int source,int target)
    {
        if(source==target||fits(source,target,c)||Kind(source)==Kind(target)&&Kind(target)!=TypeKind.Shape)return code;
        return ConvertObject(BoxCode(code,source),target);
    }
    string RestoreStorage(string code,int type)=>Kind(type) is TypeKind.Number or TypeKind.Boolean?ConvertObject(code,type):code;
    string FromBoxedKnown(string code,int source,int target)=>ConvertCode(RestoreStorage(code,source),source,target);
    string ShapeConversion(string code,int type)
    {
        // Empty structural types impose no required properties, including on
        // primitive values. Checks never read a field or replace its object.
        if(get_type(type,c).fields==0)return code;
        shapeChecks.Add(type);return $"CheckShape{type}({code})";
    }
    string ShapeChecks()
    {
        var code=new StringBuilder();
        foreach(int type in shapeChecks) {
            code.AppendLine($"interface CheckedShape{type} {{}}");
            var checks=new List<string>();
            for(int field=get_type(type,c).fields;field!=0;field=get_field(field,c).next)
                if(!get_field(field,c).optional)checks.Add($"Js.HasStructuralProperty(value,{Literal(Text(get_field(field,c).name))})");
            string test=checks.Count==0?"true":string.Join("&&",checks);
            if(get_type(type,c).name!=0)test="value is TsObject||"+test;
            test=$"value is CheckedShape{type}||Js.ProxyMatchesType<CheckedShape{type}>(value)||"+test;
            code.AppendLine($"static object CheckShape{type}(object value) {{if({test})return value;throw new InvalidCastException(\"checked conversion failed\");}}");
        }
        foreach(int source in constructedShapes) {
            string markers=string.Concat(shapeChecks.Where(target=>source==target||fits(source,target,c)).Select(target=>$",CheckedShape{target}"));
            code.AppendLine($"sealed class ConstructedShape{source}:JsDynamicObject,IStoredDynamicObject{markers} {{}}");
        }
        foreach(int source in constructedClasses) {
            string markers=string.Concat(shapeChecks.Where(target=>source==target||fits(source,target,c)).Select(target=>$",CheckedShape{target}"));
            if(ClassFieldPlan.For(c).Eligible.Contains(source))code.AppendLine(NativeClass(source,markers));
            else code.AppendLine($"sealed class ConstructedClass{source}:JsClassInstance,IStoredClassInstance{markers} {{}}");
        }
        return code.ToString();
    }
    string NewConstructedObject(int source)
    {
        if(Kind(source)!=TypeKind.Shape||get_type(source,c).fields==0)return "new JsDynamicObject()";
        // These interfaces retain the checked construction type, not a proof
        // that mutable properties still exist or have their original values.
        constructedShapes.Add(source);return $"new ConstructedShape{source}()";
    }
    string NewConstructedClass(int source)
    {
        if(Kind(source)!=TypeKind.Shape||get_type(source,c).fields==0)return "new JsClassInstance()";
        constructedClasses.Add(source);
        return ClassFieldPlan.For(c).Eligible.Contains(source)?$"new NativeClass{source}()":$"new ConstructedClass{source}()";
    }
}
