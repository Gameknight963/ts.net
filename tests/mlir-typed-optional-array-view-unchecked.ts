export {};

const data = new Uint8Array([7, 9]);
function readUnchecked(bytes?: Uint8Array): number {
    return bytes![0];
}

console.log(readUnchecked(data.subarray(1)));
try { console.log(readUnchecked()); }
catch (error) { console.log(error instanceof TypeError); }
