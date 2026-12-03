export {};
function make(seed: number): () => number { return () => ++seed; }
const first = make(3), second = make(9);
console.log(first(), first(), second(), first(), first !== second);
function pair(seed: number) { return { read: () => seed, write: (value: number) => { seed = value; } }; }
const shared = pair(2); shared.write(7); console.log(shared.read());
function outer(seed: number) { return () => () => () => ++seed; }
const middle = outer(10)(); const a = middle(), b = middle(); console.log(a(), b(), a());
function recursive(seed: number): number {
    return even(seed);
    function even(value: number): number { return value === 0 ? 1 : odd(value - 1); }
    function odd(value: number): number { return value === 0 ? 0 : even(value - 1); }
}
console.log(recursive(6), recursive(7));
const readers: (() => number)[] = [];
for (let i = 0; i < 4; i++) { const local = i * 10; readers.push(() => i + local); if (i === 1) continue; }
console.log(readers.map(read => read()).join(","));
const same: (() => number)[] = [];
for (var j = 0; j < 3; j++) same.push(() => j);
console.log(same.map(read => read()).join(","));
let iteration = 0;
while (iteration < 3) { const value = iteration; readers.push(() => value); iteration++; }
console.log(readers.map(read => read()).join(","));
let initializer: () => number = () => -1;
const conditions: (() => number)[] = [], updates: (() => number)[] = [], bodies: (() => number)[] = [];
function condition(read: () => number): boolean { conditions.push(read); return read() < 3; }
function update(read: () => number): void { updates.push(read); }
for (let i: number = (initializer = () => i, 0); condition(() => i); update(() => i), i++) bodies.push(() => i);
console.log(initializer(), conditions.map(read => read()).join(","), updates.map(read => read()).join(","), bodies.map(read => read()).join(","));
function defaults(read = () => later, later = 4) { return read; }
console.log(defaults()());
function environments(value = 1, read = () => value) { var value: number = 3; return { old: read, now: () => value }; }
const environmentsResult = environments(); console.log(environmentsResult.old(), environmentsResult.now());
function simple(value: number) { const read = () => value; var value: number = 3; return read; }
console.log(simple(1)());
function namedFactory() { return function named() { return named; }; }
const namedA = namedFactory(), namedB = namedFactory();
console.log(namedA() === namedA, namedB() === namedB, namedA !== namedB);
const factorial = function fact(value: number): number { return value < 2 ? 1 : value * fact(value - 1); };
console.log(factorial(5));
let readShadow: () => number = () => 0;
{ const value = 8; readShadow = () => value; }
console.log(readShadow());
function sparseAliases(a = 1, b = 2, previous = () => b) {
    var before = 7;
    var b: number = 9;
    return () => [a, b, previous(), before];
}
console.log(sparseAliases()().join(','));
function reorderedAliases(a = 1, b = 2, first = () => a, second = () => b) {
    var before = 10;
    var b: number = 20;
    var a: number = 30;
    return () => [first(), second(), a, b, before];
}
console.log(reorderedAliases()().join(','));
function captureOptional() {
    let value: number | undefined;
    return { read: () => value, write: (next: number | undefined) => { value = next; } };
}
const optionalCapture = captureOptional();
console.log(optionalCapture.read());
optionalCapture.write(-0);
console.log(Object.is(optionalCapture.read(), -0));
optionalCapture.write(NaN);
console.log(Number.isNaN(optionalCapture.read()));
optionalCapture.write(undefined);
console.log(optionalCapture.read());
let dynamicCapture: any = 1;
const readDynamicCapture = () => dynamicCapture;
dynamicCapture = 'text';
console.log(readDynamicCapture());

function nestedSlots(seed: number) {
    let shared = seed;
    const readOuter = () => shared;
    const snapshots: (() => number)[] = [];
    for (let index = 0; index < 3; index++) {
        let item = { value: 10 };
        const readInner = () => index + shared * 10 + item.value;
        shared += index;
        item = { value: 20 };
        snapshots.push(readInner);
        console.log(readInner(), readOuter());
    }
    return snapshots;
}
const nestedSnapshots = nestedSlots(7);
console.log(nestedSnapshots[0](), nestedSnapshots[1](), nestedSnapshots[2]());
