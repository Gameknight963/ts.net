export {};
export function emptyDenseMap(): Map<any, any> {
    const map = new Map<any, any>();
    for (let i = 0; i < 32; i++) map.set(i, i);
    // Keep the reserved representation after clearing its logical contents.
    map.clear();
    return map;
}
function summarize(map: Map<any, any>): string {
    return Array.from(map.values()).map(value => typeof value === 'object' ? value.n : value).join(',');
}
for (const count of [1, 2, 31, 32, 33, 63, 64, 65, 127]) {
    const map = emptyDenseMap();
    for (let i = 0; i < count; i++) map.set(i - 10, i);
    for (let i = 0; i < count; i += 3) map.delete(i - 10);
    for (let i = count; i < count * 3; i++) map.set(i - 10, i);
    let correct = true, total = 0;
    for (let i = 0; i < count * 3; i++) {
        const expected = i < count && i % 3 === 0 ? undefined : i;
        if (map.get(i - 10) !== expected || map.has(i - 10) !== (expected !== undefined)) correct = false;
    }
    for (const value of map.values()) total += value;
    console.log('bitmap', count, correct, total, map.size);
    map.set(-10, 999);
    console.log('reinsert', count, map.get(-10), Array.from(map.keys()).pop(), map.size);
}
for (const tiny of [Number.MIN_VALUE, -Number.MIN_VALUE, 0.25, -0.25]) {
    const map = emptyDenseMap(); map.set(-1, 1); map.set(0, 2); map.set(1, 3);
    console.log('tiny missing', map.has(tiny), map.get(tiny), map.delete(tiny));
    map.set(tiny, 4);
    console.log('tiny added', map.size, map.get(0), map.get(tiny), summarize(map));
    const prefix = emptyDenseMap(); prefix.set(-1, 1);
    prefix.set(tiny, 8);
    console.log('tiny append', prefix.has(0), prefix.get(tiny), prefix.size);
}
for (const first of [-9007199254740991, -9007199254740989, -1, -0, 0.5, 9007199254740988, 9007199254740991, Infinity, -Infinity, NaN]) {
    const map = emptyDenseMap();
    for (let i = 0; i < 8; i++) map.set(first + i, i);
    let total = 0;
    for (let i = 0; i < 8; i++) total += map.get(first + i)!;
    console.log('range', map.size, total, summarize(map), map.has(Number.MIN_VALUE));
}
const zero = emptyDenseMap(); zero.set(-0, 1); zero.set(0, 2);
console.log('zero', zero.size, zero.get(-0), Object.is(zero.keys().next().value, -0));
const nan = emptyDenseMap(); nan.set(NaN, 1); nan.set(0 / 0, 2);
console.log('nan', nan.size, nan.get(NaN), nan.delete(NaN), nan.size);
const mixed = emptyDenseMap(); const object = {};
mixed.set(4, 'first'); mixed.set('4', 'text'); mixed.set(object, 'object'); mixed.set(5, 'last');
console.log('mixed', summarize(mixed), mixed.get(4), mixed.get('4'), mixed.get(object));
mixed.delete('4'); mixed.set(6, 'tail'); mixed.set('4', 'new');
console.log('mixed update', summarize(mixed));
const observed = emptyDenseMap();
for (let i = 0; i < 70; i++) observed.set(i, i);
const old = observed.get(4); const iterator = observed.entries(); iterator.next();
observed.set(4, {n: 44}); observed.set(5, undefined); observed.set(6, 'text');
console.log('observed', old, observed.get(4).n, observed.get(5) === undefined, observed.has(5), observed.get(6));
for (let i = 0; i < 65; i++) observed.delete(i);
observed.set(1, 101);
console.log('compact iterator', Array.from(iterator).map(pair => pair[0]).join(','), summarize(observed));
const cleared = emptyDenseMap();
for (let i = 0; i < 33; i++) cleared.set(i, i);
const beforeClear = cleared.keys(); beforeClear.next(); cleared.clear();
cleared.set(-3, 9); cleared.set(-2, 8); cleared.set(-1, 7);
console.log('clear small', Array.from(beforeClear).join(','), summarize(cleared));
for (let i = 0; i < 100; i++) cleared.set(i, i);
const afterClear = cleared.keys(); afterClear.next(); cleared.clear(); cleared.set(7, 77);
console.log('clear compact', Array.from(afterClear).join(','), summarize(cleared));
const visiting = emptyDenseMap();
for (let i = 0; i < 80; i++) visiting.set(i, i);
let visits = 0, last = 0;
visiting.forEach((value, key) => {
    visits++; last = key;
    if (key === 0) {for (let i = 1; i < 75; i++) visiting.delete(i); visiting.set(81, 81);}
});
console.log('visit mutation', visits, last, visiting.size, summarize(visiting));
const set = new Set<number>();
for (let i = 0; i < 70; i++) set.add(i - 4);
for (let i = 0; i < 60; i++) set.delete(i - 4);
set.add(-4); set.add(NaN); set.add(-0);
console.log('set', set.size, set.has(-4), set.has(NaN), Array.from(set).slice(0, 4).join(','));
set.clear(); set.add(0); set.add(-0);
console.log('set clear', set.size, Object.is(set.values().next().value, -0));
let seed = 123456789;
function random(): number {
    seed ^= seed << 13; seed ^= seed >>> 17; seed ^= seed << 5;
    return seed >>> 0;
}
for (let round = 0; round < 20; round++) {
    const map = emptyDenseMap();
    const special: any[] = [Number.MIN_VALUE, -Number.MIN_VALUE, 0.5, NaN, Infinity, -Infinity, '0', undefined, null, {}];
    for (let i = 0; i < 129; i++) map.set(i - 64, i);
    let digest = 0;
    for (let i = 0; i < 500; i++) {
        const r = random(), key = r % 8 === 0 ? special[(r >>> 8) % special.length] : (r >>> 8) % 257 - 64;
        switch (r % 7) {
            case 0: map.set(key, i); break;
            case 1: map.set(key, {n: i}); break;
            case 2: map.set(key, undefined); break;
            case 3: if (map.delete(key)) digest += 11; break;
            case 4: if (map.has(key)) digest += 7; break;
            case 5: {
                const value = map.get(key);
                if (typeof value === 'number') digest += value;
                else if (value !== undefined) digest += value.n;
                break;
            }
            default: if (i % 29 === 0) map.clear();
        }
        if (i % 31 === 0) {
            for (const value of map.values()) digest += typeof value === 'number' ? value : value === undefined ? 1 : value.n;
        }
    }
    console.log('random', round, digest, map.size, summarize(map).length);
}
