export {};
class Box {
    value: any = {count: 1};
    items = [2, 3];
    callback = function(n: number): number {return n + 1;};
    other: any = null;
}
const box = new Box(), separate = new Box();
console.log('initial', box.value.count, box.items.join(','), box.callback(4), box.callback.name,
    box.other === null, Object.hasOwn(box, 'other'), box.value !== separate.value);
for (const value of [undefined, null, {x: 2}, [4], () => 5, new Map([['a', 6]]), 7n, Symbol('key')]) {
    box.other = value;
    console.log('reference', typeof value, box.other === value, Object.hasOwn(box, 'other'));
}
box.other = box;
box.value = box.items;
console.log('identity', box.other === box, box.value === box.items, Object.keys(box).join(','));
box.items.push(8);
console.log('array', box.value.join(','));
box.other = undefined;
console.log('undefined', box.other === undefined, Object.hasOwn(box, 'other'));
box.other = null;
console.log('null', box.other === null, Object.hasOwn(box, 'other'));
box.other = 12;
box.other += 3;
console.log('number fallback', box.other, box.items.join(','), box.callback(5), Object.keys(box).join(','));
const descriptor: any = new Box();
let reads = 0;
Object.defineProperty(descriptor, 'value', {get() {reads++; return {count: 9};}, enumerable: false});
console.log('descriptor', descriptor.value.count, reads, Object.keys(descriptor).join(','));
delete descriptor.items;
descriptor.items = [10];
descriptor.extra = {tag: 1};
console.log('deletion', descriptor.items[0], Object.keys(descriptor).join(','), descriptor.extra.tag);
const foreign = new Box();
const receiver = {marker: {tag: 11}, value: {tag: 99}};
console.log('foreign data', Reflect.get(foreign, 'value', receiver) === foreign.value);
Object.defineProperty(foreign, 'value', {get() {return (this as any).marker;}});
console.log('foreign accessor', Reflect.get(foreign, 'value', receiver) === receiver.marker);
const inherited: any = new Box();
delete inherited.other;
Object.setPrototypeOf(inherited, {other: {tag: 12}});
console.log('prototype fallback', inherited.other.tag, Object.hasOwn(inherited, 'other'));
const frozen = Object.freeze(new Box());
try {(frozen as any).other = {x: 1};} catch(error) {console.log('frozen', error instanceof TypeError);}
console.log('frozen values', frozen.other === null, frozen.items.join(','));

class LabelRow {
    constructor(public label: string) {}
}
function writeLabels(rows: LabelRow[]): void {
    const selected = rows;
    for (let i = 0; i < selected.length; i++) selected[i].label = 'ready';
}
const firstRow = new LabelRow('first');
const middleRow = new LabelRow('middle');
const lastRow = new LabelRow('last');
const labelRows = [firstRow, firstRow, middleRow, lastRow];
Object.defineProperty(middleRow, 'label', { set(value) {
    console.log('setter sees', firstRow.label, lastRow.label, value);
    labelRows.pop();
    throw new Error('setter stopped the loop');
} });
try { writeLabels(labelRows); }
catch (error) { console.log('setter stopped', error instanceof Error, labelRows.length, lastRow.label); }
const beforeFrozen = new LabelRow('before frozen');
const frozenLabel = Object.freeze(new LabelRow('frozen label'));
try { writeLabels([beforeFrozen, frozenLabel]); }
catch (error) { console.log('frozen label', error instanceof TypeError, beforeFrozen.label, frozenLabel.label); }
function factory(seed: any) {
    return class Local {value = seed; items = [1];};
}
const A = factory({tag: 5}), B = factory({tag: 6});
console.log('owners', new A().value.tag, new B().value.tag, A !== B, new A() instanceof B);
class Alternate {label = {tag: 13};}
const alternate: any = Reflect.construct(Box, [], Alternate);
console.log('alternate prototype', alternate.value.count, alternate.callback(1), alternate instanceof Box, alternate instanceof Alternate);
class Declared {
    declare ghost: {tag: number};
    first = {tag: 1};
}
let inheritedReads = 0;
Object.defineProperty(Declared.prototype, 'ghost', {get() {inheritedReads++; return {tag: 2};}, configurable: true});
const declared = new Declared();
console.log('declared', Object.hasOwn(declared, 'ghost'), declared.ghost.tag, inheritedReads, Object.keys(declared).join(','));
class Reordered {
    first = this.initialize();
    later: any = {tag: 2};
    initialize(): any {this.later = {tag: 3}; return {tag: 1};}
}
console.log('order', Object.keys(new Reordered()).join(','));
class Large {a = {}; b = {}; c = {}; d = {}; e = {};}
console.log('large fallback', Object.keys(new Large()).join(','));
class Numeric {zero = -0; nan = NaN; inf = Infinity; missing: number | undefined;}
const numeric: any = new Numeric();
console.log('numeric boxing', Object.is(numeric.zero, -0), Number.isNaN(numeric.nan), numeric.inf === Infinity,
    numeric.missing === undefined, Object.hasOwn(numeric, 'missing'));
