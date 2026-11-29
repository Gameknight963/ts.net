export {};
const events: string[] = [];
const values: any = { n: 2, m: 10 };
let stage = 0;
const key: any = { [Symbol.toPrimitive]() { events.push("coerce"); return stage ? "m" : "n"; } };
function receiver(): any { events.push("receiver"); return values; }
function index(): any { events.push("key"); return key; }
function right(): number { events.push("right"); stage = 1; return 5; }
console.log(receiver()[index()] += right(), values.n, values.m, events.join(","));
const missing = undefined as unknown as number;
values.n = missing;
console.log(values.n, values.n = -0, Object.is(values.n, -0), values.n = NaN, Number.isNaN(values.n));
const symbol = Symbol("number"); values[symbol] = 17; console.log(values[symbol]);
let absent!: string; values[absent] = 19; console.log(values.undefined);
let stored = 3;
const accessor = { get n(): number { events.push("get"); return stored; }, set n(value: number) { events.push("set"); stored = value; } };
console.log(accessor.n++, accessor.n += 4, accessor.n ||= 9, stored, events.join(","));
const proxy = new Proxy({ n: 1 }, { set(target, name, value, receiver) { events.push("proxy"); return Reflect.set(target, name, value, receiver); } });
console.log(proxy.n = 23, proxy.n, events.join(","));
const prototype = { set n(value: number) { events.push("inherited" + value); } };
const child = Object.create(prototype); child.n = 29; console.log(Object.hasOwn(child, "n"), events.join(","));
const frozen = Object.freeze({ n: 7 });
try { (frozen as any).n = 31; } catch (error) { console.log("frozen", (error as Error).name, frozen.n); }
Object.defineProperty(values, "n", { value: 11, writable: false });
try { values.n = 37; } catch (error) { console.log("readonly", (error as Error).name, values.n); }
const array: any[] = [1]; array[0] = 41; array[2] = missing; array.length = 4; console.log(array.join(","), array.length);
const typed = new Float64Array(2); typed[0] = -0; typed[1] = missing; console.log(Object.is(typed[0], -0), Number.isNaN(typed[1]));
class Point {
    value = 43;
    static count = 47;
    constructor(value: number) { this.value = value; }
    set(value: number): number { return this.value = value; }
}
const point = new Point(53);
console.log(point.value, point.set(59), point.value, Point.count);
delete (point as any).value; (point as any).value = 61; console.log(point.value);
Object.defineProperty(point, "value", { get() { return stored; }, set(value: number) { stored = value + 1; }, configurable: true });
point.value = 67; console.log(point.value, stored);
const changed = new Point(1);
(changed as any).value = "changed"; console.log((changed as any).value);
(changed as any).value = 69; console.log(changed.value);
class Defined { n = 71; }
Object.setPrototypeOf(Defined.prototype, prototype);
const defined = new Defined(); console.log(Object.hasOwn(defined, "n"), defined.n, events.join(","));
class Base { get n(): number { return stored; } set n(value: number) { stored = value; } }
class Derived extends Base { write(value: number): number { return super.n = value; } }
console.log(new Derived().write(73), stored);
class Private { #n = 79; write(value: number): number { return this.#n = value; } read(): number { return this.#n; } }
const hidden = new Private(); console.log(hidden.write(83), hidden.read());
