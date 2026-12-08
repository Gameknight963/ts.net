export {};

const Bytes = Uint8Array;
const copy = (source: Uint8Array, first: number, end?: number) => {
    if (first == null || first < 0) first = 0;
    if (end == null || end > source.length) end = source.length;
    return new Bytes(source.subarray(first, end));
};

const source = new Bytes([2, 3, 5, 7, 11]);
const part = copy(source, 1, 4);
const suffix = copy(source, 3);
source[2] = 99;
part[0] = 41;
console.log(source[1], part[0], part[1], part.length, suffix.length, suffix[1]);

const negative = new Uint8Array(source.subarray(-3.8, -1));
const nan = new Uint8Array(source.subarray(0, 0 / 0));
const all = new Uint8Array(source.subarray(-1 / 0, 1 / 0));
const empty = new Uint8Array(source.subarray(4, 1));
const omitted = new Uint8Array(source.subarray());
console.log(negative[0], negative.length, nan.length, all.length, empty.length, omitted[4]);
