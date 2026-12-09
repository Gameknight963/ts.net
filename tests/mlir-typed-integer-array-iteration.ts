export {};

function makeBytes(size: number): Uint8Array {
    console.log("make bytes", size);
    const bytes = new Uint8Array(size);
    if (size > 1) {
        bytes[0] = 1;
        bytes[1] = 2;
    }
    return bytes;
}

function scanBytes(): number {
    let bytes = makeBytes(3);
    const original = bytes;
    let count: number = 0;
    for (const byte of bytes) {
        if (byte === 1) {
            bytes = makeBytes(1);
            original[2] = 258;
        }
        count += byte;
    }
    for (const byte of makeBytes(0)) count += byte + 100;
    console.log(original[original.length], bytes.length);
    return count;
}

function scanWide(): number {
    const words = new Uint16Array(2);
    words[0] = 65535;
    words[1] = 65538;
    const signed = new Int32Array(2);
    signed[0] = -1;
    signed[1] = -2147483648;
    const unsigned = new Uint32Array(2);
    unsigned[0] = 4294967295;
    let total: number = 0;
    for (let value of words) {
        value += 1;
        total += value;
    }
    for (const value of signed) total += value;
    for (const value of unsigned) {
        if (value === 0) break;
        total += value;
    }
    return total;
}

console.log(scanBytes(), scanWide());
