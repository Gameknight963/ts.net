export {};

function fill(bytes: Uint8Array): number {
    bytes[0] = -1;
    bytes[1] = 256;
    bytes[2] = 260.9;
    bytes[3] = 0 / 0;
    bytes[0.5] = 7;
    bytes[9] = 7;
    return bytes.length;
}

const output = new Uint8Array(5.8);
console.log(output[0], output[4], output[5]);
console.log(fill(output), output[0], output[1], output[2], output[3], output[4]);
try {
    const invalid = new Uint8Array(-1);
    console.log(invalid.length);
} catch {
    console.log("invalid length");
}
