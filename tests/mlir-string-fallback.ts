export {};
const strings: string[] = [];
const inferred = strings[99]+1;
console.log(inferred); console.log(typeof inferred); console.log(inferred.length);
strings[0] = strings[99]+1;
console.log(strings[0]); console.log(typeof strings[0]);
const literal: string[] = [""[99]+1];
console.log(literal[0]); console.log(typeof literal[0]);
function kind(value: string): string { return typeof value; }
console.log(kind(strings[98])); console.log(kind("present"));
function read(values: string[]): string { return values[99]; }
console.log(read(strings)); console.log(kind(read(strings)));
function uncertain(value: string): string { return value+1; }
console.log(uncertain(read(strings))); console.log(typeof uncertain(read(strings)));
function preserve(value: string): string { let copy = value; return copy; }
console.log(preserve(strings[0])); console.log(typeof preserve(strings[0]));
function missingResult(values: string[]): string { const result=values[99]+1; return result; }
console.log(missingResult(strings)); console.log(typeof missingResult(strings));
const mixed: any = 42;
let declared: string = mixed;
console.log(declared); console.log(typeof declared);
declared = strings[99]+1;
console.log(declared); console.log(typeof declared);
console.log((strings[99]+1).length); console.log((strings[99]+1).toString());
