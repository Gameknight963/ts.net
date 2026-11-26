export {};
let log = '';
const target: any = [];
const descriptor:any=Object.create(null);
descriptor.get=function() {log += 'G'; return function(value: number) {log += 'P'; return value+1;};};
Object.defineProperty(target, 'push', descriptor);
function argument(): number {log+='A';return 3;}
console.log(target.push(argument()),log);
function body(a: number, b: number): number {return a+b;}
log='';console.log((body as any)(argument(),argument(),argument()),log);
// @ts-expect-error Exercise JavaScript's default-parameter TDZ.
function later(a = b, b = 1): number {return a+b;}
try {console.log(later());} catch {console.log('parameter TDZ');}
function returns(value: number|undefined): number|undefined {return value;}
const absent=returns(undefined);
console.log(absent===undefined,absent??7,Number.isNaN((absent as number)+1));
let setterCalls=0;
const inherited:any=Object.create(null);
inherited.configurable=true;
inherited.set=function(value:any):void {setterCalls++;};
let numericValue:any, textValue:any, ownKeys='';
Object.defineProperty(Array.prototype,'0',inherited);
try {
    const numeric:number[]=[7];
    const text:any[]=['text'];
    numericValue=numeric[0];textValue=text[0];
    ownKeys=Object.keys(numeric).join(',');
} finally {Reflect.deleteProperty(Array.prototype,'0');}
console.log('literal setters',setterCalls,numericValue,textValue,ownKeys);
