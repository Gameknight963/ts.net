using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;

// Both backends use the same ordered slots and runtime materialization rules.
internal sealed class ClassFieldPlan
{
    internal readonly HashSet<int> Eligible=[];
    internal readonly Dictionary<int,List<int>> Members=[];
    internal static ClassFieldPlan For(Compiler c)=>c.ClassFields??=Create(c);
    static ClassFieldPlan Create(Compiler c)
    {
        var plan=new ClassFieldPlan();var seen=new HashSet<int>();var ambiguous=new HashSet<int>();
        for(int i=1;i<=c.node_store.count();i++) {
            Node node=get_node(i,c);
            if(node.kind!=NodeKind.ClassValue||node.fourth==0)continue;
            int candidate=get_node(node.fourth,c).type;
            if(!seen.Add(candidate))ambiguous.Add(candidate);
            if(node.third!=0)continue;
            var prototypeNames=new List<int>();bool supported=true;
            for(int child=node.children;child!=0;child=get_node(child,c).next) {
                Node method=get_node(child,c);
                if(method.name==0||method.symbol!=0||method.fourth!=0||method.right!=0){supported=false;break;}
                if(!method.constant)prototypeNames.Add(method.name);
            }
            if(!supported)continue;
            var shape=get_type(candidate,c);
            if(shape.name==0||shape.element!=0||shape.fields==0)continue;
            var members=new List<int>();bool valid=true;
            for(int field=shape.fields;field!=0;field=get_field(field,c).next) {
                Field member=get_field(field,c);
                if(prototypeNames.Any(name=>same(name,member.name,c)))continue;
                if(get_type(member.type,c).kind==TypeKind.Void||members.Count==32){valid=false;break;}
                members.Add(field);
            }
            if(valid&&members.Count!=0){plan.Eligible.Add(candidate);plan.Members[candidate]=members;}
        }
        plan.Eligible.ExceptWith(ambiguous);
        return plan;
    }
}
