export {};

const storage = new Uint8Array([2, 3, 5]);
const view = storage.subarray(1);
const target = new Uint8Array(3);
view[0] = 23;
const result = target.set(view, 1);
console.log(typeof result, storage[1], target[1], target[2]);
const sequenceResult = (view[1] = 29, target.set(view, 1));
console.log(typeof sequenceResult, target[2]);

interface WindowOptions { dictionary?: Uint8Array; }
function copyUnderWrongGuard(options: WindowOptions, other: WindowOptions): number {
    const output = new Uint8Array(2);
    if (other.dictionary) output.set(options.dictionary!.subarray(0, 2));
    return output[0];
}

const supplied = { dictionary: new Uint8Array([7, 8]) };
console.log(copyUnderWrongGuard(supplied, supplied));
try {
    copyUnderWrongGuard({}, supplied);
    console.log("unexpected success");
} catch (error) {
    console.log(error instanceof TypeError);
}

function distinguishAbsence(options?: { dictionary?: Uint8Array | null }): number {
    const output = new Uint8Array(2);
    const prefix = options && options.dictionary && options.dictionary.subarray(0, 2);
    if (prefix) output.set(prefix);
    return prefix === null ? 2 : prefix === undefined ? 1 : output[0];
}

console.log(distinguishAbsence(), distinguishAbsence({ dictionary: null }), distinguishAbsence(supplied));

function copyFirst(target: Uint8Array, input: Uint8Array): number {
    target.set(input);
    return target[0];
}

const arrayLike = { 0: 19, length: 1 } as unknown as Uint8Array;
console.log(copyFirst(new Uint8Array(1), new Uint8Array([5])),
    copyFirst(new Uint8Array(1), arrayLike));
