export {};
function make(value = "start") { return { read: () => value, write: (next: string) => { value = next; } }; }
const pair = make(); console.log(pair.read()); pair.write("changed"); console.log(pair.read());
const absent: string[] = [];
const value = absent[99] + 1;
const read = () => value;
const result: any = read();
console.log(typeof result, result !== result);
function makeAny(value: any) { return () => ++value; }
const counter = makeAny("4"); console.log(counter(), counter());
