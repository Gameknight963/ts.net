export {};

function makeReader(data: Uint8Array): (index: number) => number {
    const shift = 1, mask = 255;
    return (index: number): number => (data[index] ^ (data[index + 1] << shift)) & mask;
}

function makeNumericReader(data: Uint8Array): (index: number) => number {
    const add = 1;
    return (index: number): number => data[index] + add;
}

function makeIntegerReader(data: Uint8Array): (index: number) => number {
    return (index: number): number => (data[index] + 1) | 0;
}

function makeUnsignedReader(data: Uint8Array): (index: number) => number {
    return (index: number): number => (~data[index] << 31) >>> 0;
}

function makeUnsignedIndexReader(data: Uint8Array): (index: number) => number {
    return (index: number): number => data[(index >>> 0) + 1] | 0;
}

function makeSignedIndexReader(data: Uint8Array): (index: number) => number {
    return (index: number): number => data[(index | 0) - (-2147483648)];
}

function makeFractionalIndexReader(data: Uint8Array): (index: number) => number {
    return (index: number): number => data[(index | 0) + 0.5];
}

const first = makeReader(new Uint8Array([-1, 258.5, 256, 1e999]));
const second = makeReader(new Uint8Array([15, 7]));
function compare(): number {
    const local = makeReader(new Uint8Array([4, 3]));
    console.log(first(0), second(0), local(0));
    console.log(first(-0), first(0.5), first(-1), first(99), first(0 / 0));
    // @ts-expect-error An omitted numeric argument is undefined at runtime.
    console.log(first());
    const numeric = makeNumericReader(new Uint8Array([9]));
    const integer = makeIntegerReader(new Uint8Array([9]));
    console.log(numeric(0), numeric(2), integer(0), integer(2));
    const unsigned = makeUnsignedReader(new Uint8Array([1, 2]));
    console.log(unsigned(0), unsigned(1), unsigned(2));
    const unsignedIndex = makeUnsignedIndexReader(new Uint8Array([23, 29]));
    console.log(unsignedIndex(0), unsignedIndex(-1));
    const signedIndex = makeSignedIndexReader(new Uint8Array([23, 29]));
    console.log(signedIndex(-2147483648), signedIndex(-2147483647), signedIndex(0));
    const fractionalIndex = makeFractionalIndexReader(new Uint8Array([23, 29]));
    console.log(fractionalIndex(0));
    return makeReader(new Uint8Array([8, 2]))(0);
}
console.log(compare());
