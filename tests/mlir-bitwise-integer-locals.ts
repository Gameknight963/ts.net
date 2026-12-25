function rotateBits(value: number, count: number): number {
    let bits = value;
    for (let index = 0; index < count; index++) {
        bits = (bits << 1) | (bits >>> 31);
        bits ^= index;
    }
    return bits >>> 0;
}

function fractionalWrite(value: number): number {
    let bits = value;
    bits += 0.5;
    return bits & 255;
}

function visibleUnsignedAssignment(value: number): number {
    let bits = 0;
    return bits >>>= value;
}

function foldedIntegerConstants(): number {
    return (3.75 | 0) + (-3.75 | 0) + (2147483647 | 0) + (-2147483648 | 0);
}

function wideIntegerLocal(value: number): number {
    let bits = 4294967296;
    bits = value;
    return bits | 0;
}

function bitwiseArrayRead(index: number): number {
    const values = new Uint32Array(2);
    values[0] = 0x80000000;
    values[1] = 0xffffffff;
    let bits = values[index];
    return bits | 0;
}

function capturedByteShifts(data: Uint8Array, index: number): number {
    const shift = 3;
    const mask = 15;
    const hash = (i: number) => (data[i] ^ (data[i + 1] << shift) ^ (data[i + 2] << (shift * 2))) & mask;
    return hash(index);
}

console.log(
    rotateBits(0x7fffffff, 1),
    rotateBits(0x80000000, 1),
    rotateBits(0xffffffff, 17),
    rotateBits(NaN, 4),
    rotateBits(Infinity, 4),
    fractionalWrite(2.5),
    visibleUnsignedAssignment(0),
    foldedIntegerConstants(),
    wideIntegerLocal(3.5),
    bitwiseArrayRead(0),
    bitwiseArrayRead(1),
    bitwiseArrayRead(-1),
    bitwiseArrayRead(0.5),
    capturedByteShifts(new Uint8Array([7, 13, 29]), 0),
);
