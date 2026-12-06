export {};
class Ordinary {
    value = 1;
    count = 0;
    only: object | undefined = undefined;
    #private = 3;
    read() { return this.#private; }
}
const p = new Ordinary();
for (let i=0; i<40; i++) p.count += 2;
p.value = 11;
p.only = { label: "updated" };
console.log(p.value, p.count, JSON.stringify(p.only), p.read());
Object.preventExtensions(p);
p.value = 12;
console.log(p.value);
let invoked = 0;
Object.defineProperty(p, "value", { set(v) { invoked += v; }, configurable: true });
p.value = 13;
console.log(invoked);
const other = new Ordinary();
Object.defineProperty(other, "count", { writable: false });
try { other.count = 9; } catch { console.log("readonly", other.count); }
const target = new Ordinary();
const receiver = new Ordinary();
Reflect.set(target, "value", 33, receiver);
console.log(target.value, receiver.value);
class Inherited extends Ordinary {}
Object.defineProperty(Inherited.prototype, "untouched", {
    set(this: Inherited, value: number) { this.count = value; }
});
const q = new Inherited();
(q as any).untouched = 45;
console.log(q.count);
