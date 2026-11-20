/// <reference lib="es2023.array" />
export {};
function makePackedSource(count: number): number[] {
    const values: number[] = [];
    for (let i = 0; i < count; i++) values.push(i);
    return values.map(value => value);
}
function reversePackedSource(input: number[]): number[] { return input.toReversed(); }
function replacePackedSource(input: number[]): number[] { return input.with(0, 7); }
function makeNumberSource(count: number): number[] {
    const values: number[] = [];
    for (let i = 0; i < count; i++) values.push(i);
    return values;
}
function replaceNumberSource(input: number[]): number[] { return input.with(0, 7); }
function reverseNumberSource(input: number[]): number[] { return input.toReversed(); }
function copyNumberSource(input: number[]): number[] { return Array.from(input); }
const numbers = makeNumberSource(4);
console.log('numeric storage', replaceNumberSource(numbers).join(','), numbers.join(','));
numbers[1] = 40;
console.log('numeric write', replaceNumberSource(numbers).join(','));
const numericCopy = numbers.with(0, 8);
numericCopy[2] = 100;
console.log('numeric snapshot', numbers.with(0, 9).join(','));
const large = makeNumberSource(512);
const largeReverse: (number | string)[] = reverseNumberSource(large);
largeReverse[10] = 'text';
console.log('cached reverse', reverseNumberSource(large)[10], large[501]);
large[1] = -0; large[2] = NaN;
const updatedReverse = reverseNumberSource(large);
console.log('numeric special', Object.is(updatedReverse[510], -0), Number.isNaN(updatedReverse[509]));
console.log('cache directions', copyNumberSource(large)[511], reverseNumberSource(large)[0], large.with(0, 9)[0]);
large.length = 300;
const shorter = reverseNumberSource(large);
console.log('shrink cache', shorter.length, shorter[0], Object.is(shorter[298], -0));
for (let i = 300; i < 640; i++) large.push(i);
const longer = reverseNumberSource(large);
console.log('grow cache', longer.length, longer[0], longer[639]);
console.log('old reverse', largeReverse[0], largeReverse[511]);
const numericHoles = makeNumberSource(512); delete numericHoles[7];
console.log('numeric holes', numericHoles.toReversed()[504] === undefined, Object.keys(numericHoles.toReversed()).length);
console.log('numeric empty', makeNumberSource(0).toReversed().length);
const source = makePackedSource(4);
const reversed = reversePackedSource(source), replaced = replacePackedSource(source);
console.log('copies', reversed.join(','), replaced.join(','), source.join(','));
reversed[0] = 100; replaced[0] = 200;
console.log('independent', source.join(','), source.toReversed().join(','), source.with(0, 7).join(','));
source[1] = 20;
console.log('source write', source.toReversed().join(','), source.with(0, 7).join(','));
const special = [-0, NaN, Infinity, -Infinity].map(value => value);
const specialReverse = special.toReversed();
console.log('special', specialReverse.join(','), Object.is(specialReverse[3], -0), Number.isNaN(specialReverse[2]));
console.log('negative index', special.with(-1, 7).join(','));
const skipped = makePackedSource(4);
Object.defineProperty(skipped, '1', {get() {throw new Error('must skip');}, configurable: true});
console.log('skip getter', skipped.with(1, 9).join(','));
const getter = makePackedSource(4);
Object.defineProperty(getter, '3', {get() {getter[0] = 40; return 30;}, configurable: true});
console.log('getter order', getter.toReversed().join(','));
const holes = makePackedSource(4); delete holes[1];
console.log('holes', holes.toReversed().join(','), Object.keys(holes.toReversed()).join(','));
const shrunk = makePackedSource(4);
const shrinkIndex = {valueOf(): number {shrunk.length = 1; return 1;}};
console.log('shrink', (shrunk.with as any)(shrinkIndex, 9).join(','), shrunk.length);
const changed = makePackedSource(4);
const changeIndex = {valueOf(): number {changed[2] = 40; return 1;}};
console.log('coercion write', (changed.with as any)(changeIndex, 9).join(','));
const mixed: (number | string)[] = makePackedSource(4); mixed[1] = 'text';
console.log('mixed', mixed.toReversed().join(','), mixed.with(2, 'value').join(','));
const missing: (number | undefined)[] = makePackedSource(4); missing[1] = undefined;
console.log('undefined', missing.toReversed().join(','), missing.with(2, undefined).join(','));
const frozen = Object.freeze(makePackedSource(4));
console.log('frozen', frozen.toReversed().join(','), frozen.with(0, 8).join(','));
const ignored = makePackedSource(4);
Object.defineProperty(ignored, 'constructor', {get() {throw new Error('must ignore constructor');}});
console.log('constructor ignored', ignored.toReversed().join(','), ignored.with(0, 8).join(','));
console.log('empty', makePackedSource(0).toReversed().length);
for (const index of [4, -5, Infinity, -Infinity]) {
    try { source.with(index, 7); console.log('unexpected range'); }
    catch (error) { console.log('range', (error as Error).name); }
}
