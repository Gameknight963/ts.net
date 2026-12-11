export {};

type ExtraFields = Record<string, Uint8Array>;

function copyFields(target: Uint8Array, fields?: ExtraFields): number {
    let offset = 0;
    for (const key in fields) {
        const bytes = fields[key];
        target.set(bytes, offset);
        offset += bytes.length;
    }
    return offset;
}

const output = new Uint8Array(4);
const backing = new Uint8Array([1, 7, 8]);
console.log(copyFields(output));
console.log(copyFields(output, undefined));
console.log(copyFields(output, {}));
console.log(copyFields(output, { 10: backing.subarray(1), 2: new Uint8Array([3]) }),
    output[0], output[1], output[2]);
