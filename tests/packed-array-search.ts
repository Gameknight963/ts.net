export {};
function create(count: number): number[] {
    const values: number[] = [];
    for (let i = 0; i < count; i++) values.push(i);
    return values.map(value => value);
}
const values = create(8);
for (const start of [-Infinity, -9, -3, -0.5, 0, 1.5, 4, 8, Infinity, NaN])
    for (const value of [-1, 0, 3, 7, 8, NaN]) console.log('search', start, value, values.indexOf(value, start), values.includes(value, start));
const anyValues: any = values;
console.log('types', anyValues.indexOf('3'), anyValues.includes(true), anyValues.indexOf(null), anyValues.includes(), anyValues.indexOf());
const special = [-0, NaN, Infinity, -Infinity].map(value => value);
console.log('special', special.indexOf(0), special.indexOf(-0), special.indexOf(NaN), special.includes(NaN), special.indexOf(Infinity));
const changed: (number | string)[] = create(8);
const changeStart = {valueOf(): number {changed[3] = 'needle'; return 0;}};
console.log('coercion type', changed.indexOf('needle', changeStart as any));
for (const includes of [false, true]) {
    const shrunk = create(8);
    const start = {valueOf(): number {shrunk.length = 2; return 0;}};
    console.log('shrink', includes, includes ? (shrunk.includes as any)(undefined, start) : (shrunk.indexOf as any)(undefined, start));
}
const grown = create(8);
const growStart = {valueOf(): number {grown.push(8, 9, 10); return 0;}};
console.log('grow', grown.indexOf(9, growStart as any), grown.length);
let reads = 0;
const getter = create(8);
Object.defineProperty(getter, '3', {get() {reads++; return 3;}, configurable: true});
console.log('getter NaN', getter.indexOf(NaN), reads, getter.includes(NaN), reads);
const holes = create(8); delete holes[2];
console.log('holes', (holes.indexOf as any)(undefined), (holes.includes as any)(undefined));
const inherited = create(8); delete inherited[2];
const prototype = Object.create(Array.prototype);
Object.defineProperty(prototype, '2', {get() {return 20;}});
Object.setPrototypeOf(inherited, prototype);
console.log('inherited', inherited.indexOf(20), inherited.includes(20));
const missing: (number | undefined)[] = create(8); missing[2] = undefined;
console.log('undefined', missing.indexOf(undefined), missing.includes(undefined));
const token = {name: 'token'};
const references: (number | object)[] = create(8); references[2] = token;
console.log('identity', references.indexOf(token), references.includes({name: 'token'}));
const empty = create(0);
const failStart = {valueOf(): number {throw new Error('converted');}};
console.log('empty', empty.indexOf(1, failStart as any), empty.includes(NaN, failStart as any));
try { values.indexOf(1, failStart as any); } catch (error) { console.log('throws', (error as Error).message); }
const large = create(10000);
console.log('large', large.indexOf(9999), large.indexOf(9999, 9999), large.indexOf(9999, 10000));
