export {};
function make(seed:number):()=>number{return()=>++seed;}
const first=make(3),second=make(9);
console.log(first(),first(),second(),first(),first!==second,first.toString().includes('=>'));
function pair(seed:number){return {read:()=>seed,write:(value:number)=>{seed=value;}};}
const shared=pair(2);shared.write(7);console.log(shared.read());
function outer(seed:number){return()=>()=>()=>++seed;}
const middle=outer(10)();const a=middle(),b=middle();console.log(a(),b(),a());
function recursive(seed:number):number{
    return even(seed);
    function even(value:number):number{return value===0?1:odd(value-1);}
    function odd(value:number):number{return value===0?0:even(value-1);}
}
console.log(recursive(6),recursive(7));
const readers:(()=>number)[]=[];
for(let i=0;i<4;i++){readers.push(()=>i);if(i===1)continue;}
console.log(readers.map(read=>read()).join(','));
let iteration=0;
while(iteration<3){const value=iteration;readers.push(()=>value);iteration++;}
console.log(readers.map(read=>read()).join(','));
const forOf:(()=>number)[]=[];
for(const value of [2,4,6])forOf.push(()=>value);
console.log(forOf.map(read=>read()).join(','));
const forIn:(()=>string)[]=[];
for(const key in {x:1,y:2})forIn.push(()=>key);
console.log(forIn.map(read=>read()).join(','));
let initializer:()=>number=()=>-1;
const conditions:(()=>number)[]=[],updates:(()=>number)[]=[],bodies:(()=>number)[]=[];
function condition(read:()=>number):boolean{conditions.push(read);return read()<3;}
function update(read:()=>number):void{updates.push(read);}
for(let i:number=(initializer=()=>i,0);condition(()=>i);update(()=>i),i++)bodies.push(()=>i);
console.log(initializer(),conditions.map(read=>read()).join(','),updates.map(read=>read()).join(','),bodies.map(read=>read()).join(','));
function defaults(read=()=>later,later=4){return read;}
console.log(defaults()());
// @ts-expect-error Intentional immediate read during default parameter initialization.
function defaultTDZ(read=(()=>later)(),later=4){return read;}
try{console.log(defaultTDZ());}catch{console.log('default TDZ');}
let headRead:()=>number=()=>-1;
function source(read:()=>number):number[]{headRead=read;return [1,2];}
// @ts-expect-error The loop head exists but remains uninitialized while evaluating its source.
for(let value of source(()=>value))forOf.push(()=>value);
try{console.log(headRead());}catch{console.log('head TDZ');}
console.log(forOf.map(read=>read()).join(','));
function namedFactory(){return function named(){return named;};}
const namedA=namedFactory(),namedB=namedFactory();console.log(namedA()===namedA,namedB()===namedB,namedA!==namedB);
const factorial=function fact(value:number):number{return value<2?1:value*fact(value-1);};
console.log(factorial(5));
function blockTDZ(){let read:()=>number=()=>0;{read=()=>value;try{read();}catch{console.log('block TDZ');}let value=8;}return read;}
console.log(blockTDZ()());
function makeAny(seed:any){return()=>++seed;}
const textCounter=makeAny('4');console.log(textCounter(),textCounter());
const bigCounter=makeAny(BigInt(1));console.log(String(bigCounter()),typeof bigCounter());
let narrowed:any=1;if(typeof narrowed==='number')console.log(narrowed++,narrowed);
