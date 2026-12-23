import { inflateSync } from "../artifacts/applications/fflate-browser/index.ts";

const compressed = new Uint8Array([
    237, 200, 183, 1, 128, 32, 0, 0, 176, 91, 177, 139, 10, 98, 125, 159,
    47, 152, 146, 49, 161, 235, 135, 113, 154, 151, 53, 110, 251, 145,
    242, 89, 174, 251, 121, 191, 63, 104, 173, 181, 214, 90, 107, 173,
    181, 214, 90, 107, 173, 181, 214, 90, 107, 173, 181, 214, 90, 107,
    173, 181, 214, 90, 107, 173, 181, 214, 90, 107, 173, 181, 214, 186,
    93, 87,
]);

const output = inflateSync(compressed);
let checksum = 0;
for (let i = 0; i < output.length; i++) checksum += output[i];
console.log(output.length, checksum);
