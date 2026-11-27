using System.Globalization;
using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string ArrayExpression(int id,int target) {
        Node n=Node(id);
        int element=get_type(target,c).element;
        if(HasSpread(n.children)) {
            string array=Kind(element)==TypeKind.Number?"new NumberArray(0)":"new JsArray(0)";
            foreach(int child in Chain(n.children)) {
                Node item=Node(child);
                array=item.kind==NodeKind.Spread?$"SpreadArrayLiteral({array},{Box(item.left)})":
                    item.kind==NodeKind.Undefined&&item.constant?$"HoleArrayLiteral({array})":
                    $"AppendArrayLiteral({array},{BoxCode(As(child,element),element)})";
            }
            return array;
        }
        return $"ArrayLiteral(new object[] {{{string.Join(",",Chain(n.children).Select(x=>BoxCode(As(x,element),element)))}}}, new bool[] {{{string.Join(",",Chain(n.children).Select(x=>Node(x).kind==NodeKind.Undefined&&Node(x).constant?"true":"false"))}}}, {(Kind(element)==TypeKind.Number?"true":"false")})";
    }
    string Number(int id) {
        Node n=Node(id);
        if(n.kind==NodeKind.Number) {if(Kind(n.type)!=TypeKind.Number)return FailExpression(id);double value=number(get_token(n.token,c).text,c);return double.IsNaN(value)?"double.NaN":double.IsPositiveInfinity(value)?"double.PositiveInfinity":double.IsNegativeInfinity(value)?"double.NegativeInfinity":value.ToString("R",CultureInfo.InvariantCulture)+"d";}
        if(n.kind==NodeKind.Name && n.symbol!=0 && Raw(n.symbol) && Kind(n.type)==TypeKind.Number) return $"Read({Flag(n.symbol)},{Name(n.symbol)})";
        return Kind(n.type)==TypeKind.Number?$"Js.NumberValue({Expression(id)})":$"Js.Number({Box(id)})";
    }
    string AsNumber(int id) => Kind(Node(id).type)==TypeKind.Number ? Expression(id) : ConvertObject(Box(id),FindType(TypeKind.Number));
    int FindType(TypeKind kind) {for(int i=1;i<=c.type_store.count();i++)if(Kind(i)==kind)return i;throw new CompilationException("Missing primitive type");}
    string Condition(int id) => Kind(Node(id).type) switch {
        TypeKind.Boolean => $"Js.BooleanValue({Expression(id)})",
        TypeKind.Number => $"Js.NumberTruthy({Expression(id)})", _ => $"Js.Truthy({Box(id)})"};
    string Expression(int id)
    {
        Node n=Node(id);
        switch(n.kind) {
            case NodeKind.AsyncAwait:case NodeKind.AsyncResume:case NodeKind.AsyncTry:case NodeKind.AsyncTryEnd:
            case NodeKind.AsyncIteratorTry:case NodeKind.CloseAsyncIteration:case NodeKind.CloseDestructuring:
            case NodeKind.ForAwaitNext:case NodeKind.ForAwaitClose:case NodeKind.RequireIteratorResult:
            case NodeKind.ForAwaitAccept:case NodeKind.ForAwaitNeedsClose:case NodeKind.AsyncIterationStart:
            case NodeKind.AsyncIterationNext:case NodeKind.AsyncIterationValue:case NodeKind.DestructuringState:
            case NodeKind.DestructuringRead:case NodeKind.DestructuringRest:case NodeKind.AsyncPropertyKey:
            case NodeKind.SavedCall:return AsyncExpression(id);
            case NodeKind.Object: return ObjectExpression(id);
            case NodeKind.OptionalChain:return ConvertObject($"({OptionalReference(id)}).Value",n.type);
            case NodeKind.ClassValue:return ClassExpression(id);
            case NodeKind.SuperBase:return $"Js.SuperBase({Box(n.left)},{Box(n.right)},{(n.constant?"true":"false")})";
            case NodeKind.SuperCall:return SuperCallExpression(id);
            case NodeKind.HasProperty:
                if(n.constant)return $"((bool?)Js.PrivateHas({Box(n.left)},{Box(n.right)}))";
                return $"((bool?)Js.In({Box(n.left)},{Box(n.right)}))";
            case NodeKind.Number:
                if(Kind(n.type)!=TypeKind.Number)return FailExpression(id);
                return "((double?)("+Number(id)+"))";
            case NodeKind.String: return Literal(Op(n));
            case NodeKind.Boolean: return "((bool?)"+Op(n)+")";
            case NodeKind.Null: return "((object)null)";
            case NodeKind.Undefined: {
                string missing=Kind(n.type)==TypeKind.Number?"((double?)null)":Kind(n.type)==TypeKind.Boolean?"((bool?)null)":"Js.GetUndefined()";
                return n.left==0?missing:$"Sequence({Box(n.left)},{missing})";
            }
            case NodeKind.Name:
                if(n.symbol==0) return $"Js.BuiltinNamespace({Literal(Text(n.name))})";
                if(functions.TryGetValue(n.symbol,out int function))return freeCells[function].Count==0?"fn"+n.symbol:FunctionObject(function);
                string name=Name(n.symbol);
                name=$"Read({Flag(n.symbol)},{name})";
                if(Raw(n.symbol))name="(("+TypeName(n.type)+")"+name+")";
                return ConvertCode(name,get_symbol(n.symbol,c).type,n.type);
            case NodeKind.BuiltinNamespace: return $"Js.BuiltinNamespace({Literal(Op(n))})";
            case NodeKind.ObjectKeysFunction: return "Js.Get(Js.BuiltinNamespace(\"Object\"),\"keys\")";
            case NodeKind.ObjectValuesFunction: return "Js.Get(Js.BuiltinNamespace(\"Object\"),\"values\")";
            case NodeKind.ObjectEntriesFunction: return "Js.Get(Js.BuiltinNamespace(\"Object\"),\"entries\")";
            case NodeKind.TypeOf: return $"Js.TypeOf({Box(n.left)})";
            case NodeKind.BuiltinError: return $"Js.GetErrorConstructor({Literal(Op(n))})";
            case NodeKind.Construct:
                return Construct(id);
            case NodeKind.ResolveThis:return $"Js.{(n.constant?"NewTarget":"ResolveThis")}({Box(n.left)})";
            case NodeKind.Arguments:return $"Js.Arguments({Box(n.left)})";
            case NodeKind.CatchValue:
                if(caught==null)return FailExpression(id);
                return $"Js.CaughtValue({caught})";
            case NodeKind.Assert:
                return As(n.left,n.type);
            case NodeKind.Binary: return Binary(id);
            case NodeKind.Unary:
                if(Op(n)=="delete")return DeleteExpression(id);
                if(Op(n)=="-" && Kind(Node(n.left).type)!=TypeKind.Number)return ConvertObject($"Js.NumericNegate({Box(n.left)})",n.type);
                if(Op(n)=="~" && Kind(Node(n.left).type)!=TypeKind.Number)return ConvertObject($"Js.NumericBitNot({Box(n.left)})",n.type);
                return Op(n) switch {"-"=>$"((double?)(-{Number(n.left)}))", "+"=>$"((double?){Number(n.left)})", "!"=>$"((bool?)(!{Condition(n.left)}))", "~"=>$"((double?)(~Js.ToInt32({Number(n.left)})))", _=>FailExpression(id)};
            case NodeKind.Conditional: return $"({Condition(n.left)} ? {As(n.right,n.type)} : {As(n.third,n.type)})";
            case NodeKind.Nullish: {
                string temp=Temp(); return $"(Js.IsNullish({temp}={Box(n.left)}) ? {As(n.right,n.type)} : {FromBoxedKnown(temp,Node(n.left).type,n.type)})";
            }
            case NodeKind.Sequence: return $"Sequence({Box(n.left)},{Expression(n.right)})";
            case NodeKind.Array: return ArrayExpression(id,n.type);
            case NodeKind.Index:
                if(Kind(n.type)==TypeKind.Number)return Kind(Node(n.right).type)==TypeKind.Number?
                    $"Js.IndexGetNumber({Box(n.left)},{Expression(n.right)})":$"Js.IndexGetNumberValue({Box(n.left)},{Box(n.right)})";
                return ConvertObject(IndexRead(Box(n.left),n.right),n.type);
            case NodeKind.Property:
                if(n.fourth!=0)return ConvertObject($"Js.PrivateGet({Box(n.left)},{Box(n.fourth)})",n.type);
                if(Text(n.name)=="length" && Kind(Node(n.left).type)==TypeKind.Array) return $"((double?)Js.ArrayLength({Box(n.left)}))";
                if(Text(n.name)=="length" && Kind(Node(n.left).type)==TypeKind.String) return $"((double?)Js.StringLength({Expression(n.left)}))";
                if(NativeFieldRead(id) is string fieldRead)return fieldRead;
                if(Kind(n.type)==TypeKind.Number)return $"Js.GetNumber({Box(n.left)},{Literal(Text(n.name))})";
                return ConvertObject($"Js.Get({Box(n.left)},{Literal(Text(n.name))})",n.type);
            case NodeKind.Call: return Call(id);
            case NodeKind.Assign: return Assign(id);
            case NodeKind.Update: {
                Node target=Node(n.left);
                if(target.kind is NodeKind.Property or NodeKind.Index)return ConvertObject($"UpdateProperty({PropertyReference(n.left)},{(Op(n)=="++"?1:-1)},{(n.constant?"true":"false")})",n.type);
                if(target.kind!=NodeKind.Name)return FailExpression(id);
                string v=Name(target.symbol), amount=Op(n)=="++"?"1":"-1";
                if(Kind(get_symbol(target.symbol,c).type) is TypeKind.Any or TypeKind.Unknown)
                    return ConvertObject($"UpdateValue(ref {v},ref {Flag(target.symbol)},{amount},{(n.constant?"true":"false")})",n.type);
                if(Kind(get_symbol(target.symbol,c).type)!=TypeKind.Number)return FailExpression(id);
                if(Raw(target.symbol))return $"((double?)Update(ref {v},ref {Flag(target.symbol)},{amount},{(n.constant?"true":"false")}))";
                return $"UpdateNullable(ref {v},ref {Flag(target.symbol)},{amount},{(n.constant?"true":"false")})";
            }
            case NodeKind.FunctionValue: {
                int fn=get_symbol(n.symbol,c).function;
                return FunctionObject(fn);
            }
            default:
                if(n.kind>=NodeKind.NumberIsNaNFunction&&n.kind<=NodeKind.NumberIsSafeIntegerFunction)
                    return $"Js.NumberPredicateFunction({(int)n.kind-(int)NodeKind.NumberIsNaNFunction})";
                if(n.kind>=NodeKind.NumberIsNaN&&n.kind<=NodeKind.NumberIsSafeInteger) {
                    int mode=(int)n.kind-(int)NodeKind.NumberIsNaN;
                    if(HasSpread(n.children)||n.children!=0&&Node(n.children).next!=0)
                        return ConvertObject($"Js.CallFunction(Js.NumberPredicateFunction({mode}),{ArgumentVector(n.children)})",n.type);
                    int value=n.children!=0?n.children:n.left;
                    return $"((bool?)Js.NumberPredicate({(value==0?"Js.GetUndefined()":Box(value))},{mode}))";
                }
                return FailExpression(id);
        }
    }
    string FailExpression(int id) {Unsupported(id); return "";}
    string IndexRead(string receiver,int key)=>Kind(Node(key).type)==TypeKind.Number?
        $"Js.IndexGetNumberKey({receiver},{Expression(key)})":$"Js.IndexGet({receiver},{Box(key)})";
    string Binary(int id)
    {
        Node n=Node(id); string op=Op(n);
        if(op=="instanceof")return $"((bool?)Js.InstanceOf({Box(n.left)},{Box(n.right)}))";
        if(op is "&&" or "||") {
            string temp=Temp(),previous=FromBoxedKnown(temp,Node(n.left).type,n.type);
            return $"(Js.Truthy({temp}={Box(n.left)}) ? "+(op=="&&"?As(n.right,n.type):previous)+" : "+(op=="&&"?previous:As(n.right,n.type))+")";
        }
        if(op is "===" or "!==" or "==" or "!=") {
            if(Kind(Node(n.left).type)==Kind(Node(n.right).type)&&Kind(Node(n.left).type) is TypeKind.Number or TypeKind.Boolean) {
                string equal=Kind(Node(n.left).type)==TypeKind.Number?"Js.EqualNumbers":"Js.EqualBooleans";
                return $"((bool?)({(op.StartsWith('!')?"!":"")}{equal}({Expression(n.left)},{Expression(n.right)})))";
            }
            string call=op.Length==3?"Js.Equal":"Js.LooseEqual";
            return $"((bool?)({(op.StartsWith('!')?"!":"")}{call}({Box(n.left)},{Box(n.right)})))";
        }
        if(op is "<" or ">" or "<=" or ">=") {
            if(Kind(Node(n.left).type)==TypeKind.Number && Kind(Node(n.right).type)==TypeKind.Number)
                return $"((bool?)({Number(n.left)} {op} {Number(n.right)}))";
            int mode=op switch {"<"=>0,">"=>1,"<="=>2,_=>3};
            return $"((bool?)Js.Relational({Box(n.left)},{Box(n.right)},{mode}))";
        }
        if(op=="+" && (Kind(Node(n.left).type)!=TypeKind.Number || Kind(Node(n.right).type)!=TypeKind.Number))
            return ConvertObject($"Js.Add({Box(n.left)},{Box(n.right)})",n.type);
        if((Kind(Node(n.left).type)!=TypeKind.Number || Kind(Node(n.right).type)!=TypeKind.Number) && op is "-" or "*" or "/" or "%" or "**" or "&" or "|" or "^" or "<<" or ">>" or ">>>")
            return ConvertObject($"Js.NumericBinary({Box(n.left)},{Box(n.right)},{Literal(op)})",n.type);
        if(op=="**") return $"((double?)Js.Power({Number(n.left)},{Number(n.right)}))";
        if(op is "+" or "-" or "*" or "/" or "%") return $"((double?)({Number(n.left)} {op} {Number(n.right)}))";
        if(op==">>>")return $"((double?)((uint)Js.ToInt32({Number(n.left)}) >> Js.ToInt32({Number(n.right)})))";
        if(op is "&" or "|" or "^" or "<<" or ">>")return $"((double?)(Js.ToInt32({Number(n.left)}) {op} Js.ToInt32({Number(n.right)})))";
        return FailExpression(id);
    }
    string Assign(int id)
    {
        Node n=Node(id), target=Node(n.left); string op=Op(n);
        if(op is "&&=" or "||=" or "??=")return LogicalAssignment(id);
        if(op!="=") {
            if(target.kind is NodeKind.Property or NodeKind.Index) {
                if(op is not ("+=" or "-=" or "*=" or "/=" or "%=" or "**=" or "&=" or "|=" or "^=" or "<<=" or ">>=" or ">>>="))return FailExpression(id);
                return ConvertObject($"CompoundProperty({PropertyReference(n.left)},{Box(n.right)},{Literal(op)})",n.type);
            }
            if(target.kind!=NodeKind.Name || op is not ("+=" or "-=" or "*=" or "/=" or "%=" or "**=" or "&=" or "|=" or "^=" or "<<=" or ">>=" or ">>>="))return FailExpression(id);
            string value=op=="+=" && (Kind(target.type)!=TypeKind.Number || Kind(Node(n.right).type)!=TypeKind.Number)
                ? ConvertObject($"Js.Add({Box(n.left)},{Box(n.right)})",target.type)
                : Kind(target.type)!=TypeKind.Number || Kind(Node(n.right).type)!=TypeKind.Number || op is "**=" or "&=" or "|=" or "^=" or "<<=" or ">>=" or ">>>="
                ? ConvertObject($"Js.NumericBinary({Box(n.left)},{Box(n.right)},{Literal(op)})",target.type)
                : $"((double?)({Number(n.left)} {op[..^1]} {Number(n.right)}))";
            int storage=get_symbol(target.symbol,c).type;
            if(Kind(storage)!=Kind(target.type))value=ConvertObject(BoxCode(value,target.type),storage);
            return StoredResult(target.symbol,Store(target.symbol,value),n.type);
        }
        if(target.kind==NodeKind.Name) return StoredResult(target.symbol,Store(target.symbol,As(n.right,get_symbol(target.symbol,c).type)),n.type);
        if(target.kind==NodeKind.Index) return ConvertObject($"SetIndex({Box(target.left)},{Box(target.right)},{Box(n.right)})",n.type);
        if(target.kind==NodeKind.Property) {
            if(target.fourth!=0)return ConvertObject($"Js.PrivateSet({Box(target.left)},{Box(target.fourth)},{Box(n.right)})",n.type);
            if(NativeFieldWrite(n.left,n.right,n.type) is string fieldWrite)return fieldWrite;
            return ConvertObject($"Js.Set({Box(target.left)},{Literal(Text(target.name))},{Box(n.right)})",n.type);
        }
        return FailExpression(id);
    }
    string LogicalAssignment(int id)
    {
        Node n=Node(id),target=Node(n.left);string saved=Temp(),first,previous,next;
        if(target.kind==NodeKind.Name) {
            first=$"({saved}={Box(n.left)})";previous=FromBoxedKnown(saved,Node(n.left).type,n.type);
            int storage=get_symbol(target.symbol,c).type;
            next=StoredResult(target.symbol,Store(target.symbol,As(n.right,storage)),n.type);
        }else if(target.kind is NodeKind.Property or NodeKind.Index) {
            first=$"((PropertyTarget)({saved}={PropertyReference(n.left)})).Previous";
            previous=ConvertObject($"((PropertyTarget){saved}).Previous",n.type);
            next=FromBoxedKnown($"((PropertyTarget){saved}).Store({Box(n.right)})",Node(n.right).type,n.type);
        }else return FailExpression(id);
        string test=Op(n) switch {"??="=>$"Js.IsNullish({first})","||="=>$"!Js.Truthy({first})",_=>$"Js.Truthy({first})"};
        return $"({test}?{next}:{previous})";
    }
    string DeleteExpression(int id)
    {
        Node n=Node(id);int reference=n.left;
        while(Node(reference).kind==NodeKind.Assert)reference=Node(reference).left;
        Node target=Node(reference);
        if(target.kind is NodeKind.Property or NodeKind.Index) {
            if(target.fourth!=0)return FailExpression(id);
            string key=target.kind==NodeKind.Property?Literal(Text(target.name)):Box(target.right);
            return n.constant||Node(target.left).kind==NodeKind.SuperBase?$"((bool?)Js.DeleteSuperProperty({key}))":$"((bool?)Js.DeleteProperty({Box(target.left)},{key}))";
        }
        return $"Sequence({Box(n.left)},(bool?)true)";
    }
    string Store(int symbol,string value) {
        if(Raw(symbol) && Kind(get_symbol(symbol,c).type)==TypeKind.Number)value=$"Js.NumberValue({value})";
        if(Raw(symbol) && Kind(get_symbol(symbol,c).type)==TypeKind.Boolean)value=$"Js.BooleanValue({value})";
        string store=$"Set(ref {Name(symbol)},ref {Flag(symbol)},{value})";
        return Raw(symbol)?$"(({TypeName(get_symbol(symbol,c).type)}){store})":store;
    }
    string StoredResult(int symbol,string code,int resultType) {
        int storage=get_symbol(symbol,c).type;
        return ConvertCode(code,storage,resultType);
    }
    string Call(int id)
    {
        Node n=Node(id), callee=Node(n.left); var args=Chain(n.children).ToArray();
        if(callee.kind is NodeKind.OptionalChain or NodeKind.Index or NodeKind.Assert)return ConvertObject($"CallReference({ReferenceExpression(n.left)},{ArgumentVector(n.children)})",n.type);
        if(callee.kind==NodeKind.Name && functions.TryGetValue(callee.symbol,out int fn)&&Node(fn).right==0&&Node(fn).fourth==0&&!HasRest(fn)&&!HasSpread(n.children)) {
            var pars=Chain(Node(fn).children).ToArray();
            if(args.Length<=pars.Length)return ConvertCode(DirectCall(fn,pars.Select((p,i)=>i<args.Length?As(args[i],Node(p).type):ConvertObject("Js.GetUndefined()",Node(p).type)).ToArray()),Node(fn).type,n.type);
        }
        if(callee.kind==NodeKind.Property) {
            string receiver=Temp(), method=Text(callee.name);
            string first=receiver+"="+Box(callee.left), lookup=callee.fourth==0?$"Js.Get({receiver},{Literal(method)})":$"Js.PrivateGet({receiver},{Box(callee.fourth)})";
            if(HasSpread(n.children))return ConvertObject($"MemberCall({first},{lookup},{ArgumentVector(n.children)})",n.type);
            if(method=="push" && args.Length==1 && callee.fourth==0 && Kind(n.type)==TypeKind.Number && Kind(Node(callee.left).type)==TypeKind.Array)
                return Kind(get_type(Node(callee.left).type,c).element)==TypeKind.Number?
                    $"PushNumber({first},{lookup},{AsNumber(args[0])})":$"PushValue({first},{lookup},{Box(args[0])})";
            if(args.Length==1) {
                if(Kind(Node(args[0]).type)==TypeKind.Number) {
                    if(Kind(n.type)==TypeKind.Number)return $"NumericMemberCall({first},{lookup},{Expression(args[0])})";
                    return ConvertObject($"NumberArgumentMemberCall({first},{lookup},{Expression(args[0])})",n.type);
                }
                return ConvertObject($"ArgumentMemberCall({first},{lookup},{Box(args[0])})",n.type);
            }
            // Assignment to the receiver is the first argument evaluated.
            return ConvertObject($"MemberCall({first},{lookup},{ArgumentVector(n.children)})",n.type);
        }
        return ConvertObject($"Js.CallFunction({Box(n.left)},{ArgumentVector(n.children)})",n.type);
    }
}
