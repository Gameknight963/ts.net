export {};
function make(seed: number) {
    let value = seed;
    function named(this: any, ...values: number[]): number { value += values.length; return value; }
    return { named, arrow: () => ++value };
}
const first = make(1), second = make(10);
console.log(first.named !== second.named, first.named.prototype !== second.named.prototype, first.named.name, first.named.length);
(first.named as any).extra = 7;
console.log((second.named as any).extra, first.named(), first.arrow(), second.arrow(), second.named(1, 2));
function methods(parent: object, value: number) {
    return { __proto__: parent, value, read() { return super.read() + this.value; } };
}
const left = methods({ read() { return 2; } }, 3), right = methods({ read() { return 4; } }, 5);
console.log(left.read(), right.read(), left.read.call(right));
class Item { constructor(public value: number) {} read = () => this.value; }
const a = new Item(6), b = new Item(8); console.log(a.read(), b.read(), a.read !== b.read);
const captured: (() => unknown)[] = [];
for (let i = 0; i < 3; i++) {
    try { throw i; } catch (error) { captured.push(() => error); }
    finally { captured.push(() => i); }
}
console.log(captured.map(read => read()).join("|"));
async function later(value: number): Promise<() => number> { await 0; return () => value; }
Promise.all([later(9), later(11)]).then(([left, right]) => console.log(left(), right(), left !== right));
