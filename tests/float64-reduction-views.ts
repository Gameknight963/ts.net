export {};
function sum(a: number, b: number): number { return a + b; }
function subtract(a: number, b: number): number { return a - b; }
const backing = new Float64Array([99, 1, 2, 3, 88]);
const view = new Float64Array(backing.buffer, 8, 3);
console.log('view', view.reduce(sum, 10), view.reduce(sum), view.reduceRight(subtract, 10), view.reduceRight(subtract));
console.log('empty', new Float64Array(0).reduce(sum, 7));
console.log('single', new Float64Array([-0]).reduce(sum), new Float64Array([NaN]).reduce(sum));
console.log('undefined', view.reduce(sum, undefined as unknown as number));
for (const right of [false, true]) {
    const buffer = new ArrayBuffer(40);
    const values = new Float64Array(buffer, 8, 3);
    values.set([1, 2, 3]);
    let calls = 0;
    const callback = (a: number, b: number): number => {
        calls++;
        if (calls === 1) buffer.transfer();
        console.log('detached value', right, calls, b);
        return a + (b === undefined ? 10 : b);
    };
    console.log('detached result', right, right ? values.reduceRight(callback, 0) : values.reduce(callback, 0), calls);
}
const changed = new Float64Array([1, 2, 3]);
console.log('mutation', changed.reduce((a, b) => { changed[2] = 20; return a + b; }, 0));
const resizable = new ArrayBuffer(24, {maxByteLength: 48});
const tracking = new Float64Array(resizable);
tracking.set([1, 2, 3]);
console.log('resize', tracking.reduce((a, b) => { resizable.resize(8); return a + (b === undefined ? 10 : b); }, 0));
const shared = new Float64Array(new SharedArrayBuffer(24));
shared.set([1, 2, 3]);
console.log('shared', shared.reduce(sum, 0), shared.reduceRight(subtract, 10));
try { view.reduce(() => { throw new Error('stop'); }, 0); }
catch (e) { console.log('throws', (e as Error).message); }
