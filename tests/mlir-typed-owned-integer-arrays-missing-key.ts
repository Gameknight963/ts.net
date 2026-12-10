export {};

const source = new Uint16Array(1);
const output = new Int32Array(1);
for (let index = source[0]; index < 1; index++) {
    index = source[99];
    output[index] = 7;
}
console.log(output[source[99]], output[0]);

function observeMissingIndex(table: Uint16Array, keys: Uint8Array): number {
    return table[keys[99]];
}
function updateMissingIndex(): number {
    const keys = new Uint8Array(1);
    const table = new Uint16Array(1);
    ++table[keys[99]];
    return observeMissingIndex(table, keys);
}

console.log(updateMissingIndex());
