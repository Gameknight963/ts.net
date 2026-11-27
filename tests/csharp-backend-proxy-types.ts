export {};
let traps=0;
const original={x:1};const proxy=new Proxy(original,{has(){traps++;return true;}});
console.log('constructed',traps);
function read(value:{x:number}):number{return value.x;}
const callback:(value:{x:number})=>number=read;
console.log('calls',read(proxy),callback(proxy),traps);
class Point{constructor(public x:number){}}
const classProxy=new Proxy(new Point(2),{has(){traps++;return true;}});
console.log('class',callback(classProxy),traps);
let reads=0;Object.defineProperty(original,'x',{configurable:true,enumerable:true,get(){reads++;return 5;}});
console.log('getter',callback(proxy),reads,traps);
console.log('json',JSON.stringify(original),reads);
Object.defineProperty(original,'x',{value:6,writable:false,configurable:true,enumerable:true});
try{(proxy as any).x=7;}catch(error){console.log('readonly',error instanceof TypeError);}
console.log('stored',callback(proxy),traps);
Reflect.deleteProperty(original,'x');console.log('deleted',callback(proxy),traps);
const revoked=Proxy.revocable({x:9},{has(){traps++;return false;}});revoked.revoke();
try{callback(revoked.proxy);}catch(error){console.log('revoked',error instanceof TypeError,traps);}
class Child extends Point{y=3;}
const derived=new Proxy(new Child(2),{has(){traps++;return true;}});
const both=(value:{x:number;y:number})=>value.x+value.y;
console.log('derived',both(derived),traps);
