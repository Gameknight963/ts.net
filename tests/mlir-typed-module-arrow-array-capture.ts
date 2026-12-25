export {};

const growBuffer = (data: Uint8Array, buffer?: Uint8Array): number => {
    const missing = !buffer;
    if (missing) buffer = new Uint8Array(data.length);

    const ensureSize = (length: number): void => {
        if (length > buffer!.length) {
            const grown = new Uint8Array(length);
            grown.set(buffer!);
            buffer = grown;
        }
    };

    ensureSize(data.length + 1);
    return buffer!.length * 100 + buffer![0];
};

const input = new Uint8Array([5]);
const supplied = new Uint8Array([9]);
console.log(growBuffer(input), growBuffer(input, undefined), growBuffer(input, supplied), supplied[0], supplied.length);
