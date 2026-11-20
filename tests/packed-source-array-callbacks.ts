export {};
function same(value:number,index:number,source:number[]):number {return source[index]+index;}
function arithmetic(value:number,index:number,source:number[]):number {return (value+source[index])*2-index/2;}
for(const source of [[],[1],[1,2,3,4],[-0,NaN,Infinity,-Infinity],[1,,3] as number[]]) {
    console.log('same',source.map(same).join(','));
    console.log('arithmetic',source.map(arithmetic).join(','));
}
const packed:number[]=[];for(let i=0;i<1024;i++)packed.push(i);
console.log('large',packed.map(same).reduce((sum,value)=>sum+value,0));
const tagged=[1,2,3].map(value=>value);console.log('mapped source',tagged.map(same).join(','));
const zeros=[-0,0];console.log('zero',Object.is(zeros.map((value,index,source)=>source[index])[0],-0));
const explicit=[1,undefined as any,3];console.log('undefined',explicit.map(same).join(','));
let reads=0;const accessed=[1,2,3];Object.defineProperty(accessed,'1',{get(){return ++reads;},configurable:true});
const accessedResult=accessed.map(arithmetic);console.log('accessor',accessedResult.join(','),reads);
let inheritedReads=0;const sparse=[1,,3] as number[];
Object.defineProperty(Array.prototype,'1',{get(){return ++inheritedReads;},configurable:true});
let inherited:number[]=[];try {inherited=sparse.map(arithmetic);} finally {delete (Array.prototype as any)[1];}
console.log('inherited',inherited.join(','),inheritedReads);
const species=[1,2,3];Object.defineProperty(species,'constructor',{get(){species[0]=9;return Array;},configurable:true});
console.log('constructor change',species.map(same).join(','));
let speciesReads=0;const speciesAccessor=[1,2,3];Object.defineProperty(speciesAccessor,'constructor',{get(){Object.defineProperty(speciesAccessor,'0',{get(){return ++speciesReads;},configurable:true});return Array;},configurable:true});
console.log('constructor accessor',speciesAccessor.map(arithmetic).join(','),speciesReads);
const mutable=[1,2,3];console.log('mutation',mutable.map((value,index,source)=>{source[index]=value+10;return source[index]+index;}).join(','),mutable.join(','));
console.log('neighbor',[1,2,3].map((value,index,source)=>source[index+1]+index).join(','));
console.log('arguments',[1,2,3].map(function(value,index,source){return source[index]+arguments.length;}).join(','));
let calls=0;const proxied=new Proxy(same,{apply(target,receiver,args){calls++;return Reflect.apply(target,receiver,args);}});
console.log('proxy callback',[1,2,3].map(proxied).join(','),calls);
console.log('arraylike',Array.prototype.map.call({0:2,1:3,length:2},(value:number,index:number,source:any):number=>source[index]+index).join(','));
let missingSource=false;try {Reflect.apply(same,undefined,[1,2]);} catch {missingSource=true;}
console.log('ordinary call',missingSource);
console.log('default parameter',[1,2,3].map((value,index,source:number[]=[9])=>source[index]+index).join(','));

const pair=same as unknown as (value:number,index:number)=>number;
let missingPairSource=false;try {pair(1,2);} catch {missingPairSource=true;}
console.log('ordinary numeric pair',missingPairSource);
let effects=0;function touch(source:number[]):number {effects++;source[1]=9;return 1;}
const changed=[1,2,3];console.log('called effect',changed.map((value,index,source)=>source[index]+touch(source)).join(','),effects);
console.log("length read",[1,2,3].map((value,index,source)=>source.length+index).join(","));

const dense=packed.map(same);console.log('dense result',Object.keys(dense).length,dense.length,dense[0],dense[1023]);
dense[0]=999;console.log('independent source',packed[0]);
