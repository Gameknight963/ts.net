export {};

let count = 0;
function lower(bytes: Uint8Array): number {
    count++;
    bytes[0] = 19;
    return 0;
}
function upper(bytes: Uint8Array): number {
    count++;
    bytes[0]++;
    return 1;
}
function copy(bytes: Uint8Array): Uint8Array {
    return new Bytes(bytes.subarray(lower(bytes), upper(bytes)));
}

const source = new Uint8Array([2]);
try {
    const early = copy(source);
    console.log(early[0]);
} catch {
    console.log("uninitialized", count, source[0]);
}
const Bytes = Uint8Array;
const result = copy(source);
source[0] = 42;
console.log(count, result[0], source[0]);
