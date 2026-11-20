export {};
function run(item:any,count:number):number {
    let sum=0;
    for(let i=0;i<count;i++){item.value=i;sum+=item.value+1;}
    return sum;
}
function plain(item:any,count:number):number {
    let sum=0;
    for(let i=0;i<count;i++){item.value=i;sum+=item.value;}
    return sum;
}
const Item:any=function(this:any){this.value=0;};
for(const count of [-1,0,NaN,.5,1.5,31,32,32.5,1000]) {
    const item=new Item();
    console.log('bounds',String(count),run(item,count),item.value);
}
for(const initial of [-0,NaN,Infinity,-Infinity,'old',null,undefined]) {
    const item=new Item();item.value=initial;
    console.log('initial',String(initial),run(item,0),Object.is(item.value,initial),run(item,100),item.value,plain(item,100));
}
for(const size of [0,1,2,3,4,5,8]) {
    const item:any=Object.create(null);
    for(let i=0;i<size;i++)item['k'+i]=i;
    item.value=7;
    console.log('tail',size,run(item,100),item.value,Object.keys(item).join(','));
}
let reads=0,writes=0,stored=0;
const getter={get value(){reads++;return stored+1;},set value(value:number){writes++;stored=value;}};
console.log('accessor',run(getter,100),reads,writes,stored);
const target=new Item();let proxyReads=0,proxyWrites=0;
const proxy=new Proxy(target,{get(object,key){proxyReads++;return Reflect.get(object,key);},set(object,key,value){proxyWrites++;return Reflect.set(object,key,value);}});
console.log('proxy',run(proxy,100),proxyReads,proxyWrites,target.value);
for(const mode of ['sealed','frozen','readonly','nonextensible']) {
    const item=new Item();
    if(mode==='sealed')Object.seal(item);
    if(mode==='frozen')Object.freeze(item);
    if(mode==='readonly')Object.defineProperty(item,'value',{writable:false});
    if(mode==='nonextensible')Object.preventExtensions(item);
    try {console.log(mode,run(item,100),item.value);}catch(error){console.log(mode,(error as Error).name,item.value);}
}
const alias=new Item();const before=alias.value;
console.log('alias',run(alias,100),alias.value,before,run(alias,100),alias.value);
console.log('copies',JSON.stringify(alias),Object.getOwnPropertyDescriptor(alias,'value')!.value,({...alias}).value);
function counted(item:any,count:number):number[] {
    let sum=0;
    for(var index=5;index<count;index++){item.value=index;sum+=item.value;}
    return [index,sum,item.value];
}
for(const count of [0,5,36,37,37.5,100])console.log('counter',count,counted(new Item(),count).join(','));
function undefinedSum(item:any):number {
    let sum:number=undefined as any;
    for(let i=0;i<100;i++){item.value=i;sum+=item.value;}
    return sum;
}
console.log('undefined total',Number.isNaN(undefinedSum(new Item())));
console.log('null empty',run(null,0),run(undefined,0));
try {run(null,100);}catch(error){console.log('null write',(error as Error).name);}
function rounding(item:any):number {
    let sum=1e16;
    for(let i=0;i<100;i++){item.value=i;sum+=item.value+.5;}
    return sum;
}
console.log('rounding',rounding(new Item()));
function localObject():number {
    const point={value:0};let sum=0;
    for(let i=0;i<100;i++){point.value=i;sum+=point.value;}
    return sum+point.value;
}
console.log('local object',localObject());
