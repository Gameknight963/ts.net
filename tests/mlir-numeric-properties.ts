export {};
const events: string[] = [];
const values: Record<string, number> = { n: 3, m: 10, undefined: 17, "": 23, NaN: 29 };
console.log(values.n, values["n"], values["n" + ""]);
let absent!: string;
console.log(values[absent], values[absent + 1]);
absent = "n";
console.log(values[absent]);
values.n += 4;
console.log(values.n++, values.n);
let stage = 0;
const key: any = { [Symbol.toPrimitive]() { events.push("key"); return stage === 0 ? "n" : "m"; } };
function right(): number { events.push("right"); stage = 1; return 5; }
values[key] += right();
console.log(values.n, values.m, events.join(","));
function primitive(): string { events.push("primitive"); return "n"; }
console.log(values[primitive()], events.join(","));
try {
    const receiver: Record<string, number> = null as any;
    console.log(receiver[primitive()]);
} catch (error) { console.log(error instanceof TypeError, events.join(",")); }
let stored = 2;
const accessor = { get n(): number { events.push("get"); return stored; }, set n(value: number) { events.push("set"); stored = value; } };
accessor.n += 6;
console.log(stored, accessor.n, events.join(","));
const proxy = new Proxy({ n: 11 }, { get(target, name, receiver) {
    events.push("proxy"); return Reflect.get(target, name, receiver);
} });
console.log(proxy.n, events.join(","));
const missing = {} as Record<string, number>;
console.log(missing.n, typeof missing.n);
const view = new Float64Array([1, 2]);
Object.defineProperty(view, "length", { get() { events.push("length"); return 5; } });
console.log(view.length, view.byteLength, view[0], events.join(","));
class Base { get n(): number { return 13; } }
class Derived extends Base { read(): number { return super.n; } }
class Private { #n = 19; read(): number { return this.#n; } }
console.log(new Derived().read(), new Private().read(), Number.isFinite(values.n));
