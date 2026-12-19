export {};

function hash3(bytes: Uint8Array, i: number): number {
    return (bytes[i] ^ (bytes[i + 1] << 3) ^ (bytes[i + 2] << 7)) & 32767;
}

function wide(bytes: Uint8Array, i: number): number {
    return bytes[i - 1] ^ (bytes[i] << 2) ^ (bytes[i + 2] << 4) ^ (bytes[i + 3] << 6);
}

function reverse(bytes: Uint8Array, i: number): number {
    return bytes[i] ^ (bytes[i - 1] << 2) ^ (bytes[i + 1] << 5);
}

function optional(bytes: Uint8Array, i?: number): number {
    return bytes[i!] ^ (bytes[i! + 1] << 2) ^ (bytes[i! + 2] << 5);
}

function mutationBetween(bytes: Uint8Array, i: number): number {
    const first: number = bytes[i] | 0;
    bytes[i + 1] = 99;
    return first ^ (bytes[i + 1] << 1);
}

function change(bytes: Uint8Array): void { bytes[1] = 77; }

function callBetween(bytes: Uint8Array, i: number): number {
    const first: number = bytes[i] | 0;
    change(bytes);
    return first ^ (bytes[i + 1] << 1);
}

function check(bytes: Uint8Array, size: number, index: number): void {
    console.log(size, index, hash3(bytes, index), wide(bytes, index), reverse(bytes, index));
}

for (let size = 0; size <= 5; size++) {
    const bytes: Uint8Array = new Uint8Array(size);
    for (let j = 0; j < size; j++) bytes[j] = (j + 1) * 17;
    check(bytes, size, -2); check(bytes, size, -1); check(bytes, size, -0);
    check(bytes, size, 0); check(bytes, size, 1); check(bytes, size, 2);
    check(bytes, size, 0.5); check(bytes, size, NaN); check(bytes, size, Infinity);
    check(bytes, size, -Infinity); check(bytes, size, 2 ** 32);
}

const changed: Uint8Array = new Uint8Array([17, 34, 51, 68]);
console.log(optional(changed), optional(changed, 1));
console.log(mutationBetween(changed, 0), changed[1]);
console.log(callBetween(changed, 0), changed[1]);
