using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    bool TypedMethod(int fn)
    {
        Node f=Node(fn);
        return f.fourth!=0&&!Node(f.fourth).constant&&
            il_class_receiver_arguments(f.symbol,c,proofs)>=0&&!proofs.object_home_functions.Contains(f.symbol);
    }
    string MethodObject(int fn)
    {
        string value=$"new Method{Node(fn).symbol}({CellArguments(fn)})";
        return Node(fn).third!=0?$"Js.MarkFunctionPrototype({value})":value;
    }
    string EmitMethodObject(int fn)
    {
        Node f=Node(fn);int receiver=f.fourth;
        var parameters=Chain(Node(receiver).next).ToArray();
        var code=new StringBuilder($"sealed class Method{f.symbol}:JsMethodFunction {{\n");
        foreach(int symbol in freeCells[fn])code.AppendLine($"readonly {CellType(symbol)} cell{symbol};");
        code.AppendLine($"public Method{f.symbol}({CellParameters(fn)}):base(null,null,{Literal(Text(get_symbol(f.symbol,c).name))},{parameters.Length}) {{"+
            string.Concat(freeCells[fn].Select(s=>$"this.cell{s}=cell{s};"))+"}");
        if(c.function_sources.TryGetValue(fn,out int source))code.AppendLine($"public override string GetSourceText()=>{Literal(Text(source))};");
        string Call(string[] arguments)=>DirectCall(fn,new[]{ConvertObject("receiver",Node(receiver).type)}.Concat(arguments).ToArray());
        string Result(string call,bool numeric)=>numeric?call:BoxCode(call,f.type);
        code.AppendLine($"public override object InvokeWithReceiver(object receiver,object[] arguments)=>{Result(Call(parameters.Select((p,i)=>ConvertObject($"Js.FunctionArgument(arguments,{i})",Node(p).type)).ToArray()),false)};");
        foreach(int form in new[]{0,1,2,3}) {
            // The existing eligibility proof excludes observable arguments.
            // Supplied extras have already run; omitted values remain undefined.
            string signature=form switch {0=>"object receiver",1=>"object receiver,double? first",2=>"object receiver,object first",_=>"object receiver,double? first,double? second"};
            string name=form switch {0=>"InvokeReceiver0",1=>"InvokeReceiverNumber1",2=>"InvokeReceiverArgument1",_=>"InvokeReceiverNumber2"};
            string[] arguments=parameters.Select((p,i)=> {
                int type=Node(p).type;
                if(form==0||i>0&&form!=3)return ConvertObject("Js.GetUndefined()",type);
                string value=i==0?"first":"second";
                return form==2?ConvertObject(value,type):Kind(type)==TypeKind.Number?value:ConvertObject($"Js.BoxNumber({value})",type);
            }).ToArray();
            string call=Call(arguments);
            code.AppendLine($"public override object {name}({signature})=>{Result(call,false)};");
            if(Kind(f.type)==TypeKind.Number&&form!=2) {
                string numericName=form switch {0=>"InvokeMethodNumber0",1=>"InvokeMethodNumber1",_=>"InvokeMethodNumber2"};
                code.AppendLine($"public override double? {numericName}({signature})=>{Result(call,true)};");
            }
        }
        return code.AppendLine("}").ToString();
    }
    string Construct(int id)
    {
        if(KnownConstruction(id) is string known)return known;
        Node n=Node(id);int[] args=Chain(n.children).ToArray();string call;
        if(HasSpread(n.children))call=$"Js.Construct({Box(n.left)},{ArgumentVector(n.children)})";
        else if(args.Length==0)call=$"Js.Construct0({Box(n.left)})";
        else if(args.Length==1)call=Kind(Node(args[0]).type)==TypeKind.Number?
            $"Js.ConstructNumberArgument({Box(n.left)},{Expression(args[0])})":$"Js.ConstructArgument({Box(n.left)},{Box(args[0])})";
        else if(args.Length==2&&args.All(a=>Kind(Node(a).type)==TypeKind.Number))
            call=$"Js.ConstructNumberArguments({Box(n.left)},{Expression(args[0])},{Expression(args[1])})";
        else call=$"Js.Construct({Box(n.left)},{ArgumentVector(n.children)})";
        return ConvertObject(call,n.type);
    }
}
