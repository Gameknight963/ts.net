export {};

function makeBytes(): Uint8Array {
    console.log("evaluated");
    return new Uint8Array([5, 9]);
}

function checkBytes(bytes?: Uint8Array): number {
    if (ArrayBuffer.isView(bytes)) return bytes.length;
    return -1;
}

const bytes = makeBytes();
const words = new Uint16Array([11, 12]);
const signed = new Int32Array([13, -9]);
console.log(ArrayBuffer.isView(bytes), ArrayBuffer.isView(words), ArrayBuffer.isView(signed));
console.log(ArrayBuffer.isView(words.subarray(1)), ArrayBuffer.isView(bytes.subarray(1, 1)));
console.log(Array.isArray(bytes), Array.isArray(makeBytes()));
const numbers: number[] = [19, 23];
const strings: string[] = ["one", "two"];
console.log(Array.isArray(numbers), Array.isArray(strings));
console.log(ArrayBuffer.isView(numbers), ArrayBuffer.isView(strings));
function element(value: number): number {
    console.log("element", value);
    return value;
}
console.log(Array.isArray([element(1), , element(2)]));
console.log(Array.isArray(undefined), Array.isArray(null));
console.log(ArrayBuffer.isView(undefined), ArrayBuffer.isView(null), ArrayBuffer.isView(17));
console.log(checkBytes(bytes), checkBytes(new Uint8Array(0)), checkBytes());

const views: Record<string, Uint8Array> = {};
views["present"] = bytes.subarray(1, 1);
console.log(ArrayBuffer.isView(views["present"]), ArrayBuffer.isView(views["missing"]));
