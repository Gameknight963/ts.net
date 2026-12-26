declare const __hostValue: number;
declare function __hostFunction(value: number): number;

console.log(typeof document, typeof (__hostValue as number), typeof __hostFunction);
try { console.log(__hostValue); } catch (error) { console.log(error instanceof ReferenceError); }
try { __hostFunction(1); } catch (error) { console.log(error instanceof ReferenceError); }

const host: any = globalThis;
host.__hostValue = 7;
host.__hostFunction = (value: number): number => value + 1;
console.log(__hostValue, __hostFunction(__hostValue));
function shadowHost(__hostValue: number): number { return __hostValue; }
console.log(shadowHost(3));
