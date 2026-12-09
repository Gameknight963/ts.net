export {};

const source = new Uint8Array([2, 3, 5]);
const view = source.subarray(1, 3);
const copy = new Uint8Array(view);
view[0] = 23;
console.log(source[1], copy[0], view.length);
console.log(view === source.subarray(1, 3), view.byteOffset);
