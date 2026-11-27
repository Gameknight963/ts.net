export {};
let events='';let position=0;const iterator:any={};
iterator[Symbol.iterator]=()=>{events+='I';return iterator;};
iterator.next=()=>{events+='N';return {done:position>=2,value:++position};};
iterator.return=()=>{events+='C';return {done:true};};
function mark(value:number):number{events+='E';return value;}
const values:number[]=[mark(0),...iterator,,mark(3)];
console.log(values.join('|'),0 in values,3 in values,events);
console.log([...[,undefined,3]].map((x:any)=>String(x)).join('|'),0 in [...[,]]);
console.log([...'A\u{1F980}B'].join('|'));
position=0;events='';iterator.next=()=>{events+='N';throw 'next';};
try{const failed=[...iterator,mark(9)];}catch(error){console.log(error,events);}
events='';iterator.next=()=>({get done():boolean{events+='D';throw 'done';}});
try{const failed=[...iterator];}catch(error){console.log(error,events);}
events='';iterator.next=()=>({done:false,get value():number{events+='V';throw 'value';}});
try{const failed=[...iterator];}catch(error){console.log(error,events);}
let sets=0;Object.defineProperty(Array.prototype,'0',{configurable:true,set:(v:any)=>{sets++;}});
let sum=0;try{const packed:number[]=[...[1,2],3];sum=packed[0]+packed[1]+packed[2];}finally{Reflect.deleteProperty(Array.prototype,'0');}
console.log(sum,sets);
let a:any,b:any,rest:any;[a,b]=[1,2];console.log(a,b);
[a=3,b=4]=[undefined,null];console.log(a,b);
[a,...b]=[1,2,3];console.log(a,b.join(','));
({x:a,y:b=5,...rest}={x:4,z:6});console.log(a,b,JSON.stringify(rest));
const original=[7,8];console.log(([a,b]=original)===original,a,b);
[[a],{x:b}]=[[9],{x:10}];console.log(a,b);
let n=0;[n]=[11];console.log(n);function local():number{let v=0;[v]=[12];return v;}console.log(local());
const holder:any={};const key:any={toString(){events+='K';return 'x';}};
function target():any{events+='T';return holder;}
function fallback():number{events+='F';return 13;}
events='';iterator.next=()=>{events+='N';return {done:false,value:undefined};};
[target()[key]=fallback()]=iterator;console.log(holder.x,events);
events='';const sourceKey:any={toString(){events+='S';return 'x';}};
const source:any={get x(){events+='G';return undefined;}};
({[sourceKey]:target()[key]=fallback()}=source);console.log(holder.x,events);
let getterCalls=0;Object.defineProperty(holder,'x',{configurable:true,get(){getterCalls++;throw 'getter';},set(v:any){events+='W';}});
events='';[holder.x]=[14];console.log(getterCalls,events);
events='';iterator.return=()=>{events+='C';throw 'close';};
try{[holder.x=(()=>{throw 'primary';})()]=iterator;}catch(error){console.log(error,events);}
class Box{#value=0;put(){[this.#value]=[15];return this.#value;}}
console.log(new Box().put());
events='';position=0;iterator.next=()=>{events+='N';return {done:false,value:16};};iterator.return=()=>{events+='C';return {done:true};};
function badTarget():any{events+='T';throw 'target';}
try{[badTarget().x]=iterator;}catch(error){console.log(error,events);}
events='';Object.defineProperty(holder,'x',{configurable:true,set(v:any){events+='W';throw 'setter';}});
try{[holder.x]=iterator;}catch(error){console.log(error,events);}
events='';function alter():any{events+='T';iterator.next=()=>{events+='M';return {done:false,value:17};};return holder;}
try{[alter().x]=iterator;}catch(error){console.log(error,events);}
const dollar:any={};[dollar.$value]=[18];console.log(dollar.$value);
let remaining:number[]=[];[...remaining]=[19,20];console.log(remaining.join(','));
