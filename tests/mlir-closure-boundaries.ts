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
