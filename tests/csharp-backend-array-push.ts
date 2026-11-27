export {};
let events='';
const values:{x:number}[]=[];const first={x:1};
console.log('normal',values.push(first),values.length,values[0]===first);
const builtin=values.push;
Object.defineProperty(values,'push',{get(){events+='G';return builtin;},configurable:true});
function argument(){events+='A';Object.defineProperty(values,'push',{value:function(){events+='X';return 42;},writable:true,configurable:true});return {x:2};}
console.log('saved',values.push(argument()),values.length,events);events='';
console.log('override',values.push({x:3}),values.length,events);events='';
Object.defineProperty(values,'push',{value:function(){return undefined;},writable:true,configurable:true});
console.log('object undefined',values.push({x:4})===undefined);
const numbers:number[]=[];(numbers as any).push=()=>undefined;
console.log('number undefined',numbers.push(5)===undefined,Number.isNaN(numbers.push(6)));
Object.defineProperty(values,'push',{get(){events+='G';throw 'getter';},configurable:true});
function skipped(){events+='A';return {x:5};}
try{values.push(skipped());}catch(error){console.log('getter error',error,events);}events='';
const proxy=new Proxy([] as {x:number}[],{
    get(target,key,receiver){events+='G'+String(key)+',';return Reflect.get(target,key,receiver);},
    set(target,key,value,receiver){events+='S'+String(key)+',';return Reflect.set(target,key,value,receiver);}
});
console.log('proxy',proxy.push({x:6}),events);events='';
const frozen:{x:number}[]=[];Object.defineProperty(frozen,'length',{writable:false});
try{frozen.push({x:7});}catch(error){console.log('readonly length',error instanceof TypeError,frozen.length);}
const during:{x:number}[]=[];
function freezeLength(){Object.defineProperty(during,'length',{writable:false});return first;}
try{during.push(freezeLength());}catch(error){console.log('argument freezes length',error instanceof TypeError,during.length);}
const proto=Object.create(Array.prototype);
Object.defineProperty(proto,'0',{set(value){events+='S'+value.x;},configurable:true});
const inherited:{x:number}[]=[];Object.setPrototypeOf(inherited,proto);
console.log('setter',inherited.push({x:8}),events,Object.hasOwn(inherited,'0'));events='';
const readonlyPrototype=Object.create(Array.prototype);
Object.defineProperty(readonlyPrototype,'0',{value:first,writable:false,configurable:true});
const readonly:{x:number}[]=[];Object.setPrototypeOf(readonly,readonlyPrototype);
try{readonly.push({x:8});}catch(error){console.log('readonly inherited index',error instanceof TypeError,readonly.length);}
const sparse:{x:number}[]=new Array(2);
console.log('holes',sparse.push({x:9}),Object.keys(sparse).join(','));
const multiple:{x:number}[]=[];
console.log('multiple',multiple.push({x:10},{x:11}),multiple.push(...[{x:12},{x:13}]),multiple.length);
console.log('numeric',([1,2] as number[]).push(3));
const anyValues:any[]=[];console.log('any',anyValues.push(4),anyValues.push(undefined),anyValues.length,anyValues[0],anyValues[1]);
const borrowing:any={length:0,push:builtin};console.log('borrowed',borrowing.push({x:14}),borrowing.length,borrowing[0].x);
