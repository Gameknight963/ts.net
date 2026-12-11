export {};

type ExtraFields = Record<number, Uint8Array>;

function copyFields(target: Uint8Array, fields: ExtraFields): number {
    let offset = 0;
    for (const key in fields) {
        const bytes = fields[key];
        target.set(bytes, offset);
        offset += bytes.length;
    }
    return offset;
}

function copyOptionalFields(target: Uint8Array, fields?: ExtraFields): number {
    if (!fields) return -1;
    return copyFields(target, fields);
}

function copyHeader(target: Uint8Array, fields?: ExtraFields): number {
    return copyOptionalFields(target, fields);
}

const output = new Uint8Array(4);
const backing = new Uint8Array([1, 7, 8]);
console.log(copyHeader(output));
console.log(copyHeader(output, undefined));
console.log(copyHeader(output, {}));
console.log(copyHeader(output, { 10: backing.subarray(1), 2: new Uint8Array([3]) }),
    output[0], output[1], output[2]);
