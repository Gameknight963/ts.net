export {};

function countKeys(value: {alpha: number | undefined; beta: number}, length: number): number {
    let total = 0;
    for (let i = 0; i < length; i++) total += Object.keys(value).length;
    return total;
}

const plain = {alpha: undefined as number | undefined, beta: 2};
console.log(countKeys(plain, 4), countKeys(plain, 2.5), countKeys(plain, NaN));
Object.defineProperty(plain, "alpha", {enumerable: false});
console.log(countKeys(plain, 3));
Object.defineProperty(plain, "alpha", {enumerable: true});
const symbol = Symbol("hidden");
const symbolRecord = {alpha: 1, beta: 2, [symbol]: 3};
console.log(countKeys(symbolRecord, 3));

const events: number[] = [];
const proxy = new Proxy(plain, {
    ownKeys(target) { events.push(1); return Reflect.ownKeys(target); },
    getOwnPropertyDescriptor(target, key) {
        events.push(key === "alpha" ? 2 : 3);
        return Reflect.getOwnPropertyDescriptor(target, key);
    }
});
console.log(countKeys(proxy, 2), events.join(","));

const descriptor = Object.getOwnPropertyDescriptor(Object, "keys")!;
const originalKeys = Object.keys;
const untouched = {alpha: 4, beta: 9};
let lookups = 0;
Object.defineProperty(Object, "keys", {
    configurable: true,
    get() { lookups++; return originalKeys; }
});
console.log(countKeys(untouched, 0), lookups);
console.log(countKeys(untouched, 3), lookups);
Object.defineProperty(Object, "keys", {
    configurable: true,
    value: function (this: typeof Object) { return this === Object ? ["replacement"] : []; }
});
console.log(countKeys(untouched, 3));
Object.defineProperty(Object, "keys", descriptor);

delete (Object as any).keys;
const previousPrototype = Object.getPrototypeOf(Object);
Object.setPrototypeOf(Object, {keys: originalKeys});
console.log(countKeys(untouched, 3));
Object.setPrototypeOf(Object, previousPrototype);
Object.defineProperty(Object, "keys", descriptor);

function changingCount(): number {
    const value = {alpha: 1, beta: 2};
    let total = 0;
    for (let i = 0; i < 3; i++) {
        total += Object.keys(value).length;
        if (i === 0) (value as any).gamma = 3;
    }
    return total;
}
console.log(changingCount());
