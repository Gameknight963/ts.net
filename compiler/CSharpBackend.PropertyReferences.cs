namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string PropertyReference(int id)
    {
        Node target=Node(id);
        if(target.kind==NodeKind.Property&&target.fourth!=0)return $"new PropertyTarget({Box(target.left)},{Box(target.fourth)},false,true)";
        return target.kind==NodeKind.Property?$"new PropertyTarget({Box(target.left)},{Literal(Text(target.name))},false)":
            target.kind==NodeKind.Index?$"new PropertyTarget({Box(target.left)},{Box(target.right)},true)":FailExpression(id);
    }
    const string PropertyHelpers="""
sealed class PropertyTarget {
    readonly object receiver,key;
    readonly bool indexed,privateMember;
    public readonly object Previous;
    public PropertyTarget(object receiver,object key,bool indexed,bool privateMember=false) {
        this.receiver=receiver;this.key=key;this.indexed=indexed;this.privateMember=privateMember;
        Previous=privateMember?Js.PrivateGet(receiver,key):indexed?Js.IndexGet(receiver,key):Js.Get(receiver,(string)key);
    }
    public object Store(object value) {if(privateMember)Js.PrivateSet(receiver,key,value);else if(indexed)Js.IndexSet(receiver,key,value);else Js.Set(receiver,(string)key,value);return value;}
}
static object CompoundProperty(PropertyTarget target,object right,string operation)=>target.Store(operation=="+="?Js.Add(target.Previous,right):Js.NumericBinary(target.Previous,right,operation));
static object UpdateProperty(PropertyTarget target,int step,bool prefix) {object previous=Js.NumericValue(target.Previous);object next=Js.NumericStep(previous,step);target.Store(next);return prefix?next:previous;}
""";
}
