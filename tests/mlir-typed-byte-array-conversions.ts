export {};

const Bytes = Uint8Array;

function makeTable() {
    const lengths: Uint16Array = new Uint16Array(3);
    lengths[0] = 255;
    lengths[1] = 256;
    lengths[2] = 65535;
    const bytes: Uint8Array = new Bytes(lengths);
    lengths[0] = 0;
    return { bytes, bits: 8 };
}

const table = makeTable();
console.log(table.bytes.length, table.bytes[0], table.bytes[1], table.bytes[2], table.bits);

const signed: Int32Array = new Int32Array(3);
signed[0] = -2147483648;
signed[1] = -1;
signed[2] = -257;
const narrowed: Uint8Array = new Bytes(signed);
console.log(narrowed[0], narrowed[1], narrowed[2]);

const original: Uint8Array = new Bytes([10, 20, 30]);
const clone: Uint8Array = new Bytes(new Bytes(original));
original[0] = 99;
clone[1] = 88;
console.log(original[0], original[1], clone[0], clone[1], clone[2]);

const empty: Uint8Array = new Bytes(0);
const emptyClone: Uint8Array = new Bytes(empty);
console.log(emptyClone.length);

const values: number[] = Array.from(original);
const alias = values;
original[0] = 11;
alias[1] = 500;
console.log(values.join(","), original[0], original[1], alias.length);
console.log(Array.from(original.subarray(1, 3)).join("-"));
console.log(Array.from(empty).length);
