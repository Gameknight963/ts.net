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
