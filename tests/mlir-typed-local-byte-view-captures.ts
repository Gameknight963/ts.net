export {};

function hash(data: Uint8Array, shift: number): number {
    const at = (index: number): number => (data[index] ^ (data[index + 1] << shift)) & 255;
    return at(0) + at(1);
}

const data = new Uint8Array([9, 10, 21, 61]);
const tail = data.subarray(1);
console.log(hash(data, 1), hash(tail, 1), hash(data.subarray(2, 2), 1));
data[2] = 7;
console.log(hash(tail, 1));
