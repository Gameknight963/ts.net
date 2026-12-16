export {};

function makeRecord(copy: boolean, source: Uint8Array): { bytes: Uint8Array } {
    if (copy) return { bytes: new Uint8Array(source.subarray(1, 3)) };
    return { bytes: source.subarray(1, 3) };
}

const source = new Uint8Array([10, 20, 30]);
const record = makeRecord(true, source);
console.log(String.fromCharCode(...record.bytes).charCodeAt(0));
