using System.Globalization;
using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

// An experimental source backend over the same checked frontend nodes. There
// is no TypeScript parser here, and unsupported input is rejected explicitly.
internal sealed partial class CSharpBackend
{
    readonly Compiler c;
    readonly IlBackend proofs;
    readonly Dictionary<int, int> owners = [];
    readonly Dictionary<int, int> functions = [];
    readonly HashSet<int> parameters = [];
    readonly HashSet<int> vars = [];
    readonly HashSet<(int Node,int Scope,bool Repeated)> gathered = [];
    readonly List<string> temporaries = [];
    readonly Stack<(int Node,string Label)> breaks = [];
    readonly Stack<int> loops = [];
    int owner;
    string caught;
    CSharpBackend(Compiler compiler) {c = compiler; proofs = IlBackend.create(c); il_prove_locals(c, proofs);}
    internal static void Emit(string path, Compiler compiler)
    {
        var backend = new CSharpBackend(compiler);
        string source = backend.Generate(); // Validate completely before output.
        CSharpCompilation.Emit(path, source);
    }
    Node Node(int id) => get_node(id, c);
    TypeKind Kind(int type) => type == 0 ? TypeKind.Any : get_type(type, c).kind;
    string Text(int id) => CompilerText.Read(id,c);
    string Op(Node n) => Text(get_token(n.token,c).text);
    string Literal(string text) => CompilerText.Literal(text);
    string TypeName(int type) => Kind(type) switch {TypeKind.Number => "double?", TypeKind.Boolean => "bool?", _ => "object"};
    bool Raw(int symbol) => !Captured(symbol) && owners.GetValueOrDefault(symbol, -1) != 0 && !parameters.Contains(symbol) && !vars.Contains(symbol) &&
        proofs.raw_slots.at(symbol) is -6 or -3 or -2;
    string Storage(int symbol) => Raw(symbol) ? Kind(get_symbol(symbol,c).type) == TypeKind.Boolean ? "bool" : "double" : TypeName(get_symbol(symbol,c).type);
    string Name(int symbol)
    {
        if(Captured(symbol))return "cell"+symbol+".Value";
        if (!owners.TryGetValue(symbol, out int scope) || scope != 0 && scope != owner)
            throw new CompilationException($"C# backend could not resolve lexical binding '{Text(get_symbol(symbol,c).name)}'");
        return "v" + symbol;
    }
    string Function(int symbol)
    {
        string name = Text(get_symbol(symbol,c).name);
        string identifier=new string(name.Select(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray());
        if(identifier.Length!=0&&char.IsAsciiDigit(identifier[0]))identifier="_"+identifier;
        return identifier + "_f" + symbol;
    }
    string Temp() {string name = "t" + temporaries.Count; temporaries.Add("object " + name + " = null;"); return name;}
    void Unsupported(int id)
    {
        Node n = Node(id); var token = get_token(n.token,c);
        throw new CompilationException($"C# backend does not yet support {n.kind} at {token.line}:{token.column}");
    }
    IEnumerable<int> Chain(int first) {for (int id=first; id!=0; id=Node(id).next) yield return id;}
    void Gather(int id, int scope, bool repeated = false)
    {
        if (id == 0 || !gathered.Add((id,scope,repeated))) return;
        Node n = Node(id);
        if (n.kind is NodeKind.FunctionValue or NodeKind.Break or NodeKind.Continue) return;
        repeated |= n.kind is NodeKind.For or NodeKind.While or NodeKind.Do or NodeKind.ForOf or NodeKind.ForIn;
        if(n.kind is NodeKind.ForOf or NodeKind.ForIn) {
            int binding=n.left;if(Node(binding).kind==NodeKind.Block)binding=Node(binding).children;
            if(binding!=0 && Node(binding).symbol!=0)proofs.raw_slots.at_mut(Node(binding).symbol)=0;
        }
        if (n.kind is NodeKind.Variable or NodeKind.Binding && n.symbol!=0) {
            owners[n.symbol] = scope;if(n.fourth!=0)vars.Add(n.symbol);
            if(n.kind==NodeKind.Binding) {
                vars.Remove(n.symbol);
                if(n.name!=0&&Text(n.name)=="var")vars.Add(n.symbol);
            }
        }
        Gather(n.left,scope,repeated); Gather(n.right,scope,repeated); Gather(n.third,scope,repeated); Gather(n.fourth,scope,repeated);
        foreach (int child in Chain(n.children)) Gather(child,scope,repeated);
    }
    string Initial(int symbol) => Raw(symbol) ? "default" : Missing(get_symbol(symbol,c).type);
    string Missing(int type) => Kind(type) is TypeKind.Number or TypeKind.Boolean ? "default" : "Js.GetUndefined()";
    string DirectCall(int fn, string[] args) => Function(Node(fn).symbol)+"("+string.Join(",",freeCells[fn].Select(s=>"cell"+s).Concat(args))+")";
    string BoxCode(string code, int type) => Kind(type) switch {TypeKind.Number => $"Js.BoxNumber({code})", TypeKind.Boolean => $"Js.BoxBoolean({code})", _ => code};
    string Box(int id) => BoxCode(Expression(id),Node(id).type);
    string ConvertObject(string code,int type) => Kind(type) switch {
        TypeKind.Number => $"Js.Cast<double?>({code},\"checked conversion failed\")",
        TypeKind.Boolean => $"Js.CastBoolean({code},\"checked conversion failed\")",
        TypeKind.String => $"Js.Check<string>({code},\"checked conversion failed\")",
        TypeKind.Array => $"Js.Check<JsArray>({code},\"checked conversion failed\")",
        TypeKind.Shape => ShapeConversion(code,type), _ => code};
    string As(int id,int type)
    {
        Node value=Node(id);
        if(value.kind==NodeKind.Array&&Kind(type)==TypeKind.Array)return ArrayExpression(id,type);
        int source=value.kind==NodeKind.Object&&value.right!=0&&Kind(type)==TypeKind.Shape?Node(value.right).type:value.type;
        return ConvertCode(Expression(id),source,type);
    }
    const string Helpers = """
abstract class ControlCompletion:Exception {}
sealed class ReturnCompletion(object value):ControlCompletion {public readonly object Value=value;}
sealed class JumpCompletion(int target,bool isContinue):ControlCompletion {public readonly int Target=target;public readonly bool IsContinue=isContinue;}
static T Read<T>(bool initialized,T value) {Js.CheckInitialized(initialized);return value;}
static T Set<T>(ref T storage,ref bool initialized,T value) {Js.CheckInitialized(initialized);storage=value;return value;}
static T Sequence<T>(object ignored,T value)=>value;
static void Discard<T>(T value) {}
static double Update(ref double value,ref bool initialized,double step,bool prefix) {Js.CheckInitialized(initialized);double old=value;value+=step;return prefix?value:old;}
static double? UpdateNullable(ref double? value,ref bool initialized,double step,bool prefix) {Js.CheckInitialized(initialized);double old=Js.NumberValue(value);value=old+step;return prefix?value:old;}
static object UpdateValue(ref object value,ref bool initialized,int step,bool prefix) {Js.CheckInitialized(initialized);object old=Js.NumericValue(value);value=Js.NumericStep(old,step);return prefix?value:old;}
static object ArrayLiteral(object[] values,bool[] holes,bool numeric) {JsArray a=numeric?new NumberArray(0):new JsArray(0);for(int i=0;i<values.Length;i++){if(holes[i])Js.ArrayHole(a);else if(numeric)((NumberArray)a).AppendLiteralNumber(Js.Cast<double?>(values[i],"checked conversion failed"));else Js.ArrayAppend(a,values[i]);}return a;}
static object MemberCall(object receiver,object method,object[] args)=>Js.CallMethod(method,receiver,args);
static object ArgumentMemberCall(object receiver,object method,object value)=>Js.CallMethodArgument(method,receiver,value);
static object NumberArgumentMemberCall(object receiver,object method,double? value)=>Js.CallMethodNumberArgument(method,receiver,value);
static double? NumericMemberCall(object receiver,object method,double? value)=>Js.CallMethodNumber1(method,receiver,value);
static object SetIndex(object receiver,object key,object value) {Js.IndexSet(receiver,key,value);return value;}
static object DefineLiteral(object target,string key,object value,bool inferName,bool home,int mode) {if(home)value=Js.MarkObjectHome(value,target);if(inferName)value=Js.NamePropertyFunction(value,key);if(mode==0)((TsObject)target).DefineOwn(key,value);else Js.DefineAccessor(target,key,value,mode);return target;}
static object SpreadLiteral(object target,object source) {Js.ObjectSpread(target,source);return target;}
static object PrototypeLiteral(object target,object prototype) {Js.SetLiteralPrototype(target,prototype);return target;}
static object EnumLiteral(object target) {Js.InitializeEnum(target);return target;}
static object ModuleLiteral(object target) {Js.SealModuleNamespace(target);return target;}
static double? PushNumber(object receiver,object method,double? value)=>Js.IsArrayBuiltin(receiver,method,"push")?Js.ArrayPushNumber(receiver,value):Js.Cast<double?>(Js.CallMethodNumberArgument(method,receiver,value),"checked conversion failed");
static double? PushValue(object receiver,object method,object value)=>Js.IsArrayBuiltin(receiver,method,"push")?Js.ArrayPushOne(receiver,value):Js.Cast<double?>(Js.CallMethodArgument(method,receiver,value),"checked conversion failed");
""";
}
