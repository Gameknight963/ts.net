export {};

const make = (length: number) => {
    const words = new Uint16Array(length);
    const signed = new Int32Array(length);
    words[0] = 7;
    signed[0] = -5;
    return { words, signed };
};

const { signed: a, words: b } = make(2);
const { signed: c, words: d } = make(1);
a[0] += d[0];
console.log(a[0], b[0], c[0], d[0]);

const largestByte = (source: Uint8Array | number[]): number => {
    let largest = source[0];
    for (let i = 1; i < source.length; i++) {
        if (source[i] > largest) largest = source[i];
    }
    return largest;
};

const bytes = new Uint8Array([4, 8, 7, 1]);
console.log(largestByte(bytes), largestByte(bytes.subarray(2)), largestByte(bytes.subarray(4)));

function largestNumber(first: number, second: number): number {
    const values = [first, second];
    let largest: unknown = values[0];
    if (values[1] > (largest as number)) largest = values[1];
    return largest as number;
}
console.log(largestNumber(0 / 0, 7), 1 / largestNumber(-0, 0));

function countPathSnapshot(key: string): number {
    const path: (number | string)[] = [key, 3, "end"];
    const copy = path.slice(-2);
    path[1] = "changed";
    return copy.length * 10 + (typeof copy[0] === "number" ? 1 : 0);
}
console.log(countPathSnapshot("root"));

function snapshotPath(key: string, index: number): (number | string)[] {
    const path: (number | string)[] = [key, 7, "end"];
    path[8192] = 42;
    return path.slice(index);
}
let boundReads: number = 0;
function readBound(value: number): number {
    boundReads++;
    return value;
}
const sparsePath = snapshotPath("root", -3);
const sparseCopy = sparsePath.slice(readBound(1), readBound(3));
sparseCopy[0] = "changed";
console.log(sparsePath.length, typeof sparsePath[1], typeof sparsePath[2], sparseCopy.length,
    typeof sparseCopy[0], typeof sparseCopy[1], boundReads, sparsePath.slice(Infinity).length);
