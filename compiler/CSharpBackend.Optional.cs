using System.Text;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string ReferenceExpression(int id)
    {
        while(Node(id).kind==NodeKind.Assert)id=Node(id).left;
        Node n=Node(id);
        if(n.kind==NodeKind.OptionalChain)return OptionalReference(id);
        if(n.kind is not (NodeKind.Property or NodeKind.Index))return $"new ChainReference({Box(id)},Js.GetUndefined())";
        string receiver="referenceReceiver"+id;
        string value=n.kind==NodeKind.Index?$"Js.IndexGet({receiver},{Box(n.right)})":
            n.fourth!=0?$"Js.PrivateGet({receiver},{Box(n.fourth)})":$"Js.Get({receiver},{Literal(Text(n.name))})";
        value=BoxCode(ConvertObject(value,n.type),n.type);
        return $"((Func<ChainReference>)(()=>{{object {receiver}={Box(n.left)};return new ChainReference({value},{receiver});}}))()";
    }
    string OptionalReference(int id)
    {
        Node root=Node(id);var steps=Chain(root.children).ToArray();
        if(root.constant&&(steps.Length==0||Node(steps[^1]).kind is not (NodeKind.ChainProperty or NodeKind.ChainIndex)))return FailExpression(id);
        string value="chainValue"+id,receiver="chainReceiver"+id,incoming="chainIncoming"+id;
        var code=new StringBuilder($"((Func<ChainReference>)(()=>{{ChainReference {incoming}={ReferenceExpression(root.left)};object {value}={incoming}.Value,{receiver}={incoming}.Receiver;\n");
        foreach(int child in steps) {
            Node step=Node(child);
            if(step.constant)code.AppendLine($"if(Js.IsNullish({value}))return new ChainReference({(root.constant?"Js.BoxBoolean(true)":"Js.GetUndefined()")},Js.GetUndefined());");
            if(step.kind is NodeKind.ChainProperty or NodeKind.ChainIndex) {
                code.AppendLine($"{receiver}={value};");
                string key=step.kind==NodeKind.ChainIndex?Box(step.right):Literal(Text(step.name));
                if(child==steps[^1]&&root.constant)code.AppendLine($"{value}=Js.BoxBoolean(Js.DeleteProperty({receiver},{key}));");
                else if(step.kind==NodeKind.ChainIndex)code.AppendLine($"{value}=Js.IndexGet({receiver},{key});");
                else code.AppendLine($"{value}="+(step.left==0?$"Js.Get({receiver},{key})":$"Js.PrivateGet({receiver},{Box(step.left)})")+";");
            } else if(step.kind==NodeKind.ChainCall)code.AppendLine($"{value}=Js.CallMethod({value},{receiver},{ArgumentVector(step.children)});{receiver}=Js.GetUndefined();");
            else return FailExpression(child);
        }
        return code.Append($"return new ChainReference({value},{receiver});}}))()").ToString();
    }
    const string OptionalHelpers="""
readonly struct ChainReference(object value,object receiver) {public readonly object Value=value,Receiver=receiver;}
static object CallReference(ChainReference reference,object[] arguments)=>Js.CallMethod(reference.Value,reference.Receiver,arguments);
""";
}
