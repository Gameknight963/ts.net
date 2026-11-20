export {};
function invoke(fn:(value:number)=>number,value:number):number{return fn(value);}
function one(value:number=9):number{return value+arguments.length;}
function zero():number{return arguments.length;}
function pair(first:number=arguments.length,second:number=first+arguments.length):number{return first+second+arguments.length;}
console.log('calls',one(),invoke(one,5),(one as any)(1,2),(one as any)(1,2,3,4));
console.log('zero',zero(),(zero as any)(1),(zero as any)(1,2),(zero as any)(1,2,3));
console.log('defaults',pair(),pair(5),pair(undefined,4),pair(5,7));
console.log('bound',one.call(undefined,7),one.apply(undefined,[4]),one.bind(undefined,7)());
function captured(value:number):number{const read=()=>arguments.length;return value+read();}
function indexed(value:number):number{return (arguments[0] as number)+arguments.length;}
function changed(value:number):number{arguments.length=7;return value+arguments.length;}
function destructured(value:number):number{[arguments.length]=[5];return value+arguments.length;}
function aliased(value:number):number{const saved=arguments;saved.length=8;return value+arguments.length;}
function getter(value:number):number{const saved=arguments;Object.defineProperty(saved,'length',{get(){return 11;}});return value+arguments.length;}
console.log('ordinary',invoke(captured,3),invoke(indexed,3),invoke(changed,3),invoke(destructured,3),invoke(aliased,3),invoke(getter,3));
function receiver(this:{base:number},value:number):number{return this.base+value+arguments.length;}
console.log('receiver',receiver.call({base:10},3));
function aggregate():number{let total=0;function visit(value:number):void{total+=arguments.length+value;}function call(fn:(value:number)=>void,value:number):void{fn(value);}for(let i=0;i<10;i++)call(visit,i);return total;}
console.log('void capture',aggregate());
function escaping(value:number):()=>number{return ()=>arguments.length+value;}
console.log('escape',escaping(3)(),(escaping as any)(3,4)());

function objectPattern(value:number):number{({value:arguments.length}={value:8});return value+arguments.length;}
function updateLength(value:number):number{arguments.length++;return value+arguments.length;}
function logicalLength(value:number=0):number{arguments.length||=6;return value+arguments.length;}
function forLength(value:number):number{for(arguments.length of [4,5]){}return value+arguments.length;}
function nestedMutator(value:number):number{const change=()=>{arguments.length=9;};change();return value+arguments.length;}
function observedThis(this:any,value:number):number{return this.base+value+arguments.length;}
console.log('write targets',invoke(objectPattern,3),invoke(updateLength,3),invoke(logicalLength,3),logicalLength(),invoke(forLength,3),invoke(nestedMutator,3));
console.log('any receiver',observedThis.call({base:10},3));
let constructedCount=0;
function construct(value:number):void{constructedCount=arguments.length+(new.target?10:0);}
construct(3);console.log('ordinary constructor call',constructedCount);new (construct as any)(3,4);console.log('new target',constructedCount);

function invokeZero(fn:()=>number):number{return fn();}
function invokePair(fn:(first:number,second:number)=>number,first:number,second:number):number{return fn(first,second);}
console.log('typed arities',invokeZero(one),invokeZero(pair),invokePair(one,3,4),invokePair(zero,3,4),invokePair(pair,5,7),invoke(one,undefined as any));

function varied(value:number):any{return arguments.length===1?'text':value+arguments.length;}
function unknownResult(value:number):unknown{return [value,arguments.length];}
function booleanResult(value:number):boolean{return arguments.length===1&&value>0;}
function stringResult(value:number):string{return value+':'+arguments.length;}
function retained(value:number):any{const length=arguments.length;return ()=>value+length;}
function invokeUnknown(fn:(value:number)=>unknown,value:number):unknown{return fn(value);}
console.log('result types',varied(3),(varied as any)(3,4),(invokeUnknown(unknownResult,3) as number[]).join(','),booleanResult(3),stringResult(3));
const savedCount=retained(3);const extraCount=(retained as any)(3,4);console.log('retained values',savedCount(),extraCount(),savedCount());
console.log('ordinary construction',new (one as any)(3) instanceof one);

function echo(value:number):number{if(arguments.length!==1)throw new Error('arity');return value;}
console.log('special parameter values',Object.is(invoke(echo,-0),-0),Number.isNaN(invoke(echo,NaN)),(invoke(echo,undefined as any) as any)===undefined);
