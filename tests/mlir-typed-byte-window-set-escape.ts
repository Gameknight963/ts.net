export {};

const storage = new Uint8Array([2, 3, 5]);
const view = storage.subarray(1);
const target = new Uint8Array(3);
view[0] = 23;
const result = target.set(view, 1);
console.log(typeof result, storage[1], target[1], target[2]);
const sequenceResult = (view[1] = 29, target.set(view, 1));
console.log(typeof sequenceResult, target[2]);
