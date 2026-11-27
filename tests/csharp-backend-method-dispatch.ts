export {};
const events:string[]=[];
class Methods {
    base=10;
    none(){return this.base;}
    one(value?:number){return value;}
    pair(first:number,second:number){return this.base+first+second;}
    object(value:{x:number}){return this.base+value.x;}
    observing(value:number){return value+arguments.length;}
    defaults(value=3){return value+this.base;}
    rest(...values:number[]){return values.length+this.base;}
    pattern({x}:{x:number}){return this.base+x;}
}
const methods=new Methods();
console.log('calls',methods.none(),methods.one(),methods.one(undefined),methods.one(4),methods.pair(2,3),methods.object({x:7}));
const anyMethods:any=methods;
function extra(){events.push('extra');return 9;}
console.log('extras',anyMethods.none(extra()),anyMethods.one(1,extra()),anyMethods.pair(1,2,extra()),events.join(','));
console.log('missing',anyMethods.pair(),anyMethods.pair(1));
const extracted=methods.pair;
console.log('receivers',extracted.call({base:20},2,3),extracted.apply(methods,[4,5]),extracted.bind({base:30})(6,7));
console.log('fallbacks',methods.observing(4),methods.defaults(),methods.rest(1,2,3),methods.pattern({x:8}));
const makers:(()=>number)[]=[];
for(let i=0;i<3;i++){
    class Captured {value=4;read(){return this.value+i;}}
    const value=new Captured();makers.push(()=>value.read());
}
console.log('captures',makers.map(make=>make()).join(','));
class Constructed {
    field=(events.push('field'),2);
    constructor(public value:number){events.push('ctor '+value);}
}
function argument(){events.push('arg');return 5;}
events.length=0;const value=new Constructed(argument());
console.log('construction',events.join(','),value.field,value.value);
class Two {constructor(public first:number,public second:number){}}
const two=new Two(6,7);console.log('two',two.first,two.second);
class ObjectArgument {constructor(public item:{x:number}){}}
console.log('object constructor',new ObjectArgument({x:8}).item.x);
class Replacement {value=0;constructor(){return {value:42};}}
console.log('replacement',new Replacement().value);
class Target {target:any;constructor(){this.target=new.target;}}
class ChildTarget extends Target {}
console.log('target',new Target().target===Target,new ChildTarget().target===ChildTarget);
let proxyCalls=0;
const ProxyConstructor=new Proxy(Constructed,{construct(target,args,newTarget){proxyCalls++;return Reflect.construct(target,args,newTarget);}});
const proxied=new ProxyConstructor(11);console.log('proxy',proxied.value,proxyCalls);
class MoreArguments {constructor(public first:number,...rest:number[]){this.first+=rest.length;}}
console.log('rest constructor',new MoreArguments(2,3,4).first);
const objectHome={base:1,read(){return this.base;}};
const objectSuper={__proto__:objectHome,base:9,read(){return super.read()+1;}};
console.log('home',objectSuper.read());
console.log('metadata',methods.pair.name,methods.pair.length,methods.pair.toString().startsWith('pair('));
console.log('builtins',new Array(3).length,new Float64Array(4).length,new Date(0).getTime(),new Map([[1,2]]).get(1));
