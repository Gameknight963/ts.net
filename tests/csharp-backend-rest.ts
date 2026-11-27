export {};
function sum(seed:number,...values:number[]):number{for(const value of values)seed+=value;return seed;}
console.log(sum(1),sum(1,2,3),sum(1,...[2,3]),sum.length);
function keep(...values:any[]){return values;}
console.log(keep(1,'text',undefined).join(','),keep()!==keep());
function capture(...values:number[]){return()=>values.join(',');}
console.log(capture(1,2,3)());
let effects='';
const iterable:any={};let step=0;
iterable[Symbol.iterator]=()=>{effects+='I';return iterable;};
iterable.next=()=>{effects+='N';return {done:step>=2,value:++step};};
function last():number{effects+='L';return 8;}
console.log(sum(1,...iterable,last()),effects);
const holder:any={call:(...values:any[])=>values.join(',')};
const original=holder.call;
iterable[Symbol.iterator]=()=>{holder.call=()=> 'replaced';step=0;return iterable;};
console.log(holder.call(...iterable),holder.call(),original(4,5));
class Base {constructor(public value:number){}read(value:number){return this.value+value;}}
class Child extends Base {constructor(...values:[number]){super(...values);}call(...values:[number]){return super.read(...values);}}
console.log(new Child(...[3] as [number]).call(...[4] as [number]));
