using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;

// Both backends use the same ordered slots and runtime materialization rules.
internal sealed class ClassFieldPlan
{
    internal readonly HashSet<int> Eligible=[];
    internal readonly Dictionary<int,List<int>> Members=[];
    readonly Dictionary<int, int[]> deferredInitializers = [];
    List<int> writtenNames;
    bool unknownWrite;
    internal static ClassFieldPlan For(Compiler c)=>c.ClassFields??=Create(c);
    internal List<int> LiteralInitializers(int symbol,int type,Compiler c)
    {
        if(!Eligible.Contains(type))return null;
        Node function=get_node(get_symbol(symbol,c).function,c);
        if(function.fourth==0||function.children!=function.fourth||function.left==0)return null;
        Node receiver=get_node(function.fourth,c),body=get_node(function.left,c);
        if(receiver.next!=0||body.kind!=NodeKind.Block)return null;
        var members=Members[type];var values=new List<int>();
        for(int statement=body.children;statement!=0;statement=get_node(statement,c).next) {
            Node field=get_node(statement,c);
            if(values.Count>=members.Count||field.kind!=NodeKind.ClassField||field.name==0||field.left==0||field.right==0||field.third!=0||field.fourth!=0||
                get_node(field.left,c).kind!=NodeKind.Name||get_node(field.left,c).symbol!=receiver.symbol)return null;
            Field member=get_field(members[values.Count],c);TypeKind kind=get_type(member.type,c).kind;
            if(!same(field.name,member.name,c)||kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean))return null;
            Node value=get_node(field.right,c);
            bool empty=value.kind==NodeKind.Undefined&&!value.constant&&value.left==0&&value.right==0&&value.third==0&&value.fourth==0&&value.children==0;
            if(!empty&&!scalar_class_literal(field.right,kind,c))return null;
            values.Add(field.right);
        }
        return values.Count==members.Count?values:null;
    }

    internal int[] DeferredInitializers(int type, Compiler c, Vector<int> parents)
    {
        if (deferredInitializers.TryGetValue(type, out var result)) return result;
        if (writtenNames == null) PlanWrites(c, parents);
        var members = Members[type];
        result = new int[members.Count];
        deferredInitializers.Add(type, result);
        if (unknownWrite) return result;
        for (int id = 1; id <= c.node_store.count(); id++) {
            var klass = get_node(id, c);
            if (klass.kind != NodeKind.ClassValue || klass.fourth == 0 || get_node(klass.fourth, c).type != type) continue;
            int initializer = scalar_field_function(klass.left, c);
            if (initializer == 0) break;
            var values = LiteralInitializers(get_node(initializer, c).symbol, type, c);
            if (values == null) break;
            for (int slot = 0; slot < members.Count; slot++) {
                var field = get_field(members[slot], c);
                var kind = get_type(field.type, c).kind;
                var value = get_node(values[slot], c);
                if ((kind == TypeKind.String && value.kind == NodeKind.String ||
                     kind == TypeKind.Boolean && value.kind == NodeKind.Boolean) &&
                    !writtenNames.Any(name => same(name, field.name, c)))
                    result[slot] = values[slot];
            }
            break;
        }
        return result;
    }

    void PlanWrites(Compiler c, Vector<int> parents)
    {
        writtenNames = [];
        var initializers = new HashSet<int>();
        for (int id = 1; id <= c.node_store.count(); id++) {
            var klass = get_node(id, c);
            if (klass.kind != NodeKind.ClassValue || klass.left == 0) continue;
            int initializer = scalar_field_function(klass.left, c);
            if (initializer != 0) initializers.Add(initializer);
        }
        for (int id = 1; id <= c.node_store.count(); id++) {
            var node = get_node(id, c);
            if (node.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForIn or NodeKind.ForOf) Target(node.left);
            else if (node.kind == NodeKind.ClassField && !initializers.Contains(scalar_owner(id, parents, c))) {
                if (node.name != 0) writtenNames.Add(node.name);
                else unknownWrite = true;
            }
        }

        void Target(int entry)
        {
            if (entry == 0) return;
            var target = get_node(entry, c);
            if (target.kind is NodeKind.Name or NodeKind.Variable) return;
            if (target.kind == NodeKind.Block && target.children != 0 &&
                get_node(target.children, c) is { kind: NodeKind.Variable, next: 0 }) return;
            if (target.kind == NodeKind.Assert) { Target(target.left); return; }
            if (target.kind == NodeKind.Property && target.name != 0) { writtenNames.Add(target.name); return; }
            if (target.kind == NodeKind.Index && target.right != 0 && get_node(target.right, c).kind == NodeKind.String) {
                writtenNames.Add(get_token(get_node(target.right, c).token, c).text);
                return;
            }
            unknownWrite = true;
        }
    }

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
