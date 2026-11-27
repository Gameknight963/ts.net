export {};
let events='';const left:any={valueOf(){events+='L';return 8;}};
function right():number{events+='R';return 2;}
console.log('binary',left-right(),events);events='';let value:any=left;value-=right();console.log('compound',value,events);
for(const operation of [(x:any,y:number)=>x-y,(x:any,y:number)=>x*y,(x:any,y:number)=>x/y,(x:any,y:number)=>x%y,(x:any,y:number)=>x**y,(x:any,y:number)=>x&y]){try{console.log(operation(BigInt(8),2));}catch(error){console.log('mixed',error instanceof TypeError);}}
let n=3;n**=3;n&=15;n|=16;n^=2;n<<=1;n>>=1;n>>>=1;console.log('numeric compounds',n);
const holder:any={};let gets=0,sets=0;
Object.defineProperty(holder,'x',{configurable:true,get(){gets++;return 1;},set(v:any){sets++;}});
events='';function rhs():number{events+='R';return 4;}
console.log(holder.x||=rhs(),holder.x??=rhs(),gets,sets,events);
console.log(holder.x&&=rhs(),gets,sets,events);
let old=0;const key:any={toString(){events+='K';return 'x';}};events='';
console.log(holder[key]&&=rhs(),events,gets,sets);
Object.defineProperty(holder,'x',{configurable:true,get(){throw 'must not get';}});
// @ts-expect-error Assertions preserve the underlying reference at runtime.
console.log('asserted delete',delete (holder.x as any),Object.hasOwn(holder,'x'));
class Parent{[key:string]:any;}
// @ts-expect-error Test reference semantics beneath an assertion.
class Child extends Parent{remove(){try{return delete (super.value as any);}catch(error){return error instanceof ReferenceError;}}}
console.log('super asserted',new Child().remove());
let extra=0;const pred:any=Number.isNaN;
console.log(pred(NaN,extra++),extra,Number.isFinite(...[2] as [number]));
