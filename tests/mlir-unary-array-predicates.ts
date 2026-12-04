export {};

const positive = (value: number): boolean => value > 0;
const values = [-0, NaN, 2, 4, undefined as unknown as number];
console.log(values.filter(positive).join(','), values.every(positive), values.some(positive));
console.log(values.find(positive), values.findLast(positive), values.findIndex(positive));
console.log(values.map(positive).join(','), typeof values.map(positive)[2]);

const source = [1, 2, 3, 4];
let reads = 0;
const mutates = (value: number): boolean => {
    if (value === 1) {
        source[1] = 10;
        Object.defineProperty(source, '2', { get() { reads++; return 30; }, configurable: true });
    }
    return value > 4;
};
console.log(source.filter(mutates).join(','), reads);

const truthy = { valueOf(): never { throw new Error('truthiness must not coerce an object'); } };
const marker = (value: number) => value > 0 ? truthy : undefined;
const mapped = [0, 1].map(marker);
console.log(mapped[0] === undefined, mapped[1] === truthy, [0, 1].filter(marker).join(','));
const maybe = (value: number): boolean | undefined => value > 1 ? true : undefined;
console.log([1, 2].map(maybe).join(','), [1, 2].filter(maybe).join(','));
const label = (value: number): string => value > 0 ? 'yes' : '';
console.log([0, 1].map(label).join(','), [0, 1].filter(label).join(','));

function withReceiver(this: { threshold: number }, value: number): boolean { return value > this.threshold; }
function withArguments(value: number): boolean { return arguments.length === 3 && value > 1; }
const defaulted = (value: number = 7): boolean => value > 4;
console.log([1, 2].filter(withReceiver, { threshold: 1 }).join(','), [1, 2].filter(withArguments).join(','));
console.log([undefined, 2].map(defaulted).join(','));

const buffer = new ArrayBuffer(24);
const typed = new Float64Array(buffer);
typed.set([1, 2, 3]);
const detach = (value: number): boolean => {
    if (value === 1) buffer.transfer();
    return value === undefined;
};
console.log(typed.findIndex(detach));

let coerced = false;
const compare = (_value: number) => ({ valueOf() { coerced = true; return 0; } });
const sorted = [2, 1].toSorted(compare as unknown as (a: number, b: number) => number);
console.log(sorted.join(','), coerced);
