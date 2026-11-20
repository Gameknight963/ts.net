export {};
function increment(item:any,count:number):void {for(let i=0;i<count;i++)item.value++;}
function decrement(item:any,count:number):void {for(let i=0;i<count;i++)--item.value;}
function add(item:any,count:number):void {for(let i=0;i<count;i++)item.value+=.5;}
function subtract(item:any,count:number):void {for(let i=0;i<count;i++)item.value-=.5;}
function unchanged(item:any,count:number):void {for(let i=0;i<count;i++)item.value-=0;}
const Item:any=function(this:any){this.value=0;};
const fractional=new Item();fractional.value=.25;add(fractional,100);console.log('fractional add',fractional.value);
subtract(fractional,100);console.log('fractional subtract',fractional.value);
for(const count of [-1,0,NaN,.5,1.5,31,32,32.5,1000]) {
    const item=new Item();increment(item,count);console.log('increment',String(count),item.value);
    decrement(item,count);add(item,count);subtract(item,count);console.log('restored',item.value);
}
for(const initial of [-0,NaN,Infinity,-Infinity,undefined]) {
    const item=new Item();item.value=initial;unchanged(item,100);
    console.log('special',String(initial),String(item.value),Object.is(item.value,-0));
}
for(const initial of [9007199254740992,-9007199254740992,1e16]) {
    const item=new Item();item.value=initial;increment(item,100);
    console.log('large increment',initial,item.value);decrement(item,100);console.log('large decrement',item.value);
}
for(const size of [0,1,2,3,4,5,8]) {
    const item:any=Object.create(null);for(let i=0;i<size;i++)item['k'+i]=i;item.value=4;
    increment(item,100);console.log('keys',size,item.value,Object.keys(item).join(','),JSON.stringify(item));
}
let reads=0,writes=0,stored=0;
const accessor={get value(){reads++;return stored;},set value(value:number){writes++;stored=value;}};
increment(accessor,100);console.log('accessor',reads,writes,stored);
const target=new Item();let proxyReads=0,proxyWrites=0;
const proxy=new Proxy(target,{get(object,key){proxyReads++;return Reflect.get(object,key);},set(object,key,value){proxyWrites++;return Reflect.set(object,key,value);}});
increment(proxy,100);console.log('proxy',proxyReads,proxyWrites,target.value);
for(const mode of ['sealed','frozen','readonly','nonextensible']) {
    const item=new Item();
    if(mode==='sealed')Object.seal(item);
    if(mode==='frozen')Object.freeze(item);
    if(mode==='readonly')Object.defineProperty(item,'value',{writable:false});
    if(mode==='nonextensible')Object.preventExtensions(item);
    try{increment(item,100);console.log(mode,item.value);}catch(error){console.log(mode,(error as Error).name,item.value);}
}
function local():number {const item={value:4};for(let i=0;i<100;i++)item.value++;return item.value;}
console.log('local object',local());
class Regular {value=4;}
const regular=new Regular();increment(regular,100);console.log('class receiver',regular.value,regular instanceof Regular);
console.log('null empty');increment(null,0);increment(undefined,0);
try{increment(null,100);}catch(error){console.log('null update',(error as Error).name);}
