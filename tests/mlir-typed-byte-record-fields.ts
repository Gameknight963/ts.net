export {};

type ExtraFields = Record<number, Uint8Array>;
type Header = { offset: number; extra?: ExtraFields };

function copyExtra(output: Uint8Array, extra?: ExtraFields): number {
    if (!extra) return -1;
    let offset = 0;
    for (const key in extra) {
        const bytes = extra[key];
        output.set(bytes, offset);
        offset += bytes.length;
    }
    return offset;
}

function headerSize(header: Header, output: Uint8Array): number {
    return header.offset + copyExtra(output, header.extra);
}

const output = new Uint8Array(4);
const input = new Uint8Array([1, 7, 8]);
console.log(headerSize({ offset: 30 }, output));
console.log(headerSize({ offset: 30, extra: undefined }, output));
console.log(headerSize({ offset: 30, extra: {} }, output));
console.log(headerSize({ offset: 12, extra: { 10: input.subarray(1), 2: new Uint8Array([3]) } }, output),
    output[0], output[1], output[2]);
