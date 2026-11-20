export {};
function identity(value: number): number { return value; }
function arithmetic(value: number, index: number): number { return -(value * 2) + index / 2; }
const values = [0, -0, 2, NaN, Infinity, -Infinity];
console.log('one', values.map(identity).join(','), Object.is(values.map(identity)[1], -0));
console.log('two', values.map(arithmetic).join(','));
console.log('calls', identity(undefined as any), arithmetic(2, undefined as any));
const missing = [1, undefined as any, 3];
console.log('undefined', missing.map(identity).join(','), missing.map(identity)[1] === undefined);
const sparse = [1, 2, 3];
delete sparse[1];
const result = sparse.map(identity);
console.log('holes', result.length, Object.keys(result).join(','));
const getters = [1, 2, 3];
let reads = 0;
Object.defineProperty(getters, '1', {get() {reads++; getters[2] = 30; return 20;}, configurable: true});
console.log('getters', getters.map(arithmetic).join(','), reads);
const inherited = [1, 2, 3];
delete inherited[1];
const prototype = Object.create(Array.prototype);
Object.defineProperty(prototype, '1', {get() {return 20;}, configurable: true});
Object.setPrototypeOf(inherited, prototype);
console.log('inherited', inherited.map(identity).join(','));
let offset = 1;
const captured = (v: number): number => v + offset;
console.log('capture', [1, 2].map(captured).join(','));
offset = 10;
console.log('capture changed', [1, 2].map(captured).join(','));
console.log('defaults', missing.map((v = 7) => v * 2).join(','));
console.log('rest', [1, 2].map((...args: any[]) => args.length).join(','));
const speciesSource = [1, 2, 3];
class Custom extends Array<number> {
    constructor(length: number) { super(length); speciesSource[1] = 40; }
}
(speciesSource as any).constructor = {[Symbol.species]: Custom};
const custom = speciesSource.map(arithmetic);
console.log('species', custom instanceof Custom, custom.join(','));
const tagged = [1, 2, 3].map((v: number, i: number, a: number[]) => a[i] + i);
console.log('tagged', tagged.map(identity).join(','));
