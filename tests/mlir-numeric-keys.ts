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

function signedIndex(array: any, key: number): any { return array[key | 0]; }
function unsignedIndex(array: any, key: number): any { return array[key >>> 0]; }
function optionalIndex(array: any, key: number | undefined): any { return array[key as number]; }
const denseKeys: any[] = [undefined, null, 'two'];
const largeKeys: any = [];
largeKeys[-2147483648] = 'int min';
largeKeys[-1] = 'negative';
largeKeys[2147483647] = 'int max';
largeKeys[4294967295] = 'unsigned';
largeKeys.undefined = 'absent';
console.log('integer keys', signedIndex(largeKeys, -2147483648), signedIndex(largeKeys, -1),
    signedIndex(largeKeys, 2147483647), unsignedIndex(largeKeys, -1), optionalIndex(largeKeys, undefined));
console.log('integer dense keys', signedIndex(denseKeys, 0) === undefined, signedIndex(denseKeys, 1) === null,
    signedIndex(denseKeys, 2), signedIndex(array, 1), signedIndex(typed, 1));
let integerReads = 0;
Object.defineProperty(denseKeys, '2', {get() {integerReads++; return 'own getter';}});
console.log('integer accessor', signedIndex(denseKeys, 2), integerReads);
console.log('integer proxy and string', signedIndex(proxy, 0) === target[0],
    signedIndex('\uD83D\uDE00', 1).charCodeAt(0));

function writeSignedIndex(array: any, key: number, value: number) { array[key | 0] = value; }
const writeTarget: number[] = [];
const writePrototype = Object.create(Array.prototype);
Object.defineProperty(writePrototype, '0', {set(value) { console.log('integer inherited setter', value); }});
Object.setPrototypeOf(writeTarget, writePrototype);
writeSignedIndex(writeTarget, 0, 11);
writeSignedIndex(writeTarget, -1, 12);
console.log('integer write properties', writeTarget.length, writeTarget[-1]);
const writeTyped = new Uint8ClampedArray(1);
writeSignedIndex(writeTyped, 0, 254.5);
writeSignedIndex(writeTyped, -1, 200);
console.log('integer clamped write', writeTyped[0], writeTyped[-1]);
try {
    writeSignedIndex(new BigInt64Array(0), -1, 12);
} catch {
    console.log('integer BigInt write failed');
}
