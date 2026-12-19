export {};
function make(value: number) { return () => ++value; }
const a = make(1), b = make(10);
console.log(a(), a(), b());
const general: any = a; console.log(general(), general.call(null), general.apply(null, []));
const bound = a.bind(null); console.log(bound(), bound?.());
const proxy = new Proxy(a, { apply(target, receiver, args) { console.log("apply", args.length); return Reflect.apply(target, receiver, args); } });
console.log(proxy(), proxy?.());
let reads = 0;
const object = { value: 7, get read() { reads++; return function(this: any): number { return this.value; }; } };
console.log(object.read(), reads, object.read.call({ value: 9 }), reads);
function methods(value: number) {
    return { __proto__: { read(this: any): number { return this.value; } }, value, read(): number { return super.read() + 1; } };
}
const method = methods(4); console.log(method.read(), method.read.call({ value: 20 }));
class Base { value = 12; read(): number { return this.value; } }
class Derived extends Base { read(): number { return super.read() + 2; } }
console.log(new Derived().read());
let propertyReads = 0;
const properties = new Proxy({ length: 5, value: 8 }, {
    get(target, key, receiver) { propertyReads++; return Reflect.get(target, key, receiver); }
});
console.log(properties.length, properties.value, propertyReads);
const getter = { value: 11, get number(): number { propertyReads++; return this.value; } };
console.log(getter.number, propertyReads);
let defaults = 0;
function args(value = ++defaults, ...rest: number[]): number { return value + arguments.length + rest.length; }
const callback: () => number = args;
console.log(callback(), callback(), args(undefined), args(4, 5));
const recursive = function self(value = 4): number { return value === 0 ? 0 : self(value - 1) + value; };
console.log(recursive(), recursive(2));
const recursiveArguments = function self(value = 3): number {
    return value === 0 ? arguments.length : self(value - 1) + value;
};
console.log(recursiveArguments(), recursiveArguments(2));
function missing(): number { return undefined as unknown as number; }
const optional = missing; console.log(optional(), optional?.(), (optional as any)());
const callbacks: (() => number)[] = [a, b, proxy, bound];
console.log(callbacks.map(read => read()).join("|"));
async function later(): Promise<number> { const read = method.read; await 0; return read.call({ value: 30 }); }
later().then(value => console.log(value));

function frameAdd(base: number) { return (index: number) => base + index; }
const frameRead = frameAdd(2);
const anotherFrameRead = frameAdd(20);
const missingFrameRead = frameAdd(undefined as unknown as number);
function sumFrame(count: number): number {
    let total = 0;
    for (let i = 0; i < count; i++) total += frameRead(i);
    return total;
}
function sumAnotherFrame(count: number): number {
    let total = 0;
    for (let i = 0; i < count; i++) total += anotherFrameRead(i);
    return total;
}
function sumMissingFrame(count: number): number {
    let total = 0;
    for (let i = 0; i < count; i++) total += missingFrameRead(i);
    return total;
}
console.log(sumFrame(0), sumFrame(4), sumAnotherFrame(4), sumMissingFrame(0), sumMissingFrame(2));

function frameCounter(base: number) { return (index: number) => ++base + index; }
const changingFrame = frameCounter(10);
function sumChangingFrame(count: number): number {
    let total = 0;
    for (let i = 0; i < count; i++) total += changingFrame(i);
    return total;
}
console.log(sumChangingFrame(0), sumChangingFrame(3), sumChangingFrame(3));

function adjust(value: number, by: number): number {
    if (value > 10) return value + by;
    return value - by;
}
function echo(value: number): number { return value; }
const empty: number[] = [];
const callAdjust: any = adjust;
console.log(adjust(13, 2), adjust(7, 2), Object.is(adjust(-0, 0), -0));
console.log(echo(empty[0]), adjust(empty[0], 2), adjust(13, empty[0]), adjust(NaN, 2));
console.log(callAdjust(13), callAdjust());
