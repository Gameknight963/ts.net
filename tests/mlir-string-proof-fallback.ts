export {};
function kind(value: string): string { return typeof value; }
function emptyLength(value: string): boolean { return !value; }
function original(value: string): string { return value; }
const values: string[] = [];
console.log(kind(values[99]));
console.log(emptyLength(values[99]));
console.log(original(values[99]));
console.log(kind("present"));
console.log(emptyLength(""));
console.log(original("present"));
