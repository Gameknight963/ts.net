export {};

function numbers(count: number): Map<number, number> {
    const map = new Map<number, number>();
    for (let i = 0; i < count; i++) map.set(i, i + 1);
    return map;
}
function sum(input: Map<number, number>, count: number): number {
    const map = input;
    let result = 0;
    for (let i = 0; i < count; i++) result += map.get(i)!;
    return result;
}
function update(input: Map<number, number>, count: number): void {
    const map = input;
    for (let i = 0; i < count; i++) map.set(i, i + 10);
}

const map = numbers(4);
console.log('raw', sum(map, 4));
const broad: Map<any, any> = map;
const previous = broad.get(0);
const keys = Array.from(map.keys());
const values = Array.from(map.values());
update(map, 4);
console.log('snapshots', previous, keys.join(','), values.join(','), sum(map, 4));

const mixed: Map<any, any> = numbers(3);
mixed.set('middle', 'text');
mixed.set(undefined, undefined);
mixed.set(null, null);
mixed.set(NaN, 20);
mixed.set(-0, 30);
mixed.set(NaN, 21);
console.log('mixed', mixed.size, Array.from(mixed.keys()).join(','), mixed.get(0), mixed.get(NaN));
mixed.set(1, 'changed');
mixed.set(2, undefined);
console.log('general updates', mixed.get(1), mixed.has(2), mixed.get(2));
mixed.set(1, null);
mixed.set(2, 40);
console.log('update again', mixed.get(1), mixed.get(2));
const objectKey = {id: 1};
mixed.set(objectKey, 50);
mixed.delete(0);
mixed.set(0, 60);
console.log('reinsert', mixed.get(objectKey), Array.from(mixed.keys()).map(k => typeof k).join(','));

const moving = numbers(160);
const iterator = moving.entries();
console.log('iterator first', iterator.next().value!.join(','));
for (let i = 0; i < 130; i++) moving.delete(i);
moving.set(0, 1000);
const remaining = Array.from(iterator);
console.log('compacted', remaining.length, remaining[0].join(','), remaining[remaining.length - 1].join(','));
const clearing = moving.values();
console.log('before clear', clearing.next().value);
moving.clear();
moving.set(200, 300);
console.log('after clear', Array.from(clearing).join(','), Array.from(moving).join(';'));

const visit = numbers(3);
const visited: string[] = [];
visit.forEach((value, key) => {
    visited.push(key + ':' + value);
    if (key === 0) {
        visit.delete(1);
        visit.set(2, 20);
        visit.set(3, 30);
    }
});
console.log('callback mutations', visited.join(','));
let total = 0;
visit.forEach((value, key) => {total += value + key;});
console.log('arithmetic after mutation', total);

const set = new Set<number>([-0, NaN, 1, 2, 3]);
set.add(NaN);
let setTotal = 0;
set.forEach((value, key) => {if (!Number.isNaN(value)) setTotal += value + key;});
console.log('numeric set', set.size, setTotal, 1 / Array.from(set.keys())[0]);
const setIterator = set.values();
console.log('set first', setIterator.next().value);
set.delete(NaN);
set.delete(1);
set.add(1);
console.log('set order', Array.from(setIterator).join(','));
const mutatingSet: Set<any> = new Set([1, 2, 3]);
Array.from(mutatingSet.values());
const setVisits: string[] = [];
mutatingSet.forEach((value, key) => {
    setVisits.push(value + ':' + key);
    if (value === 1) {mutatingSet.delete(2); mutatingSet.add(4);}
    if (value === 3) {mutatingSet.clear(); mutatingSet.add(5);}
});
console.log('set callback mutations', setVisits.join(','), Array.from(mutatingSet).join(','));

const exceptional = numbers(4);
let prefix = 0;
try {
    exceptional.forEach((value, key) => {
        prefix += value;
        if (key === 1) throw new Error('stop');
    });
} catch {console.log('exception prefix', prefix);}
update(exceptional, 4);
console.log('after exception', sum(exceptional, 4));

for (const size of [0, 1, 3, 4, 5, 511, 512, 513, 1023, 1024, 1025, 2049]) {
    const boundary = numbers(size);
    console.log('boundary', size, boundary.size, sum(boundary, size));
    boundary.clear();
    boundary.set(0, 7);
    console.log('cleared boundary', boundary.size, boundary.get(0));
}

const cloning: Map<any, any> = numbers(3);
cloning.set('object', {get value() {
    cloning.clear();
    cloning.set('new', 99);
    return 42;
}});
const cloned = structuredClone(cloning);
console.log('clone snapshot', cloned.size, cloned.get(0), cloned.get(2), cloned.get('object').value,
    Array.from(cloning.keys()).join(','));
const left = new Set([0, 1, 2, NaN]);
console.log('numeric union', Array.from(left.union(new Set([2, 3]))).join(','));
console.log('numeric difference', Array.from(left.difference(new Set([1, 3]))).join(','));
console.log('numeric symmetric difference', Array.from(left.symmetricDifference(new Set([2, 3]))).join(','));
