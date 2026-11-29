export {};
let value = 1;
function read(): number { return value; }
function write(next: number): void { value = next; }
console.log(read()); write(7); console.log(read());
function shadow(): number { const value = 99; return read(); }
console.log(shadow());
function named(value: number): number { return value + 1; }
const alias = named;
console.log(named === alias, named === named, named.name, named.length);
// @ts-expect-error Exercise the writable JavaScript declaration binding.
named = (value: number) => value + 2;
console.log(named(2), alias(2), named === alias);
const listeners: (() => number)[] = [];
function register(): void { listeners.push(() => ++value); }
register(); console.log(listeners[0](), read());
function changing(seed = 2) { return () => ++seed; }
const counter = changing(); console.log(counter(), counter());
