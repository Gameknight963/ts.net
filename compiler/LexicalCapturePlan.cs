using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;

// Semantic scope decisions shared by the two code generators. No storage or
// metadata is allocated here; each writer chooses its own representation.
internal sealed class LexicalCapturePlan
{
    internal readonly Dictionary<int,int> Declarations = [];
    internal readonly Dictionary<int,int> Scopes = [];
    internal static LexicalCapturePlan Create(Compiler c,IlBackend b)
    {
        var plan=new LexicalCapturePlan();
        for(int i=1;i<=c.node_store.count();i++) {
            Node n=get_node(i,c);
            if(n.kind is not (NodeKind.Variable or NodeKind.Binding or NodeKind.AsyncBindingScope)||n.symbol==0)continue;
            int previous=plan.Declarations.GetValueOrDefault(n.symbol);
            if(previous==0||n.kind==NodeKind.AsyncBindingScope||get_node(previous,c).kind!=NodeKind.AsyncBindingScope&&!il_parameter_binding(previous,c,b))
                plan.Declarations[n.symbol]=i;
        }
        var referenced=new HashSet<int>();
        for(int i=1;i<=c.node_store.count();i++) {
            Node n=get_node(i,c);
            if(n.kind!=NodeKind.Name||!plan.Declarations.TryGetValue(n.symbol,out int declaration))continue;
            referenced.Add(n.symbol);
            if(scalar_owner(declaration,b.node_parents,c)==scalar_owner(i,b.node_parents,c)||il_module_binding(declaration,c,b))continue;
            int scope=il_binding_scope(declaration,c,b);
            if(scope!=0)plan.Scopes[n.symbol]=scope;
        }
        // Await can move initialization into a continuation even when all
        // reads stayed in the source function. The write needs the source cell
        // too; otherwise a pre-initialization read observes a CLR default value.
        for(int i=1;i<=c.node_store.count();i++) {
            Node n=get_node(i,c);
            if(n.kind is not (NodeKind.Variable or NodeKind.Binding)||!referenced.Contains(n.symbol)||!plan.Declarations.TryGetValue(n.symbol,out int declaration))continue;
            if(get_node(declaration,c).kind!=NodeKind.AsyncBindingScope||il_module_binding(declaration,c,b))continue;
            int scope=il_binding_scope(declaration,c,b);
            if(scope!=0&&scalar_owner(i,b.node_parents,c)!=scalar_owner(scope,b.node_parents,c))plan.Scopes[n.symbol]=scope;
        }
        return plan;
    }
}
internal static partial class CompilerFunctions
{
    internal static Vector<int> il_node_parents(Compiler c)
    {
        var parents=zero_ids(c.node_store.count()+1);
        for(int i=1;i<=c.node_store.count();i++) {
            Node n=get_node(i,c);
            if(n.kind is NodeKind.Break or NodeKind.Continue)continue;
            if(n.left!=0)parents.at_mut(n.left)=i;
            if(n.right!=0)parents.at_mut(n.right)=i;
            if(n.third!=0)parents.at_mut(n.third)=i;
            if(n.fourth!=0)parents.at_mut(n.fourth)=i;
            for(int child=n.children;child!=0;child=get_node(child,c).next)parents.at_mut(child)=i;
        }
        return parents;
    }
}
