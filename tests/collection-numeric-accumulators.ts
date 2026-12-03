export {};
function total(input: Map<number, number>): number {
    let sum = 0;
    input.forEach((value, key) => {sum += value + key;});
    return sum;
}
const map = new Map<number, number>([[1, 2], [3, 4], [5, 6]]);
console.log('numeric', total(map));
function operations(input: Map<number, number>): string {
    let add = 1, subtract = 10, multiply = 2, divide = 100, assign = 0, increment = 0, decrement = 10;
    input.forEach((value, key) => {add += value * 2 - key / 2;});
    input.forEach(value => {subtract -= value;});
    input.forEach(value => {multiply *= value;});
    input.forEach(value => {divide /= value;});
    input.forEach(value => {assign = value;});
    input.forEach(() => increment++);
    input.forEach(() => {decrement--;});
    return [add, subtract, multiply, divide, assign, increment, decrement].join(',');
}
console.log('operations', operations(map));
function nullable(input: Map<number, number>, initial: number): string {
    let sum = initial, self = initial, signed = initial;
    input.forEach(value => {sum += value;});
    input.forEach(() => {self = self;});
    input.forEach(() => {signed = -0;});
    return [String(sum), String(self), Object.is(signed, -0), String(signed)].join(',');
}
console.log('undefined', nullable(new Map(), undefined as any), nullable(map, undefined as any));
console.log('negative-zero', nullable(new Map(), -0), nullable(map, -0));
console.log('special', nullable(new Map([[0, NaN], [1, Infinity]]), 0));
function concise(input: Map<number, number>): number {
    let sum = 0;
    input.forEach((value, key) => sum += value + key);
    return sum;
}
console.log('concise', concise(map));
function setTotal(input: Set<number>): number {
    let sum = 0;
    input.forEach((value, key) => {sum += value + key;});
    return sum;
}
console.log('set', setTotal(new Set([1, 3, 5])));
for (const count of [0, 1, 1023, 1024, 1025, 2049]) {
    const boundaryMap = new Map<number, number>();
    const boundarySet = new Set<number>();
    for (let i = 0; i < count; i++) {boundaryMap.set(i, i + 1); boundarySet.add(i);}
    console.log('view boundary', count, total(boundaryMap), setTotal(boundarySet));
    if (count > 0) {
        boundaryMap.delete(count >>> 1);
        boundarySet.delete(count >>> 1);
        console.log('view boundary fallback', count, total(boundaryMap), setTotal(boundarySet));
    }
}
console.log('actual-set', total(new Set([1, 3, 5]) as unknown as Map<number, number>));
console.log('actual-map', setTotal(map as unknown as Set<number>));
const sparseSet = new Set<number>();
for (let i = 0; i < 100; i++) sparseSet.add(i);
sparseSet.delete(4);
console.log('inactive-set', setTotal(sparseSet));
sparseSet.add(4);
console.log('reinserted numeric set', setTotal(sparseSet));
console.log('copied numeric set', setTotal(new Set(sparseSet)), setTotal(sparseSet.union(new Set([100]))));
console.log('cloned numeric set', setTotal(structuredClone(sparseSet)));
for (const count of [3, 1025]) {
    const clearedSet = new Set<number>();
    for (let i = 0; i < count; i++) clearedSet.add(i);
    clearedSet.clear(); clearedSet.add(7); clearedSet.add(8);
    console.log('cleared numeric set', count, setTotal(clearedSet));
}
const mixedToNumeric = new Set<any>([1, 'text', 3]);
mixedToNumeric.delete('text');
console.log('removed mixed key', setTotal(mixedToNumeric));
function countSet(input: Set<any>): number {
    let count = 0;
    input.forEach(() => {count++;});
    return count;
}
console.log('mixed-set-count', countSet(new Set<any>([1, 'text', 3])));
const inactive = new Map<number, number>();
for (let i = 0; i < 100; i++) inactive.set(i, i + 1);
Array.from(inactive.keys()); // Materialize cached keys before the numeric traversal.
console.log('cached-keys', total(inactive));
inactive.delete(4);
console.log('inactive-prefix', total(inactive));
inactive.delete(0);
console.log('inactive-first', total(inactive));
for (let i = 1; i < 95; i++) inactive.delete(i);
console.log('compacted', total(inactive));
const overwritten = new Map<number, number>([[1, 2], [3, 4]]);
const generic: any = overwritten;
generic.set(1, 8);
console.log('generic-write', total(overwritten));
overwritten.get(1); // Materialize the cached numeric payload before a typed update.
overwritten.set(1, 10);
console.log('cached-write', total(overwritten));
function tryTotal(input: Map<number, number>): void {
    let sum = 0;
    try {input.forEach((value, key) => {sum += value + key;});}
    catch {console.log('prefix-error', sum);}
    finally {console.log('prefix-finally', sum);}
}
tryTotal(map);

function tdz(input: Map<number, number>): void {
    const visit = () => input.forEach(value => {sum += value;});
    try {visit(); console.log('tdz-empty');} catch {console.log('tdz-error');}
    let sum = 0;
}
tdz(new Map()); tdz(map);
let trace = '';
const custom: any = {forEach(callback: (value: number, key: number) => void) {
    trace += 'custom;'; callback(10, 20); callback(30, 40); return 'return';
}};
console.log('custom', total(custom), trace);
const identities: Function[] = [];
const replaced = new Map<number, number>([[1, 2]]);
(replaced as any).forEach = function(callback: (value: number, key: number) => void) {
    identities.push(callback); callback(2, 1);
};
function repeated(input: Map<number, number>): number {
    let sum = 0;
    for (let i = 0; i < 3; i++) input.forEach((value, key) => {sum += value + key;});
    return sum;
}
console.log('identity', repeated(replaced), identities[0] !== identities[1], identities[1] !== identities[2]);
const original = Map.prototype.forEach;
const getter = new Map<number, number>([[1, 2]]);
let gets = 0;
Object.defineProperty(getter, 'forEach', {get() {gets++; getter.set(3, 4); return original;}});
console.log('getter', total(getter), gets);
const proxyMethod = new Map<number, number>([[1, 2]]);
(proxyMethod as any).forEach = new Proxy(original, {apply(target, receiver, args) {trace += 'proxy;'; return Reflect.apply(target, receiver, args);}});
trace = '';
console.log('proxy-method', total(proxyMethod), trace);
const receiver = {offset: 10};
let observed = 0;
map.forEach(function(this: typeof receiver, value, key) {observed += this.offset + value + key;}, receiver);
console.log('receiver', observed);
let argumentCount = 0;
map.forEach(function() {argumentCount = arguments.length;});
console.log('arguments', argumentCount);
function nested(input: Map<number, number>): number {
    let sum = 0;
    for (let pass = 0; pass < 2; pass++) {
        let inner = pass;
        input.forEach((value, key) => {inner += value + key;});
        sum += inner;
    }
    return sum;
}
console.log('nested-environments', nested(map));
function typedFallback(input: Map<number, number>, initial: any): any {
    let sum: any = initial;
    if (typeof sum === 'number') input.forEach((value, key) => {sum += value + key;});
    return sum;
}
console.log('object-storage', typedFallback(map, 2));
function getterOrder(): number {
    let sum = 1;
    const input = new Map<number, number>([[1, 2]]);
    Object.defineProperty(input, 'forEach', {get() {sum = 10; return original;}});
    input.forEach((value, key) => {sum += value + key;});
    return sum;
}
console.log('getter-order', getterOrder());
function parentEnvironment(input: Map<number, number>): number {
    let sum = 0;
    let last = () => 0;
    for (let pass = 0; pass < 2; pass++) {
        last = () => pass;
        input.forEach((value, key) => {sum += value + key;});
    }
    return sum + last();
}
console.log('parent-environment', parentEnvironment(map));
function extraArgument(input: Map<number, number>): number {
    let sum = 0;
    input.forEach((value, key) => {sum += value + key;}, sum = 100);
    return sum;
}
console.log('extra-argument', extraArgument(map));
console.log('native-metadata', Map.prototype.forEach.name, Map.prototype.forEach.length, Set.prototype.forEach.name, Set.prototype.forEach.length);
try {(map.forEach as any)();} catch {console.log('missing-callback');}
try {(Map.prototype.forEach as any).call({}, () => {});} catch {console.log('wrong-receiver');}
try {(Set.prototype.forEach as any).call(map, () => {});} catch {console.log('wrong-brand');}
const wrongBrand: any = new Map<number, number>([[1, 2]]);
wrongBrand.forEach = Set.prototype.forEach;
try {total(wrongBrand);} catch {console.log('wrong-brand-property');}

let writeOrder = '';
const customWrite = new Map<number, number>();
Object.defineProperty(customWrite, 'set', {get() {
    writeOrder += 'get;';
    return function (this: Map<number, number>, key: number, value: number) {
        writeOrder += `${this === customWrite}:${key}:${value};`;
        return this;
    };
}});
function writeArgument(label: string, value: number): number { writeOrder += label; return value; }
console.log(customWrite.set(writeArgument('key;', 2), writeArgument('value;', 3)) === customWrite, writeOrder);
const missingNumber = new Map<number, number>();
function writeNumbers(map: Map<number, number>, key: number, value: number): void { map.set(key, value); }
writeNumbers(missingNumber, 1, undefined as any);
writeNumbers(missingNumber, undefined as any, 3);
console.log(missingNumber.has(1), missingNumber.get(1), missingNumber.get(undefined as any));
