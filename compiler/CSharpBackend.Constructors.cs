using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    sealed record KnownConstructor(int Fields,int Constructor,int[] Parameters,int[] Literals);
    readonly Dictionary<int,KnownConstructor> knownConstructors=[];
    int ConstructorFunction(int value)
    {
        int fn=scalar_field_function(value,c);
        if(fn==0)return 0;
        Node f=Node(fn);
        if(f.symbol==0||f.left==0||f.right!=0||f.internal_continuation||freeCells[fn].Count!=0)return 0;
        if(f.fourth!=0&&(f.children!=f.fourth||Node(f.fourth).constant||Node(f.fourth).name!=0))return 0;
        foreach(int parameter in ConstructorParameters(fn)) {
            Node p=Node(parameter);
            if(p.kind!=NodeKind.Variable||p.symbol==0||p.constant||p.left!=0||p.right!=0||p.third!=0||p.fourth!=0||p.children!=0||Kind(p.type)==TypeKind.Void)return 0;
        }
        return fn;
    }
    IEnumerable<int> ConstructorParameters(int fn)=>fn==0?[]:Chain(Node(fn).fourth==0?Node(fn).children:Node(Node(fn).fourth).next);
    string KnownConstruction(int id)
    {
        Node n=Node(id);
        if(!ClassFieldPlan.For(c).Eligible.Contains(n.type)||HasSpread(n.children))return null;
        il_prepare_constructor_bindings(c,proofs);
        int definition=known_class_definition(id,proofs.constructor_definitions,proofs.constructor_declarations,proofs.constructor_parameters,c,proofs,allowMembers:true);
        if(definition==0)return null;
        Node klass=Node(definition);
        int fields=ConstructorFunction(klass.left),constructor=klass.right==0?0:ConstructorFunction(klass.right);
        if(fields==0||ConstructorParameters(fields).Any()||klass.right!=0&&constructor==0)return null;
        int[] parameters=ConstructorParameters(constructor).ToArray(),args=Chain(n.children).ToArray();
        if(parameters.Length!=args.Length)return null;
        for(int i=0;i<args.Length;i++)if(TypeName(Node(args[i]).type)!=TypeName(Node(parameters[i]).type))return null;
        var plan=new KnownConstructor(fields,constructor,parameters,ClassFieldPlan.For(c).LiteralInitializers(Node(fields).symbol,n.type,c)?.ToArray());
        if(knownConstructors.TryGetValue(n.type,out var previous)&&
            (previous.Fields!=fields||previous.Constructor!=constructor||!previous.Parameters.SequenceEqual(parameters)))return null;
        knownConstructors[n.type]=plan;constructedClasses.Add(n.type);
        string call=$"ConstructKnown{n.type}("+string.Join(",",new[]{Box(n.left)}.Concat(args.Select(Expression)))+")";
        return ConvertObject(call,n.type);
    }
    string KnownClassHelpers()
    {
        var code=new StringBuilder();
        foreach(var (type,plan) in knownConstructors.OrderBy(pair=>pair.Key)) {
            string signature=string.Join(",",new[]{"object owner"}.Concat(plan.Parameters.Select((p,i)=>$"{TypeName(Node(p).type)} argument{i}")));
            code.AppendLine($"static object ConstructKnown{type}({signature}){{var instance=NativeClass{type}.{(plan.Literals==null?"AllocateKnown":"AllocateLiterals")}(owner);");
            if(plan.Literals==null)code.AppendLine($"Discard({Call(plan.Fields,false)});");
            if(plan.Constructor!=0)code.AppendLine($"object result={Call(plan.Constructor,true)};if(result is TsObject)return result;");
            code.AppendLine("return instance;}");
            string Call(int fn,bool arguments) {
                var values=new List<string>();Node f=Node(fn);
                if(f.fourth!=0)values.Add(ConvertObject("instance",Node(f.fourth).type));
                if(arguments)values.AddRange(plan.Parameters.Select((p,i)=>Kind(Node(p).type) is TypeKind.Number or TypeKind.Boolean?
                    $"argument{i}":ConvertObject($"argument{i}",Node(p).type)));
                return BoxCode(DirectCall(fn,values.ToArray()),f.type);
            }
        }
        return code.ToString();
    }
    string KnownAllocation(int type)
    {
        if(!knownConstructors.TryGetValue(type,out var plan))return "";
        if(plan.Literals==null)return $"public static NativeClass{type} AllocateKnown(object owner){{var instance=new NativeClass{type}();instance.InitializeDirectClass(owner,0);return instance;}}\n";
        var code=new StringBuilder($"public static NativeClass{type} AllocateLiterals(object owner){{var instance=new NativeClass{type}();\n");
        ulong states=0;
        for(int i=0;i<plan.Literals.Length;i++) {
            int value=plan.Literals[i],fieldType=get_field(ClassFieldPlan.For(c).Members[type][i],c).type;
            bool undefined=Node(value).kind==NodeKind.Undefined;
            string literal=undefined?"default":Kind(fieldType) switch {
                TypeKind.Number=>Number(value),TypeKind.Boolean=>$"Js.BooleanValue({Expression(value)})",_=>Expression(value)
            };
            code.AppendLine($"instance.field{i}={literal};");
            states|=(undefined?1ul:3ul)<<(i*2);
        }
        string low=$"unchecked((int)0x{(uint)states:X8}u)",high=$"unchecked((int)0x{(uint)(states>>32):X8}u)";
        code.AppendLine(plan.Literals.Length>16?$"instance.InitializeDirectClassWide(owner,{low},{high});":$"instance.InitializeDirectClass(owner,{low});");
        return code.AppendLine("return instance;}").ToString();
    }
}
