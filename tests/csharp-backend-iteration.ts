export {};
let total=0;
for(const value of [1,2,3]){if(value===2)continue;total+=value;}
console.log(total);
let chars='';for(const value of 'a\u{1F980}b')chars+=value+'|';console.log(chars);
const growing=[1,2];for(const value of growing){console.log(value);if(value===1)growing.push(3);}
let assigned=8;for(assigned of [3,4]){}console.log(assigned);
for(const key in {x:1,y:2})console.log(key);
let events='';let index=0;
const iterator:any={};
iterator[Symbol.iterator]=()=>iterator;
iterator.next=()=>({done:index>=3,value:index++});
iterator.return=()=>{events+='R';return {done:true};};
for(const value of iterator){console.log(value);break;}console.log(events);
index=0;events='';
function early():number{for(const value of iterator)return value;return -1;}
console.log(early(),events);
index=0;events='';
try{for(const value of iterator){throw 'original';}}catch(error){console.log(error,events);}
index=0;events='';
for(const value of iterator){}console.log(index,events);
index=0;events='';
iterator.return=()=>{events+='R';throw 'close';};
try{for(const value of iterator)break;}catch(error){console.log(error,events);}
index=0;events='';
try{for(const value of iterator)throw 'original';}catch(error){console.log(error,events);}
for(let pass=0;pass<2;pass++)
    // @ts-expect-error Exercise the fresh loop-head temporal dead zone.
    try{for(let value of [value])console.log(value);}catch{console.log('head TDZ');}
var kept=7;for(var kept of [] as number[]){}console.log(kept);
events='';
iterator.next=()=>{events+='N';throw 'next';};
try{for(const value of iterator)break;}catch(error){console.log(error,events);}
events='';
const step:any={done:false};
Object.defineProperty(step,'value',{get:()=>{events+='V';throw 'value';}});
iterator.next=()=>step;
try{for(const value of iterator)break;}catch(error){console.log(error,events);}
