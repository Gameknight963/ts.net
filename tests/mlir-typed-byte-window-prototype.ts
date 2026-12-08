export {};

const original = Uint8Array.prototype.subarray;
Uint8Array.prototype.subarray = function (): Uint8Array {
    return new Uint8Array([91]);
};
const source = new Uint8Array([2, 3, 5]);
const copy = new Uint8Array(source.subarray(1, 3));
console.log(copy[0], copy.length);
Uint8Array.prototype.subarray = original;
