export {};
const counter={base:1,read(value:number):number{return this.base+value;}};
const borrowedCall=counter.read,borrowedApply=counter.read;
const other={base:2};
Object.defineProperty(borrowedCall,'call',{value:function(target:any,value:number):number{return target.base+value;},writable:true,configurable:true});
Object.defineProperty(borrowedApply,'apply',{value:function(target:any,values:number[]):number{return target.base+values[0];},writable:true,configurable:true});
function invokeCall(target:any,value:number):number{return borrowedCall.call(other as any,value);}
function invokeApply(target:any,value:number):number{return borrowedApply.apply(other as any,[value]);}
function callWork(count:number):number {let total=0;for(let i=0;i<count;i++)total+=invokeCall(counter,i);return total;}
function applyWork(count:number):number {let total=0;for(let i=0;i<count;i++)total+=invokeApply(counter,i);return total;}
for(const count of [-1,0,NaN,.5,1.5,31,32,32.5,100])console.log('bounds',String(count),callWork(count),applyWork(count));
other.base=7;console.log('changed field',callWork(100),applyWork(100));
other.base=undefined as any;console.log('undefined field',Number.isNaN(callWork(100)),Number.isNaN(applyWork(100)));
other.base=2;
const originalCall=Object.getOwnPropertyDescriptor(borrowedCall,'call')!.value;
const originalApply=Object.getOwnPropertyDescriptor(borrowedApply,'apply')!.value;
let gets=0;
Object.defineProperty(borrowedCall,'call',{get(){gets++;other.base=gets;return originalCall;},configurable:true});
console.log('call getter',callWork(100),gets,other.base);
Object.defineProperty(borrowedCall,'call',{value:originalCall,writable:true,configurable:true});
other.base=2;
let proxyCalls=0;
const handlerProxy=new Proxy(originalCall,{apply(target,thisArg,args){proxyCalls++;return Reflect.apply(target,thisArg,args);}});
Object.defineProperty(borrowedCall,'call',{value:handlerProxy,writable:true,configurable:true});
console.log('proxy handler',callWork(100),proxyCalls);
Object.defineProperty(borrowedCall,'call',{value:originalCall,writable:true,configurable:true});
console.log('restored call',callWork(100));
const escaped:number[][]=[];
Object.defineProperty(borrowedApply,'apply',{value:function(target:any,values:number[]):number{escaped.push(values);return target.base+values[0];},writable:true,configurable:true});
console.log('escaped',applyWork(100),escaped.length,escaped[0]===escaped[1],escaped[0][0],escaped[99][0]);
Object.defineProperty(borrowedApply,'apply',{value:originalApply,writable:true,configurable:true});
console.log('restored apply',applyWork(100));
let receiverMatches=0;
Object.defineProperty(borrowedCall,'call',{value:function(this:unknown,target:any,value:number):number{if(this===borrowedCall)receiverMatches++;return target.base+value;},writable:true,configurable:true});
console.log('this receiver',callWork(100),receiverMatches);
const borrowedTyped=counter.read;
Object.defineProperty(borrowedTyped,'call',{value:function(target:{base:number},value:number):number{return target.base+value;},writable:true,configurable:true});
Object.defineProperty(borrowedTyped,'apply',{value:function(target:{base:number},values:number[]):number{return target.base+values[0];},writable:true,configurable:true});
function invokeTyped(target:any,value:number):number{return borrowedTyped.call(other as any,value);}
function invokeTypedApply(target:any,value:number):number{return borrowedTyped.apply(other as any,[value]);}
function typedWork(count:number):number {let total=0;for(let i=0;i<count;i++)total+=invokeTyped(counter,i);return total;}
function typedApplyWork(count:number):number {let total=0;for(let i=0;i<count;i++)total+=invokeTypedApply(counter,i);return total;}
console.log('typed handlers',typedWork(100),typedApplyWork(100));
