export {};
const reads:(()=>number)[]=[];
for(const [first,second] of [[1,2],[3,4]])reads.push(()=>first+second);
console.log(reads.map(read=>read()).join(','));
try {
    // @ts-expect-error Later leaves must stay uninitialized on every iteration.
    for(let [a=b,b=1] of [[0,2],[undefined,3]])console.log(a,b);
}catch{console.log('fresh pattern TDZ');}
let effects='';let index=0;
const iterator:any={};iterator[Symbol.iterator]=()=>iterator;
iterator.next=()=>({done:index>=3,value:++index});
iterator.return=()=>{effects+='R';return {done:true};};
const [first]=iterator;console.log(first,effects);
index=0;effects='';const []=iterator;console.log(effects);
index=0;effects='';const [...all]=iterator;console.log(all.join(','),effects);
index=0;effects='';iterator.next=()=>{effects+='N';throw 'next';};
try{const [...failed]=iterator;}catch(error){console.log(error,effects);}
effects='';iterator.next=()=>({get done():boolean{effects+='D';throw 'done';}});
try{const [...failed]=iterator;}catch(error){console.log(error,effects);}
effects='';iterator.next=()=>({done:false,get value():number{effects+='V';throw 'value';}});
try{const [...failed]=iterator;}catch(error){console.log(error,effects);}
effects='';iterator.next=()=>({done:false,value:undefined});iterator.return=()=>{effects+='R';throw 'close';};
function fail():number{throw 'default';}
try{const [failed=fail()]=iterator;}catch(error){console.log(error,effects);}
let sets=0;
Object.defineProperty(Array.prototype,'0',{configurable:true,set:(value:any)=>{sets++;}});
let sum=0;
try{const [...values]:number[]=[1,2,3];sum=values[0]+values[1]+values[2];}finally{Reflect.deleteProperty(Array.prototype,'0');}
console.log(sum,sets);
function parameter([first=1,...rest]=[] as number[],next=()=>first){return [next(),rest.join(',')];}
console.log(parameter().join('|'),parameter([3,4,5]).join('|'));
let outerRead:()=>number=()=>0;
function source(read:()=>number):number[][]{outerRead=read;return [[6]];}
// @ts-expect-error Intentional loop-head TDZ capture before destructuring initializes the binding.
for(const [value] of source(()=>value))reads.push(()=>value);
try{outerRead();}catch{console.log('pattern head TDZ');}
console.log(reads.map(read=>read()).join(','));
