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

function bitwiseView(bytes: Uint8Array): number {
    const view = bytes.subarray(1, 3);
    bytes[1] = 250;
    const packed = view[-0] | (view[1] << 8);
    const outside = view[2] | view[missing()] | view[-1] | view[1.5] | view[1 / 0] | view[0 / 0];
    const empty = view.subarray(2)[0] | 0;
    const integerKey = view[(bytes[0] | 0) & 1] | 0;
    console.log(view[2], reads, outside, empty, ~view[99], view[view[99]] | 0, integerKey);
    return packed;
}

console.log(bitwiseView(new Uint8Array([7, 10, 180, 255])));
