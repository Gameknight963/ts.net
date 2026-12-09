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
