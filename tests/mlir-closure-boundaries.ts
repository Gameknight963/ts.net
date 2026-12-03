export {};
function temporal(): any { const read = () => value; read(); let value = 1; return read; }
function writeTemporal(): number { const write = () => { value = 1; }; write(); let value = 2; return value; }
// @ts-expect-error Invoke a default-created closure before the later parameter initializes.
function defaultTemporal(read: any = (() => later)(), later = 4): any { return read; }
function variableHoist(): any { const read = () => value; const result = read(); var value: any = 1; return result; }

function capturedLiterals(base: number): (value: number) => number {
    const shift = 2, mask = 7, signedZero = -0;
    return value => ((value << shift) & mask) + base + 1 / signedZero;
}
console.log(capturedLiterals(3)(7), capturedLiterals(9)(3));

function earlyLiteralRead() {
    const read = () => offset;
    let caught = false;
    try { read(); } catch { caught = true; }
    const offset = 5;
    return [caught, read()];
}
console.log(...earlyLiteralRead());

function sumBeforeCallback(count: number) {
    let sum = 0;
    for (let i = 0; i < count; i++) sum += laterCallback(i);
    return sum;
}
console.log(sumBeforeCallback(0));
try { sumBeforeCallback(1); } catch { console.log("uninitialized callback"); }
const laterCallback = (value: number) => value + 2;
console.log(sumBeforeCallback(4), sumBeforeCallback(2));

const mutableContents = { value: 1 };
function sumUpdatedContents() {
    let sum = 0;
    for (let i = 0; i < 3; i++) {
        sum += mutableContents.value;
        mutableContents.value++;
    }
    return sum;
}
console.log(sumUpdatedContents(), sumUpdatedContents());

function makeOffset(base: number): (value: number) => number { return value => value + base; }
const addFour = makeOffset(4);
const addTen = makeOffset(10);
function sumOffsets() {
    let result = 0;
    for (let i = 0; i < 4; i++) result += addFour(i) + addTen(i);
    return result;
}

function replaceableOffset(base: number): (value: number) => number { return value => value + base; }
// @ts-expect-error Exercise the mismatch between the nominated adapter and the actual callback.
replaceableOffset = base => value => value - base;
const replacedOffset = replaceableOffset(10);
let argumentCalls = 0;
function offsetArgument(value: number) { argumentCalls++; return value; }
function sumReplacedOffset() {
    let result = 0;
    for (let i = 0; i < 4; i++) result += replacedOffset(offsetArgument(i));
    return result;
}
console.log(sumOffsets(), sumReplacedOffset(), argumentCalls);

function makeDelayedOffset(): (value: number) => number { return value => value + 2; }
let delayedCalls = 0;
function sumDelayedOffset(count: number) {
    let result = 0;
    for (let i = 0; i < count; i++) result += delayedOffset((delayedCalls++, i));
    return result;
}
console.log(sumDelayedOffset(0));
try { sumDelayedOffset(1); } catch { console.log("delayed target", delayedCalls); }
const delayedOffset = makeDelayedOffset();
console.log(sumDelayedOffset(3), delayedCalls);

function readAroundMutation(source: { value: number }, mutate: (item: { value: number }) => void) {
    return () => { const before = source.value; mutate(source); return before + source.value; };
}
const readMutated = readAroundMutation({ value: 4 }, item => { item.value += 3; });
console.log(readMutated(), readMutated());

function readAroundRebinding(source: { value: number }) {
    const replace = () => { [source] = [{ value: source.value + 2 }]; };
    return () => { const before = source.value; replace(); return before + source.value; };
}
const readRebound = readAroundRebinding({ value: 3 });
console.log(readRebound(), readRebound());

function snapshotCallbacks(): (() => number)[] {
    const callbacks: (() => number)[] = [];
    for (let i = 0; i < 5; i++) {
        if (i & 1) callbacks.push(() => i * 2 + 1);
        else callbacks.push(() => -i);
    }
    return callbacks;
}
const snapshots = snapshotCallbacks();
let snapshotEffects = 0;
function snapshotArgument(): number { return ++snapshotEffects; }
console.log(snapshots.map(callback => callback()).join(','), Object.is(snapshots[0](), -0),
    snapshots[0] !== snapshots[2], (snapshots[1] as any)(snapshotArgument()), snapshotEffects, snapshots[3].bind({})());
console.log(snapshots[0].length, snapshots[1].toString().includes('i * 2 + 1'));
try { new (snapshots[1] as any)(); } catch { console.log('snapshot is not constructible'); }

function mutableCallbacks(): (() => number)[] {
    const callbacks: (() => number)[] = [];
    for (let i = 0; i < 5; i++) {
        callbacks.push(() => i);
        const change = () => { [i] = [i + 1]; };
        change();
    }
    return callbacks;
}
console.log(mutableCallbacks().map(callback => callback()).join(','));

function shadowedCallbacks(): (() => number)[] {
    const callbacks: (() => number)[] = [];
    for (let i = 0; i < 2; i++) {
        for (let i = 10; i < 12; i++) callbacks.push(() => i);
        callbacks.push(() => i);
    }
    return callbacks;
}
console.log(shadowedCallbacks().map(callback => callback()).join(','));

function sumCallbacks(input: (() => number)[], initial: number): number {
    const values = input;
    let total = initial;
    for (let i = 0; i < values.length; i++) total += values[i]();
    return total;
}
console.log('fixed callback sum', sumCallbacks(snapshots, 3));
let ordinaryCalls = 0;
const mixedCallbacks = snapshotCallbacks();
mixedCallbacks[2] = () => { ordinaryCalls++; return 17; };
console.log('mixed callback sum', sumCallbacks(mixedCallbacks, NaN), ordinaryCalls);
console.log('empty callback sum', Object.is(sumCallbacks([], -0), -0), sumCallbacks([], undefined as any) === undefined);

function numericCallbacks(): ((value: number) => number)[] {
    const callbacks: ((value: number) => number)[] = [];
    for (let i = 0; i < 3; i++) callbacks.push(value => value + i);
    return callbacks;
}
const numericSnapshots = numericCallbacks();
console.log('snapshot parameters', numericSnapshots[0].length, numericSnapshots[1](4),
    Number.isNaN((numericSnapshots[1] as any)()), (numericSnapshots[2] as any)(5, snapshotArgument()), snapshotEffects);
function delayedSnapshotJobs(): Promise<number[]> {
    let release!: (value: number) => void;
    const pending = new Promise<number>(resolve => { release = resolve; });
    const jobs: Promise<number>[] = [];
    for (let i = 0; i < 3; i++) jobs.push(pending.then(value => value + i));
    release(7);
    return Promise.all(jobs);
}
delayedSnapshotJobs().then(values => console.log('delayed snapshots', values.join(',')));
