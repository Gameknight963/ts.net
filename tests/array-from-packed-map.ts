export {};
function makePackedSource(count: number): number[] {
    const input: number[] = [];
    for (let i = 0; i < count; i++) input.push(i);
    return input.map(value => value);
}
function copyPackedSource(input: number[]): number[] { return Array.from(input); }
function incrementPackedSource(input: number[]): void { for (let i = 0; i < input.length; i++) input[i] += 1; }
console.log('ordinary', copyPackedSource(makePackedSource(4)).join(','));
const source = makePackedSource(4);
const first = Array.from(source);
first[0] = 100;
console.log('copy independent', source[0], Array.from(source)[0]);
source[1] = 20; source.push(40);
console.log('source writes', Array.from(source).join(','));
console.log('old snapshot', first[1]);
incrementPackedSource(source);
console.log('loop writes', Array.from(source).join(','));
const special = [-0, NaN, Infinity, -Infinity].map(value => value);
const specialCopy = Array.from(special);
console.log('special', Object.is(specialCopy[0], -0), Number.isNaN(specialCopy[1]), specialCopy[2], specialCopy[3]);
const holes = makePackedSource(4);
delete holes[1];
const holeCopy = Array.from(holes);
console.log('holes', Object.keys(holeCopy).join(','), holeCopy[1] === undefined);
const getter = makePackedSource(4);
Object.defineProperty(getter, '1', {get() {getter[2] = 30; return 20;}, configurable: true});
console.log('getter', Array.from(getter).join(','));
const custom = makePackedSource(4);
custom[Symbol.iterator] = function*(): Generator<number, undefined, unknown> { yield 9; yield 8; return undefined; };
console.log('custom iterator', Array.from(custom).join(','));
const ctorSource = makePackedSource(4);
class Custom extends Array<number> { constructor() { super(); ctorSource[1] = 50; } }
const constructed = (Array.from as any).call(Custom, ctorSource);
console.log('constructor', constructed instanceof Custom, constructed.join(','));
const mapped = Array.from(makePackedSource(4), value => value + 1);
console.log('mapping', mapped.join(','));
const empty = makePackedSource(0);
console.log('empty', Array.from(empty).length, Array.from(empty) === Array.from(empty));
const shrunk = makePackedSource(64);
shrunk.length = 4;
console.log('capacity', Array.from(shrunk).join(','));
const iteratorPrototype = Object.getPrototypeOf([][Symbol.iterator]());
const originalNext = iteratorPrototype.next;
iteratorPrototype.next = function(this: any): any {
    const result = originalNext.call(this);
    if (!result.done) result.value += 10;
    return result;
};
try { console.log('custom next', Array.from(makePackedSource(4)).join(',')); }
finally { iteratorPrototype.next = originalNext; }
