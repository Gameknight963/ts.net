export {};

const twice = (value: number): number => value * 2;
const identity = (value: number): number => value;
const input = [1, -0, NaN, Infinity];
const mapped = input.map(twice);
console.log(mapped.join(','), Object.is(mapped[1], -0), Number.isNaN(mapped[2]));
console.log(input.map(identity).join(','), input.reduce(twice, 1));
console.log(input.filter(twice).join(','));
console.log([3, 1, 2].toSorted((_value: number): number => 0).join(','));

const mutated = [1, 2, 3, 4];
const mutate = (value: number): number => {
    if (value === 1) {
        mutated[1] = 7;
        Reflect.deleteProperty(mutated, 2);
    }
    return value * 2;
};
const after = mutated.map(mutate);
console.log(after.join(','), Object.hasOwn(after, '2'));

const missing = (value: number): number | undefined => value === 2 ? undefined : value * 2;
const optional = [1, 2, 3].map(missing);
console.log(optional.join(','), Object.hasOwn(optional, '1'), optional[1] === undefined);

function countArguments(value: number): number { return value + arguments.length; }
function multiplier(this: { factor: number }, value: number): number { return value * this.factor; }
function fallback(value: number = 5): number { return value * 2; }
const intercept = new Proxy(twice, {
    apply(target, receiver, args) { return Reflect.apply(target, receiver, args) + args.length; }
});
console.log([2, 3].map(countArguments).join(','), [2, 3].map(multiplier, { factor: 5 }).join(','));
console.log([undefined, 3].map(fallback).join(','), [2, 3].map(intercept).join(','));

let collected = 0;
const visit = (value: number): number => collected += value;
new Set([2, 3]).forEach(visit);
new Map([[100, 4], [200, 6]]).forEach(visit);
const typed = new Float64Array([0, 1, 2, 3]);
const predicate = twice as unknown as (value: number) => boolean;
console.log(typed.reduce(twice, 1), typed.find(predicate), typed.every(predicate), collected);
