export {};
function create() {return {total:0, add(value:number):void {this.total+=value;}, subtract(value:number):void {this.total-=value;}};}
type Target=ReturnType<typeof create>;
function invoke(target:Target,value:number):void {target.add(value);}
function forwarded(target:Target,count:number):void {for(let i=0;i<count;i++)invoke(target,i);}
function direct(target:Target,count:number):void {for(let i=0;i<count;i++)target.add(i);}
function subtract(target:Target):void {for(let i=5;i<50;i++)target.subtract(i);}
for(const count of [-1,0,NaN,.5,1.5,31,32,32.5,100]) {const value=create();forwarded(value,count);console.log('bounds',String(count),value.total);}
forwarded(undefined as any,0);direct(null as any,-1);console.log('empty');
const ordinary=create();forwarded(ordinary,100);direct(ordinary,100);subtract(ordinary);console.log('ordinary',ordinary.total);
const rounded=create();rounded.total=9007199254740992;forwarded(rounded,100);console.log('rounded',rounded.total);
const special=create();special.total=undefined as any;forwarded(special,100);console.log('undefined',Number.isNaN(special.total));
special.total=Infinity;forwarded(special,100);console.log('infinity',special.total);
special.total=NaN;forwarded(special,100);console.log('nan',Number.isNaN(special.total));
const method=create();const original=method.add;method.add=function(value:number):void {this.total+=value*2;};forwarded(method,100);console.log('replaced method',method.total);
let gets=0;Object.defineProperty(method,'add',{get(){gets++;return original;},configurable:true});direct(method,100);console.log('method getter',method.total,gets);
const field=create();let stored=0,reads=0,writes=0;Object.defineProperty(field,'total',{get(){reads++;return stored;},set(value:number){writes++;stored=value;},configurable:true});forwarded(field,100);console.log('field accessor',stored,reads,writes);
const readonly=create();Object.defineProperty(readonly,'total',{value:12,writable:false});let readOnlyThrew=false;try{forwarded(readonly,100);}catch{readOnlyThrew=true;}console.log('readonly',readOnlyThrew,readonly.total);
const frozen=Object.freeze(create());let frozenThrew=false;try{direct(frozen,100);}catch{frozenThrew=true;}console.log('frozen',frozenThrew,frozen.total);
const sealed=Object.seal(create());forwarded(sealed,100);console.log('sealed',sealed.total);
const fixed=Object.preventExtensions(create());forwarded(fixed,100);console.log('nonextensible',fixed.total);
let traps=0;const proxyTarget=create();const proxy=new Proxy(proxyTarget,{get(target,key,receiver){traps++;return Reflect.get(target,key,receiver);}});direct(proxy,100);console.log('proxy',proxyTarget.total,traps);
const missing=create();delete (missing as any).total;Object.setPrototypeOf(missing,{total:10});forwarded(missing,100);console.log('inherited',missing.total,Object.hasOwn(missing,'total'));
const described=create();Object.defineProperty(described,'total',{value:12,writable:true});forwarded(described,100);console.log('data descriptor',described.total);
let effects=0;const effect=create();effect.add=function(value:number):void{this.total+=value;effects++;};forwarded(effect,100);console.log('effects',effect.total,effects);
const changing=create();Object.defineProperty(changing,'add',{get(){changing.add=original;return function(this:Target,value:number):void{this.total+=value*3;};},set(value){Object.defineProperty(changing,'add',{value,writable:true,configurable:true});},configurable:true});forwarded(changing,100);console.log('changing method',changing.total);
