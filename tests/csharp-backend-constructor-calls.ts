export {};
let events='';
function argument(value:number){events+='A';return value;}
class Effects {
    field=(events+='F',1);
    constructor(public value:number){events+='C';if(value<0)throw 'constructor';}
    read(){return this.field+this.value;}
}
const first=new Effects(argument(2));console.log('order',events,first.read());events='';
try{new Effects(argument(-1));}catch(error){console.log('ctor throw',events,error);}events='';
function throwingField():number{events+='F';throw 'field';}
class FieldThrow {field=throwingField();constructor(value:number){events+='C';}}
try{new FieldThrow(argument(3));}catch(error){console.log('field throw',events,error);}events='';
class Empty {value=4;}
console.log('no ctor',new Empty().value);
class Replacement {value=0;constructor(){events+='R';return {value:5};}}
console.log('replacement',new Replacement().value,events);events='';
class FunctionReplacement {value=0;constructor(){return (()=>6) as any;}}
const fn:any=new FunctionReplacement();console.log('function replacement',typeof fn,fn());
function prototypeArgument(){Object.setPrototypeOf(Effects.prototype,{tag:'changed'});return argument(7);}
const later=new Effects(prototypeArgument());console.log('prototype',(later as any).tag,later.read(),events);events='';
function make(seed:number){return class Captured {value=seed;constructor(n:number){this.value+=n;}};}
const Captured=make(8);console.log('capture fallback',new Captured(2).value);
class Optional {constructor(public value=9){}}
class Rest {value:number;constructor(...values:number[]){this.value=values.length;}}
class Observing {value:number;constructor(value:number){this.value=value+arguments.length;}}
console.log('parameter fallbacks',new Optional().value,new Rest(1,2,3).value,new Observing(4).value);
const DynamicEffects:any=Effects;console.log('extra',new DynamicEffects(10,argument(11)).value,events);events='';
const spread:[number]=[12];console.log('spread',new Effects(...spread).value);
let calls=0;
const ProxyEffects=new Proxy(Effects,{construct(target,args,newTarget){calls++;return Reflect.construct(target,args,newTarget);}});
console.log('proxy',new ProxyEffects(13).value,calls);
function parameterTarget(Type:new(value:number)=>Effects){return new Type(14);}
console.log('parameter target',parameterTarget(Effects).value);
class Target {value:any;constructor(){this.value=new.target;}}
class DerivedTarget extends Target {}
console.log('new target',new Target().value===Target,new DerivedTarget().value===DerivedTarget);
class LocalCells {
    callback:()=>number;
    constructor(value:number){let local=value;this.callback=()=>++local;}
}
const a=new LocalCells(1),b=new LocalCells(10);console.log('body cells',a.callback(),b.callback(),a.callback());
let pending:any={};
class Mutation {
    field=(Reflect.deleteProperty(pending,'required'),pending.required=16,1);
    constructor(public value:{required:number}){}
}
console.log('field mutation',new Mutation(pending).value.required);

function copyUnknownTypedArray(values: Record<string, unknown>, key: string): Uint8Array {
    // @ts-ignore Exercise an unchecked lookup on an unknown receiver.
    return new (values[key].constructor as typeof Uint8Array)(values[key] as Uint8Array);
}
console.log('unknown constructor', copyUnknownTypedArray({data: new Uint8Array([3, 7])}, 'data')[1]);
