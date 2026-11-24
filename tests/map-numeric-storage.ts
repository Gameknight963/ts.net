export {};
const map = new Map<number, number>();
for (let i = 0; i < 800; i++) map.set(i, i + 0.5);
const iterator = map.entries();
console.log('first', JSON.stringify(iterator.next().value));
for (let i = 0; i < 600; i++) map.delete(i);
map.set(900, -0);
let sum = 0, count = 0;
for (const [key, value] of iterator) {sum += key + value; count++;}
console.log('compacted', map.size, count, sum, Object.is(map.get(900), -0));
const copy = structuredClone(map);
console.log('clone', copy.size, copy.get(799), Object.is(copy.get(900), -0));
map.clear(); map.set(1, 2);
console.log('cleared', map.size, map.has(799), map.get(1));
const mixed = new Map<any, any>();
function put(target: Map<any, any>, key: any, value: any): void {target.set(key, value);}
mixed.set(1, 2); console.log('initial', mixed.get(1));
const previous = mixed.get(1); mixed.set(1, 20);
console.log('previous value', previous, mixed.get(1));
put(mixed, 1, 'text'); console.log('string', mixed.get(1));
mixed.set(1, 3); console.log('numeric again', mixed.get(1));
put(mixed, 1, 4); console.log('generic number', (mixed as Map<number, number>).get(1));
put(mixed, 1, null); console.log('null', mixed.get(1));
put(mixed, 1, undefined); console.log('undefined', mixed.has(1), mixed.get(1));
const payload = {value: 5}; put(mixed, 1, payload);
console.log('object', mixed.get(1) === payload);
mixed.set(1, -0); console.log('zero value', Object.is(mixed.get(1), -0));
mixed.set(NaN, 6); mixed.set(Number('bad'), 7);
mixed.set(-0, 8); mixed.set(0, 9);
mixed.set('1', 'string'); mixed.set(1n, 'bigint'); mixed.set(true, 'boolean');
mixed.set(null, 'null'); mixed.set(undefined, 'undefined');
const symbol = Symbol('key'), object = {}; mixed.set(symbol, 'symbol'); mixed.set(object, 'object');
console.log('keys', mixed.size, mixed.get(NaN), mixed.get(0), mixed.get('1'), mixed.get(1n), mixed.get(true), mixed.get(null), mixed.get(undefined), mixed.get(symbol), mixed.get(object));
console.log('order', Array.from(mixed.keys(), key => typeof key + ':' + String(key)).join(','));
mixed.forEach((value, key) => {if (key === 1) mixed.set(0, 10);});
console.log('updated', mixed.get(0));
mixed.delete(NaN); mixed.delete(-0); mixed.set(NaN, 11); mixed.set(-0, 12);
console.log('reinsert', mixed.get(NaN), mixed.get(0), Object.is(Array.from(mixed.keys()).pop(), -0));
const set = new Set<any>();
for (let i = 0; i < 800; i++) set.add(i);
const values = set.values(); values.next();
for (let i = 0; i < 600; i++) set.delete(i);
set.add('last'); console.log('set', set.size, Array.from(values).length, set.has(799), set.has('last'));
set.clear(); set.add(-0); set.add(NaN); set.add(NaN);
console.log('set reset', set.size, Object.is(Array.from(set)[0], -0), set.has(0), set.has(NaN));
const optional = new Map<number, number | undefined>(); optional.set(1, 2);
let absent: number | undefined;
optional.set(1, absent); console.log('optional', optional.has(1), optional.get(1));
optional.set(1, 3); console.log('optional numeric', optional.get(1));

for (const keep of [5, 513]) {
    const total = keep * 2 + 65;
    const compacted = new Map<number, number>();
    for (let i = 0; i < total; i++) compacted.set(i, i + 1);
    const cursor = compacted.entries();
    cursor.next();
    for (let i = 0; i < total - keep; i++) compacted.delete(i);
    for (let i = 0; i < 1100; i++) compacted.set(total + i, -i);
    let checksum = 0, count = 0;
    for (const [key, value] of cursor) {checksum += key + value; count++;}
    console.log('append after compaction', keep, compacted.size, count, checksum,
        compacted.get(total - 1), compacted.get(total + 1099));
}
