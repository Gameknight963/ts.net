export {};
let events='';
class Row {
    x=1;
    text='item';
    flag=true;
    ref:{n:number}|null|undefined={n:2};
}
function snapshot(row:Row){return [String(row.x),String(row.text),String(row.flag),row.ref?.n].join(':');}
function write(row:Row,value:number){return row.x=value;}
const row=new Row();
console.log('direct',snapshot(row),write(row,3),row.x);
const structural:Row={x:4,text:'other',flag:false,ref:null};
console.log('structural',snapshot(structural),write(structural,5),structural.x);
class Child extends Row {extra=6;}
const child=new Child();console.log('derived',snapshot(child),write(child,7),child.extra);
const proxy=new Proxy(row,{
    get(target,key,receiver){events+='G'+String(key)+',';return Reflect.get(target,key,receiver);},
    set(target,key,value,receiver){events+='S'+String(key)+',';return Reflect.set(target,key,value,receiver);}
});
console.log('proxy',snapshot(proxy),write(proxy,8),events);events='';
function receiver(){events+='R';return proxy;}
function rhs(){events+='V';return 9;}
console.log('evaluation',receiver().x=rhs(),events);events='';
row.x=undefined as unknown as number;row.text=undefined as unknown as string;row.flag=undefined as unknown as boolean;row.ref=undefined;
console.log('undefined',snapshot(row),Object.hasOwn(row,'x'));
row.x=10;row.text='back';row.flag=false;row.ref=null;
console.log('restored',snapshot(row),Object.keys(row).join(','));
Object.defineProperty(row,'x',{get(){events+='G';return 11;},set(value){events+='S'+value;},enumerable:false,configurable:true});
console.log('accessor',row.x,write(row,12),events,Object.keys(row).join(','));events='';
Object.defineProperty(row,'x',{value:13,writable:false,configurable:true});
try{write(row,14);}catch(error){console.log('readonly',error instanceof TypeError,row.x);}
Reflect.deleteProperty(row,'x');
Object.defineProperty(Row.prototype,'x',{get(){events+='P';return 15;},set(value){events+='I'+value;},configurable:true});
console.log('inherited',row.x,write(row,16),events,Object.hasOwn(row,'x'));events='';
const fresh=new Row();console.log('own definition',fresh.x,Object.hasOwn(fresh,'x'),events);
Reflect.deleteProperty(Row.prototype,'x');
const copied={...fresh};console.log('copy',JSON.stringify(copied),snapshot(fresh));
fresh.ref={n:17};console.log('reference',snapshot(fresh));
const raw:any=fresh;raw.text=42;raw.flag=null;raw.ref=undefined;
console.log('materialized',raw.x,raw.text,raw.flag,raw.ref,Object.keys(fresh).join(','));
class DynamicRead {
    x=1;flag=true;
    read(){return [(this as any).x,(this as any).flag].map(String).join(':');}
}
const dynamic=new DynamicRead();(dynamic as any).x='changed';(dynamic as any).flag=null;
console.log('dynamic result',dynamic.read());
