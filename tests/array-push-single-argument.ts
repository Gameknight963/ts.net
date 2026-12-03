export {};
const push: any = Array.prototype.push;
const item = { value: 7 };
const values: any[] = [];
console.log("ordinary", values.push(item), values[0] === item);
console.log("arities", values.push(), values.push("a", "b"), values.length);
const spread = ["c", "d"];
console.log("spread", values.push(...spread), values.length);
const borrowed: any = { length: 0, push };
console.log("borrowed", borrowed.push(item), borrowed[0] === item, borrowed.length);
const bound = push.bind(borrowed);
console.log("bound", bound("next"), borrowed[1], borrowed.length);
const events: string[] = [];
const backing: any[] = [];
const proxy: any = new Proxy(backing, {
    get(target, key, receiver) { events.push("get:" + String(key)); return Reflect.get(target, key, receiver); },
    set(target, key, value, receiver) { events.push("set:" + String(key)); return Reflect.set(target, key, value, receiver); }
});
console.log("proxy", proxy.push(item), backing[0] === item, events.join(","));
const inherited: any[] = [];
let intercepted: any;
const prototype = Object.create(Array.prototype);
Object.defineProperty(prototype, "0", { set(value) { intercepted = value; }, configurable: true });
Object.setPrototypeOf(inherited, prototype);
console.log("setter", inherited.push(item), intercepted === item, Object.hasOwn(inherited, "0"), inherited.length);
for (const mode of ["readonly", "frozen", "sealed", "nonextensible"]) {
    const target: any[] = [];
    if (mode === "readonly") Object.defineProperty(target, "length", { writable: false });
    if (mode === "frozen") Object.freeze(target);
    if (mode === "sealed") Object.seal(target);
    if (mode === "nonextensible") Object.preventExtensions(target);
    let failed = false;
    try { target.push(item); } catch { failed = true; }
    console.log(mode, failed, target.length, Object.hasOwn(target, "0"));
}
const replaced: any[] = [];
function replace(): any {
    replaced.push = function(value: any): number { return value.value + 100; };
    return item;
}
console.log("capture", replaced.push(replace()), replaced[0] === item, replaced.push(item));
const accessor: any[] = [];
let reads = 0;
Object.defineProperty(accessor, "push", { get() { reads++; return push; } });
console.log("accessor", accessor.push(item), reads, accessor[0] === item);
for (const receiver of [null, undefined, "abc", { length: 9007199254740991 }]) {
    let failed = false;
    try { push.call(receiver, item); } catch { failed = true; }
    console.log("invalid", failed);
}
// Other methods on ArrayMethod retain their existing single-argument behavior.
console.log("other", [1, 2, 3].slice(1).join(","), [1, 2, 3].indexOf(2), [1, 2, 3].includes(2));

const numericResult: { value: number }[] = [];
let typedReads = 0;
function changePush(): { value: number } {
    typedReads++;
    numericResult.push = function(value: { value: number }): number { return value.value + 200; };
    return item;
}
const originalLength: number = numericResult.push(changePush());
const customResult: number = numericResult.push(item);
console.log("typed result", originalLength, customResult, typedReads, numericResult[0] === item, numericResult.length);

const typedProxy: { value: number }[] = proxy;
const proxyLength: number = typedProxy.push(item);
console.log("typed proxy length", proxyLength, backing[1] === item);
