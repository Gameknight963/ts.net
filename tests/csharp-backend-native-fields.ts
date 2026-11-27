export {};
const events:string[]=[];
class RecordValue {
    n=3;
    label='fixed';
    text:string|undefined='hello';
    flag:boolean|undefined=true;
    ref:{x:number}|null|undefined={x:9};
    constructor(){events.push('construct');}
    read():number{return this.n;}
}
const item=new RecordValue();
console.log('values',item.read(),item.text,item.flag,item.ref!.x,events.join(','));
item.text=undefined;item.flag=undefined;item.ref=undefined;
console.log('undefined',item.text,item.flag,item.ref,Object.hasOwn(item,'text'));
item.text='again';item.flag=false;item.ref=null;
console.log('restored',item.text,item.flag,item.ref,JSON.stringify(item));
item.ref={x:12};
console.log('copy',Object.keys(item).join(','),JSON.stringify({...item}));
Object.defineProperty(item,'n',{get(){events.push('get');return 17;},configurable:true,enumerable:false});
console.log('descriptor',item.read(),Object.keys(item).join(','),events.join(','));
Object.defineProperty(item,'n',{value:19,writable:false});
try{item.n=20;}catch(error){console.log('readonly',error instanceof TypeError);}
console.log('readonly value',item.read());
Reflect.deleteProperty(item,'text');console.log('delete',item.text,Object.hasOwn(item,'text'));
const changed=new RecordValue();
(changed as any).text=42;(changed as any).flag=null;
console.log('wrong kinds',(changed as any).text,(changed as any).flag,changed.n);
(changed as any).label=41;console.log('string fallback',(changed as any).label);
const ordering=new RecordValue();Reflect.deleteProperty(ordering,'n');ordering.n=7;
console.log('order',Object.keys(ordering).join(','),ordering.read());
class EmptyFirst {
    later!:number;
    constructor(public first:number){this.later=first+1;}
}
console.log('initialization order',JSON.stringify(new EmptyFirst(8)));
class DerivedValue extends RecordValue {extra=2;}
console.log('inherited',new DerivedValue().read(),new DerivedValue().extra);
let keys=0;
const indexed=new Proxy([4,5] as any,{get(target,key){keys++;return Reflect.get(target,key);}});
for(const key of [0,1,-1,0.5,NaN,undefined] as any[]){
    const value:number=indexed[key];console.log('index',String(key),value);
}
console.log('index traps',keys);
const unusual:any={NaN:6,'-1':7,'0.5':8,undefined:9};
for(const key of [NaN,-1,0.5,undefined] as number[]){const value:number=unusual[key];console.log('key',String(key),value);}
