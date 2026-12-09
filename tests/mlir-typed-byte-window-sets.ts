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

function prefix(buffer: Uint8Array, end: number, copy: boolean): Uint8Array {
    return copy ? new Uint8Array(buffer.subarray(0, end)) : buffer.subarray(0, end);
}

function writeFirst(buffer: Uint8Array, item: number): number {
    buffer[0] = item;
    return buffer[0];
}

function bound(label: string, value: number): number { console.log(label); return value; }

const buffer = new Uint8Array([7, 8, 9, 10, 11]);
const aliased = prefix(buffer, -1, false);
const copied = prefix(buffer, -1, true);
const inner = aliased.subarray(bound("start", 1), bound("end", 3));
const snapshot = new Uint8Array(inner);
inner[0] = 23;
inner[2] = 50;
copied[1] = 51;
console.log(buffer[1], aliased[1], copied[1], snapshot[0], inner[2], buffer[3]);
console.log(writeFirst(buffer, 34), writeFirst(inner, 42), buffer[0], buffer[1]);

const from = buffer.subarray(0, 3);
const to = buffer.subarray(1, 5);
to.set(from, bound("offset", 0));
console.log(buffer[0], buffer[1], buffer[2], buffer[3], buffer[4]);
from.set(to.subarray(0, 3));
console.log(buffer[0], buffer[1], buffer[2], buffer[3], buffer[4]);

const empty = inner.subarray(9, 1 / 0);
const whole = inner.subarray(-1 / 0, undefined);
console.log(empty.length, empty[0], whole.length, whole[0], inner.subarray(0 / 0).length);

function forwardCopy(bytes: Uint8Array, starts: Uint8Array, key: number, end: number, distance: number): number {
    let i = starts[key];
    for (; i < end; ++i) bytes[i] = bytes[i - distance];
    return i;
}

function reportCopy(start: number, key: number, end: number, distance: number): number {
    const target = new Uint8Array([1, 2, 3, 4, 5, 6, 7, 8]);
    const starts = new Uint8Array(1);
    starts[0] = start;
    const finish = forwardCopy(target, starts, key, end, distance);
    console.log(finish, target[0], target[1], target[2], target[3], target[4], target[5], target[6], target[7]);
    return target.length;
}

reportCopy(1, 0, 8, 1);
reportCopy(3, 0, 8, 3);
reportCopy(4, 0, 6, 4);
reportCopy(2, 0, 8, 0);
reportCopy(2, 0, 8, -1);
reportCopy(2, 0, 8, 1.5);
reportCopy(2, 0, 10, 3);
reportCopy(2, 0, 2, 1);
reportCopy(2, 1, 8, 1);
reportCopy(2, 0, 0 / 0, 1);
