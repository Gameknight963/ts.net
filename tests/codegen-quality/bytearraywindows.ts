export {};

const bytes = new Uint8Array(65536);
for (let i: number = 0; i < bytes.length; ++i) {
    bytes[i] = (i * 253 + (i >>> 8)) & 255;
}

function hashWindows(data: Uint8Array): number {
    let sum: number = 0;
    for (let i: number = 0; i + 2 < data.length; ++i) {
        sum += data[i] ^ (data[i + 1] << 3) ^ (data[i + 2] << 6);
    }
    return sum;
}

function work(): number {
    return hashWindows(bytes);
}

console.log(work());
