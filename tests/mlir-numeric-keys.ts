export {};
const keys = [-0, NaN, Infinity, -Infinity, 1.5, 4294967295, 9007199254740991];
const values: any = {};
for (const key of keys) values[key] = String(key);
for (const key of keys) console.log(values[key]);
values.undefined = "missing key";
const missing = undefined as unknown as number;
console.log(values[missing]);

const prototype: any = Object.create(Array.prototype);
Object.defineProperty(prototype, "1", { get() { console.log("inherited getter"); return 17; } });
const array: any[] = [4, , 8]; Object.setPrototypeOf(array, prototype);
for (let index = 0; index < 4; index++) console.log(array[index]);
const typed: any = new Float64Array([3, 6]);
for (const key of [0, -0, 1, 1.5, NaN, Infinity, -1]) console.log(typed[key]);
const text = "abc";
for (const key of [0, -0, 2, 3, 1.5, NaN]) console.log(text[key]);

const target: any = { 0() { return this === proxy; }, undefined: "missing" };
const proxy: any = new Proxy(target, {
    get(object, key, receiver) { console.log("get", String(key)); return Reflect.get(object, key, receiver); }
});
const zero = 0;
console.log(proxy[zero](), proxy[missing], proxy?.[zero]?.());
let receiverReads = 0, keyReads = 0;
function receiver() { receiverReads++; return proxy; }
function key(): number { keyReads++; return 0; }
console.log(receiver()[key()](), receiverReads, keyReads);

const updates: any = { 0: 2 };
console.log(updates[zero]++, updates[zero] += 3, updates[zero]);
let coercions = 0;
const objectKey: any = { [Symbol.toPrimitive]() { coercions++; return 0; } };
console.log(updates[objectKey] += 4, coercions);
const symbol = Symbol("key"); updates[symbol] = 12; console.log(updates[symbol]);
for (const receiver of [null, undefined]) {
    try { console.log((receiver as any)[zero]); } catch { console.log("nullish read failed"); }
    console.log((receiver as any)?.[zero]);
}
