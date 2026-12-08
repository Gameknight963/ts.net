export {};

let reads = 0;
function missing(): number {
    reads++;
    return 99;
}

function bitwise(bytes: Uint8Array): number {
    const packed = bytes[-0] | (bytes[1] << 8);
    const missingLeft = bytes[missing()] >>> 3;
    const missingRight = 8 << bytes[99];
    const missingComplement = ~bytes[99];
    const invalid = bytes[-1] | bytes[1.5] | bytes[1 / 0] | bytes[0 / 0];
    const missingKey = bytes[bytes[99]] | 0;
    console.log(bytes[99], reads, missingLeft, missingRight, missingComplement, invalid, missingKey);
    return packed;
}

console.log(bitwise(new Uint8Array([19, 201])));
