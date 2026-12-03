export {};
function createNumericMap(count: number): Map<number, number> {
    const result = new Map<number, number>();
    for (let i = 0; i < count; i++) result.set(i, i + 1);
    return result;
}
function visitNumericMap(input: Map<number, number>): number {
    let total = 0;
    input.forEach((value, key) => { total += value + key; });
    return total;
}
export function visitNumericMapChecked(input: Map<number, number>): number {
    let total = 0;
    try {input.forEach((value, key) => {total += value + key;});}
    catch {return total;}
    return total;
}
export function createNumericSet(count: number): Set<number> {
    const result = new Set<number>();
    for (let i = 0; i < count; i++) result.add(i);
    return result;
}
export function visitNumericSetChecked(input: Set<number>): number {
    let total = 0;
    try {input.forEach((value, key) => {total += value + key;});}
    catch {return total;}
    return total;
}
console.log('numeric helpers', visitNumericMap(createNumericMap(4)));
const sparseNumericMap = createNumericMap(2050);
sparseNumericMap.delete(1024);
console.log('numeric hole at block boundary', visitNumericMap(sparseNumericMap));
sparseNumericMap.clear();
sparseNumericMap.set(9, 10);
sparseNumericMap.set(2, 3);
console.log('numeric after clear', visitNumericMap(sparseNumericMap));
const map = new Map<number, number>();
for (let i = 0; i < 100; i++) map.set(i, i + 1);
const seen: string[] = [];
map.forEach((value, key) => {
    seen.push(key + ':' + value);
    if (key === 0) {
        for (let i = 1; i <= 90; i++) map.delete(i);
        map.set(95, 500);
        map.set(101, 102);
    }
});
console.log('compact map', seen.join(','));
const set = new Set<number>();
for (let i = 0; i < 100; i++) set.add(i);
let setSum = 0;
set.forEach((value, key) => {
    setSum += value + key;
    if (key === 0) {
        for (let i = 1; i <= 90; i++) set.delete(i);
        set.add(101);
    }
});
console.log('compact set', setSum);
const cleared = new Map([[0, 1], [1, 2], [2, 3]]);
let clearSum = 0;
cleared.forEach((value, key) => {
    clearSum += value + key;
    if (key === 0) { cleared.clear(); cleared.set(3, 4); cleared.set(4, 5); }
});
console.log('clear', clearSum);
const nested = new Map<number, number>();
for (let i = 0; i < 100; i++) nested.set(i, i);
let nestedSum = 0;
nested.forEach((value, key) => {
    nestedSum += value;
    if (key === 0) nested.forEach((v, k) => { if (k < 95) nested.delete(k); });
});
console.log('nested', nestedSum);
const mixed = new Map<string | number, number | string>([[1, 2], ['a', 'text'], [3, 4]]);
const mixedSeen: string[] = [];
mixed.forEach((value, key) => { mixedSeen.push(key + ':' + value); });
console.log('mixed', mixedSeen.join(','));
const special = new Map<number, number>([[-0, -0], [NaN, Infinity]]);
special.forEach((value, key) => console.log('special', Object.is(key, -0), Object.is(value, -0), key, value));
function putGeneric(target: Map<any, any>, key: any, value: any): void {target.set(key, value);}
const genericSpecial = new Map<number, number>();
putGeneric(genericSpecial, -0, -0);
putGeneric(genericSpecial, NaN, NaN);
genericSpecial.forEach((value, key) => console.log('generic special', Object.is(key, -0), Object.is(value, -0), Object.is(value, key)));
new Set<number>([-0, NaN, Infinity]).forEach((value, key) =>
    console.log('shared set', Object.is(value, key), Object.is(value, -0), Number.isNaN(value)));
try { map.forEach(() => { throw new Error('stop'); }); }
catch (e) { console.log('exception', (e as Error).message); }
let after = 0;
map.forEach((value, key) => { after += value + key; });
console.log('after exception', after);
