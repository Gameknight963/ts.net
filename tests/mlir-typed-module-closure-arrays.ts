export {};

function read(index: number): number { return callbacks[index](); }
function size(): number { return callbacks.length; }
function sum(initial: number): number {
    let result = initial;
    for (let i = 0; i < callbacks.length; i++) result += callbacks[i]();
    return result;
}
function key(index: number): number {
    console.log("index", index);
    return index;
}
function lookup(index: number): number { return callbacks[key(index)](); }

try { lookup(0); } catch { console.log("before initialization"); }
const callbacks: (() => number)[] = [];
console.log(size(), 1 / sum(-0));

for (let i = 0; i < 4; i++) callbacks.push(() => i * 2);
console.log(size(), read(0), read(3), sum(10));
console.log(callbacks.push(() => -0, () => 0 / 0), 1 / read(4), read(5));
try { lookup(1.5); } catch { console.log("fractional"); }
try { lookup(-1); } catch { console.log("missing"); }
