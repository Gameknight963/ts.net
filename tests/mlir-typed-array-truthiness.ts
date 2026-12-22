function byteArrayTruthy(value: Uint8Array): number {
    return value ? value.length + 1 : 0;
}

function wordArrayTruthy(value: Uint16Array): number {
    return value ? value.length + 1 : 0;
}

function intArrayTruthy(value: Int32Array): number {
    return value ? value.length + 1 : 0;
}

function byteArrayIfTruthy(value: Uint8Array): number {
    if (value) return value.length + 1;
    return 0;
}

function byteArrayNotFalsy(value: Uint8Array): number {
    return !value ? 0 : value.length + 1;
}

function optionalByteArrayTruthy(value?: Uint8Array): number {
    return value ? value.length + 1 : 0;
}

console.log(
    byteArrayTruthy(new Uint8Array(0)),
    byteArrayTruthy(new Uint8Array(3)),
    wordArrayTruthy(new Uint16Array(0)),
    wordArrayTruthy(new Uint16Array(2)),
    intArrayTruthy(new Int32Array(0)),
    intArrayTruthy(new Int32Array(4)),
    byteArrayIfTruthy(new Uint8Array(0)),
    byteArrayNotFalsy(new Uint8Array(0)),
    optionalByteArrayTruthy(),
    optionalByteArrayTruthy(new Uint8Array(0)),
);

const chooseOptionalBytes = (value?: Uint8Array): Uint8Array => value || new Uint8Array(0);
const missingBytes = chooseOptionalBytes();
const emptyBytes = chooseOptionalBytes(new Uint8Array(0));
const parentBytes = new Uint8Array([3, 7, 9]);
const windowBytes = chooseOptionalBytes(parentBytes.subarray(1, 2));
windowBytes[0] = 8;
console.log(missingBytes.length, emptyBytes.length, parentBytes[1], windowBytes.length);

const chooseOptionalBytesBlock = (value?: Uint8Array): Uint8Array => {
    return value || new Uint8Array(0);
};
const blockMissingBytes = chooseOptionalBytesBlock();
const blockParentBytes = new Uint8Array([4, 5]);
const blockWindowBytes = chooseOptionalBytesBlock(blockParentBytes.subarray(1));
blockWindowBytes[0] = 6;
console.log(blockMissingBytes.length, blockParentBytes[1], blockWindowBytes.length);
