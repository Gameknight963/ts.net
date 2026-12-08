export {};

function transfer(target: Uint8Array, source: Uint8Array, start: number, end: number, offset: number): number {
    target.set(source.subarray(start, end), offset);
    return target[0];
}

const bytes = new Uint8Array([1, 2, 3, 4, 5, 6]);
console.log(transfer(bytes, bytes, 0, 4, 2), bytes[2], bytes[3], bytes[4], bytes[5]);
console.log(transfer(bytes, bytes, 2, 6, 0), bytes[1], bytes[2], bytes[3]);
bytes.set(bytes);

const tail = new Uint8Array([8, 9]);
bytes.set(tail);
bytes.set(tail, -0.9);
bytes.set(tail.subarray(-1.8), 0 / 0);
bytes.set(tail.subarray(4), bytes.length);
console.log(bytes[0], bytes[1], bytes[2], bytes[3], bytes[4], bytes[5]);

try {
    bytes.set(tail.subarray(4), bytes.length + 1);
} catch {
    console.log("empty outside");
}
try {
    bytes.set(tail, 1 / 0);
} catch {
    console.log("positive infinity");
}
try {
    bytes.set(tail, -1 / 0);
} catch {
    console.log("negative infinity");
}
