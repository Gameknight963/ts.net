export {};

const bytes = new Uint8Array(65536);
for (let i: number = 0; i < bytes.length; ++i) {
    bytes[i] = (i * 253 + (i >>> 8)) & 255;
}

function countFlagged(data: Uint8Array): number {
    let count: number = 0;
    for (let i: number = 0; i < data.length; ++i) {
        if (data[i] & 16) ++count;
    }
    return count;
}

function work(): number {
    return countFlagged(bytes);
}

console.log(work());
