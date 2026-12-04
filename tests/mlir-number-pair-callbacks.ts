export {};

const add = (first: number, second: number): number => first + second;
const subtract = (first: number, second: number): number => first - second;
const numbers = new Float64Array([8, 3, 2]);
console.log(numbers.reduce(add), numbers.reduceRight(subtract));
console.log(numbers.reduce(add, undefined as unknown as number));
console.log(new Float64Array([7]).reduce(add), new Float64Array().reduce(add, -0));
console.log(Number.isNaN(new Float64Array([NaN, 1]).reduce(add)));
console.log(Object.is(new Float64Array([-0, -0]).reduce(add), -0));
console.log(new BigInt64Array([4n, 8n]).reduce((first, second) => first + second) === 12n);

const nullable = (first: number, second: number): number | undefined =>
    second === 2 ? undefined : first + second;
console.log(numbers.reduce(nullable as typeof add, 0));
type NumericPredicate = (value: number, index: number) => boolean;
const predicate = subtract as unknown as NumericPredicate;
console.log(numbers.every(predicate), numbers.some(predicate), numbers.find(predicate));
console.log(numbers.findIndex(predicate), [8, 3, 2].toSorted(subtract).join(','));
const sparse = [8, 3, 2];
Reflect.deleteProperty(sparse, 1);
console.log(sparse.map(subtract).join(','), sparse.filter(subtract).join(','), sparse.reduce(add, 0));

const detachable = new ArrayBuffer(24);
const detached = new Float64Array(detachable);
detached.set([4, 5, 6]);
console.log(detached.reduce((first: number, second: number): number => {
    if (second === 4) detachable.transfer();
    return first + (second === undefined ? 20 : second);
}, 0));
const resizable = new ArrayBuffer(24, { maxByteLength: 48 });
const resized = new Float64Array(resizable);
resized.set([4, 5, 6]);
console.log(resized.reduceRight((first: number, second: number): number => {
    if (second === 6) resizable.resize(8);
    return first + (second === undefined ? 20 : second);
}, 0));

function observesArguments(first: number, second: number): number {
    return first + second + arguments.length;
}
function observesReceiver(this: { offset: number }, first: number, second: number): number {
    return first + second - this.offset;
}
function defaults(first: number, second: number = 11): number {
    return first + second;
}
console.log(numbers.reduce(observesArguments, 0));
console.log(numbers.find(observesReceiver as unknown as NumericPredicate, { offset: 8 }));
console.log(defaults(3));
const bound = add.bind({ ignored: true }, 10);
console.log(numbers.reduce(bound, 0));
const intercepted = new Proxy(add, {
    apply(target, receiver, args) {
        return Reflect.apply(target, receiver, args) + args.length;
    }
});
console.log(numbers.reduce(intercepted, 0));

let visited = 0;
const visit = (value: number, key: number): number => visited += value + key;
new Set([4, 5]).forEach(visit);
console.log(visited);

function offsetBy(offset: number) {
    return (first: number, second: number): number => first + second + offset;
}
console.log(numbers.reduce(offsetBy(3), 0), numbers.reduce(offsetBy(5), 0));
function ordinary(first: number, second: number): number { return first + second; }
const constructed = Reflect.construct(ordinary, [2, 3]);
console.log(Object.getPrototypeOf(constructed) === ordinary.prototype, ordinary.name, ordinary.length);

function fail(first: number, second: number): number {
    throw new Error(String(first + second));
}
try { numbers.reduce(fail, 0); }
catch (error) {
    const stack = ((error as Error).stack ?? '').replace(/:line (\d+)/g, ':$1');
    console.log((error as Error).message, stack.includes('mlir-number-pair-callbacks.ts:74'));
}
