export {};
function make(count:number):number[] {const result:number[]=[];for(let i=0;i<count;i++)result.push(i);return result;}
function next(value:number,index:number,source:number[]):number {return source[(index+1)&31]+index;}
function previous(value:number,index:number,source:number[]):number {return value+source[(index-1)&31];}
function both(value:number,index:number,source:number[]):number {return source[31&(index+1)]+source[index];}
function overflow(value:number,index:number,source:number[]):number {return source[(index+2147483647)&31];}
function subtract(value:number,index:number,source:number[]):number {return source[(index-2147483647)&31];}
for(const count of [0,1,31,32,33,64]) {
    const source=make(count);
    console.log('next',count,source.map(next).join(','));
    console.log('previous',count,source.map(previous).join(','));
    console.log('both',count,source.map(both).join(','));
    console.log('overflow',count,source.map(overflow).join(','));
    console.log('subtract',count,source.map(subtract).join(','));
}
console.log('mask zero',make(4).map((value,index,source)=>source[(index+1)&0]).join(','));
console.log('ordinary fractional',next(2,.5,make(32)),Number.isNaN(next(2,NaN,make(32))));
const accessed=make(32);let reads=0;
Object.defineProperty(accessed,'7',{get(){reads++;accessed[8]=50;return 9;},configurable:true});
console.log('getter',accessed.map(next).join(','),reads);
const sparse=make(32);delete sparse[1];console.log('holes',sparse.map(next).join(','));
const changed=make(32);Object.defineProperty(changed,'constructor',{get(){changed[0]=99;return Array;},configurable:true});
console.log('constructor mutation',changed.map(next).join(','));
let constructorReads=0;const constructorGetter=make(32);
Object.defineProperty(constructorGetter,'constructor',{get(){Object.defineProperty(constructorGetter,'7',{get(){constructorReads++;return 70;},configurable:true});return Array;},configurable:true});
console.log('constructor accessor',constructorGetter.map(next).join(','),constructorReads);
function offsetFour(value:number,index:number,source:number[]):number {return source[(index+4)&7]+index;}
const short=make(16);short.length=4;let inheritedReads=0;let inheritedResult:number[]=[];
Object.defineProperty(Array.prototype,'4',{get(){inheritedReads++;short.length=0;return 9;},configurable:true});
try {inheritedResult=short.map(offsetFour);} finally {delete (Array.prototype as any)[4];}
console.log('short retained capacity',inheritedResult.join(','),Object.keys(inheritedResult).join(','),inheritedReads,short.length);
let step=1;const captured=make(32);console.log('captured offset',captured.map((value,index,source)=>source[(index+step)&31]).join(','));
const mapped=make(32).map(next);console.log('tagged source',mapped.map(next).join(','));

function twoMasks(value:number,index:number,source:number[]):number {return source[(index+1)&7]+source[(index+8)&31];}
const mixedBounds=make(64);mixedBounds.length=8;let twoMaskReads=0;let twoMaskResult:number[]=[];
Object.defineProperty(Array.prototype,'8',{get(){twoMaskReads++;mixedBounds.length=0;return 9;},configurable:true});
try {twoMaskResult=mixedBounds.map(twoMasks);} finally {delete (Array.prototype as any)[8];}
console.log('largest mask bound',twoMaskResult.join(','),Object.keys(twoMaskResult).join(','),twoMaskReads);
