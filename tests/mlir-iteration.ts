export {};
const values = [1, 2, 3];
let sum = 0;
for (const value of values) { sum += value; if (value === 2) values.push(4); }
console.log(sum);
const characters: string[] = [];
for (const character of "A😀B") characters.push(character);
console.log(characters.join("|"));
const sparse: any[] = [1, , 3];
const observed: string[] = [];
for (const value of sparse) observed.push(String(value));
console.log(observed.join(","));
const callbacks: (() => number)[] = [];
for (let value of [1, 2, 3]) { callbacks.push(() => value); value += 10; }
console.log(callbacks[0](), callbacks[1](), callbacks[2]());
const shared: (() => number)[] = [];
var value = 0;
for (var value of [4, 5, 6]) shared.push(() => value);
console.log(shared[0](), shared[2](), value);
let existing = 0;
for (existing of [7, 8]) { }
const box = { value: 0 };
for (box.value of [9, 10]) { }
console.log(existing, box.value);
const inherited = { base: 1 };
const object = Object.create(inherited);
object.first = 2; object.later = 3;
const keys: string[] = [];
for (const key in object) { keys.push(key); if (key === "first") Reflect.deleteProperty(object, "later"); }
console.log(keys.join(","));
const keyCallbacks: (() => string)[] = [];
for (const key in { a: 1, b: 2 }) keyCallbacks.push(() => key);
console.log(keyCallbacks[0](), keyCallbacks[1]());
for (const key in null as any) console.log("wrong-null-key", key);
const target = [0];
for (target[0] of [11, 12]) { }
console.log(target[0]);
let readHead: () => number = () => 0;
for (let head of ((readHead = (): number => head), [1, 2])) console.log(head);
try { console.log(readHead()); } catch (error: any) { console.log(error.name); }
for (var value of [] as number[]) { }
console.log(value);
let emptyHead: () => number = () => 0;
for (let head of ((emptyHead = (): number => head), [] as number[])) console.log("wrong-empty", head);
try { console.log(emptyHead()); } catch (error: any) { console.log(error.name); }
