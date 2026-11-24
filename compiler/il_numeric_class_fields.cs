namespace Tsnet.Compiler;

internal sealed partial class IlBackend { internal HashSet<int> numeric_class_initializers; internal HashSet<int> numeric_class_types; internal Dictionary<int,List<int>> numeric_class_members; }

internal static partial class CompilerFunctions
{
    static bool il_numeric_class_initializer(int entry,Compiler c,IlBackend b)
    {
        if(b.numeric_class_initializers==null)
        {
            b.numeric_class_initializers=[];
            for(int i=1;i<=c.node_store.count();i++)
            {
                var node=get_node(i,c);
                if(node.kind!=NodeKind.ClassValue || node.fourth==0 || !il_numeric_class_eligible(get_node(node.fourth,c).type,c,b)) continue;
                if(node.left!=0)
                {
                    var function=get_node(node.left,c);
                    if(function.symbol!=0) b.numeric_class_initializers.Add(get_symbol(function.symbol,c).function);
                }
            }
        }
        return b.numeric_class_initializers.Contains(scalar_owner(entry,b.node_parents,c));
    }
    static bool il_numeric_class_eligible(int type, Compiler c, IlBackend b)
    {
        if (b.numeric_class_types == null)
        {
            b.numeric_class_types = [];
            b.numeric_class_members = [];
            var seen = new HashSet<int>();
            var ambiguous = new HashSet<int>();
            for (int i = 1; i <= c.node_store.count(); i++)
            {
                var node = get_node(i, c);
                if (node.kind != NodeKind.ClassValue || node.fourth == 0) continue;
                int candidate = get_node(node.fourth, c).type;
                if (!seen.Add(candidate)) ambiguous.Add(candidate);
                if (node.third != 0) continue;
                var prototypeNames = new List<int>();
                bool supported = true;
                for (int child=node.children;child!=0;child=get_node(child,c).next)
                {
                    var method=get_node(child,c);
                    if (method.name==0 || method.symbol!=0 || method.fourth!=0 || method.right!=0) {supported=false;break;}
                    if (!method.constant) prototypeNames.Add(method.name);
                }
                if (!supported) continue;
                var shape = get_type(candidate, c);
                if (shape.name == 0 || shape.element != 0 || shape.fields == 0) continue;
                var members = new List<int>();
                bool numeric = true;
                for (int field = shape.fields; field != 0; field = get_field(field, c).next)
                {
                    var member=get_field(field,c);
                    if(prototypeNames.Any(name=>same(name,member.name,c))) continue;
                    if(get_type(member.type,c).kind==TypeKind.Void || members.Count==32) {numeric=false;break;}
                    members.Add(field);
                }
                if (numeric && members.Count!=0) {b.numeric_class_types.Add(candidate);b.numeric_class_members[candidate]=members;}
            }
            b.numeric_class_types.ExceptWith(ambiguous);
        }
        return b.numeric_class_types.Contains(type);
    }
    static void il_numeric_class_fields(int type,int klass,Compiler c,IlBackend b)
    {
        var fields=new List<(int Name,int Token,bool Numeric,bool Boolean,bool String,int DefaultValue)>();
        foreach(int member in b.numeric_class_members[type])
        {
            TypeKind kind=get_type(get_field(member,c).type,c).kind;
            bool numeric=kind==TypeKind.Number, boolean=kind==TypeKind.Boolean, text=kind==TypeKind.String;
            // Guarded loops in this assembly can load these slots directly.
            int literal=il_class_field_default(type,fields.Count,c,b);
            int token=literal==0 ? b.plan.field(klass,3,numeric ? -3 : boolean ? -2 : text ? -4 : -5,"field_"+fields.Count) : 0;
            fields.Add((get_field(member,c).name,token,numeric,boolean,text,literal));
        }
        b.class_field_storage[type] = fields.Select(field => new ClassFieldStorage(field.Token,field.DefaultValue)).ToList();
        b.begin(b.plan.method1(5,klass,0xc4,-6,-4,"NumericFieldIndex"));
        for(int i=0;i<fields.Count;i++)
        {
            int next=b.label();b.emit(0xfe09,1);il_text(fields[i].Name,c,b);
            b.call(RuntimeMember.StringEqual);b.emit(0x39,next);b.emit(0x20,i);b.op(0x2a);b.mark(next);
        }
        b.emit(0x20,-1);b.op(0x2a);
        b.begin(b.plan.method1(5,klass,0xc4,-3,-6,"ReadNumericField"));
        for(int i=0;i<fields.Count;i++)
        {
            if(!fields[i].Numeric) continue;
            int next=b.label();b.emit(0xfe09,1);b.emit(0x20,i);b.op(0xfe01);b.emit(0x39,next);
            b.emit(0xfe09,0);b.emit(0x7b,fields[i].Token);b.op(0x2a);b.mark(next);
        }
        b.plan.number(b.method,0);b.op(0x2a);
        b.begin(b.plan.method2(5,klass,0xc4,-1,-6,-3,"WriteNumericField"));
        for(int i=0;i<fields.Count;i++)
        {
            if(!fields[i].Numeric) continue;
            int next=b.label();b.emit(0xfe09,1);b.emit(0x20,i);b.op(0xfe01);b.emit(0x39,next);
            b.emit(0xfe09,0);b.emit(0xfe09,2);b.emit(0x7d,fields[i].Token);b.op(0x2a);b.mark(next);
        }
        b.op(0x2a);
        if(fields.Any(field=>!field.Numeric))
        {
            b.begin(b.plan.method1(5,klass,0xc4,-2,-6,"IsReferenceField"));
            for(int i=0;i<fields.Count;i++) if(!fields[i].Numeric) {
                int next=b.label();b.emit(0xfe09,1);b.emit(0x20,i);b.op(0xfe01);b.emit(0x39,next);
                b.emit(0x20,1);b.op(0x2a);b.mark(next);
            }
            b.emit(0x20,0);b.op(0x2a);
            b.begin(b.plan.method1(5,klass,0xc4,-5,-6,"ReadReferenceField"));
            for(int i=0;i<fields.Count;i++) if(!fields[i].Numeric) {
                int next=b.label();b.emit(0xfe09,1);b.emit(0x20,i);b.op(0xfe01);b.emit(0x39,next);
                b.emit(0xfe09,0);il_load_class_field(type,i,c,b);
                if(fields[i].Boolean) {b.call(RuntimeMember.WrapBoolean);b.call(RuntimeMember.BoxBoolean);}
                b.op(0x2a);b.mark(next);
            }
            b.op(0x14);b.op(0x2a);
            b.begin(b.plan.method2(5,klass,0xc4,-2,-6,-5,"TryWriteReferenceField"));
            for(int i=0;i<fields.Count;i++) if(!fields[i].Numeric) {
                int next=b.label();b.emit(0xfe09,1);b.emit(0x20,i);b.op(0xfe01);b.emit(0x39,next);
                if(fields[i].DefaultValue!=0) {
                    int defined=b.label();
                    b.emit(0xfe09,2);b.call(RuntimeMember.IsUndefined);b.emit(0x39,defined);
                    b.emit(0x20,1);b.op(0x2a);b.mark(defined);
                    if(fields[i].Boolean) {
                        int rejected=b.label();
                        b.emit(0xfe09,2);b.emit(0x75,b.RuntimeToken(RuntimeMember.BooleanType));b.emit(0x39,rejected);
                        b.emit(0xfe09,2);b.emit(0xa5,b.RuntimeToken(RuntimeMember.BooleanType));
                        il_class_default_literal(fields[i].DefaultValue,c,b);b.op(0xfe01);b.op(0x2a);
                        b.mark(rejected);b.emit(0x20,0);b.op(0x2a);
                    } else {
                        b.emit(0xfe09,2);b.emit(0x75,b.RuntimeToken(RuntimeMember.StringType));
                        il_class_default_literal(fields[i].DefaultValue,c,b);
                        b.call(RuntimeMember.StringEqual);b.op(0x2a);
                    }
                }
                else if(fields[i].Boolean) {
                    // Undefined uses the existing field-state bits; incompatible
                    // values must move to the ordinary property store.
                    int defined=b.label(), rejected=b.label();
                    b.emit(0xfe09,2);b.call(RuntimeMember.IsUndefined);b.emit(0x39,defined);
                    b.emit(0xfe09,0);b.emit(0x20,0);b.emit(0x7d,fields[i].Token);b.emit(0x20,1);b.op(0x2a);
                    b.mark(defined);b.emit(0xfe09,2);b.emit(0x75,b.RuntimeToken(RuntimeMember.BooleanType));b.emit(0x39,rejected);
                    b.emit(0xfe09,0);b.emit(0xfe09,2);b.emit(0xa5,b.RuntimeToken(RuntimeMember.BooleanType));b.emit(0x7d,fields[i].Token);
                    b.emit(0x20,1);b.op(0x2a);b.mark(rejected);b.emit(0x20,0);b.op(0x2a);
                }
                else if(fields[i].String) {
                    int value=b.local(-4), store=b.label(), rejected=b.label();
                    b.emit(0xfe09,2);b.emit(0x75,b.RuntimeToken(RuntimeMember.StringType));b.emit(0xfe0e,value);
                    b.emit(0xfe0c,value);b.emit(0x3a,store);
                    b.emit(0xfe09,2);b.emit(0x39,store);
                    b.emit(0xfe09,2);b.call(RuntimeMember.IsUndefined);b.emit(0x39,rejected);
                    b.mark(store);b.emit(0xfe09,0);b.emit(0xfe0c,value);b.emit(0x7d,fields[i].Token);
                    b.emit(0x20,1);b.op(0x2a);
                    b.mark(rejected);b.emit(0x20,0);b.op(0x2a);
                }
                else {
                    int store=b.label();b.emit(0xfe09,0);b.emit(0xfe09,2);b.op(0x25);
                    b.call(RuntimeMember.IsUndefined);b.emit(0x39,store);b.op(0x26);b.op(0x14);
                    b.mark(store);b.emit(0x7d,fields[i].Token);b.emit(0x20,1);b.op(0x2a);
                }
                b.mark(next);
            }
            b.emit(0x20,0);b.op(0x2a);
        }
        b.begin(b.plan.method0(5,klass,0xc4,-1,"CopyNumericFields"));
        for(int i=0;i<fields.Count;i++)
        {b.emit(0xfe09,0);b.emit(0x20,i);il_text(fields[i].Name,c,b);b.call(RuntimeMember.NumericClassCopy);}
        // Once copied, references belong to the property store. Do not keep
        // deleted or replaced values alive through stale CLR fields.
        foreach(var field in fields) if(!field.Numeric && field.DefaultValue==0) {b.emit(0xfe09,0);if(field.Boolean)b.emit(0x20,0);else b.op(0x14);b.emit(0x7d,field.Token);}
        b.op(0x2a);
    }
}
