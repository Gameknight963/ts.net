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
console.log(original.join(), original.join(undefined), original.join(""), empty.join("-"));
console.log(original.subarray(1, 3).join("😀"));
function byteJoinSeparator(): string {
    original[0] = 255;
    return "|";
}
console.log(original.join(byteJoinSeparator()), original[0]);
original[0] = 10;
// @ts-expect-error JavaScript evaluates ignored arguments before joining.
console.log(original.join(undefined, byteJoinSeparator()));

const codeUnits = new Uint8Array([0, 127, 128, 233, 255]);
// @ts-expect-error JavaScript apply accepts the array-like byte buffer.
const fullText = String.fromCharCode.apply(null, codeUnits);
console.log(fullText.length, fullText.charCodeAt(0), fullText.charCodeAt(2), fullText.charCodeAt(4));

function codeUnitOffset(): number {
    console.log("slice offset evaluated");
    codeUnits[2] = 141;
    return 2;
}

// @ts-expect-error JavaScript apply accepts the array-like byte view.
const viewText = String.fromCharCode.apply(undefined, codeUnits.subarray(codeUnitOffset()));
console.log(viewText.length, viewText.charCodeAt(0), viewText.charCodeAt(1), viewText.charCodeAt(2));
// @ts-expect-error The empty view is also array-like.
console.log(String.fromCharCode.apply(null, codeUnits.subarray(5)).length);

function logUnit(value: number): number {
    console.log("unit", value);
    return value;
}

const pair = String.fromCharCode(logUnit(0xd83d), logUnit(0xde00));
console.log(String.fromCharCode().length, pair.length, pair.charCodeAt(0), pair.charCodeAt(1));
console.log(String.fromCharCode(-1.9).charCodeAt(0), String.fromCharCode(65537.9).charCodeAt(0));
console.log(String.fromCharCode(0 / 0, 1 / 0).charCodeAt(1));
console.log(String.fromCharCode(codeUnits[100]).charCodeAt(0));
