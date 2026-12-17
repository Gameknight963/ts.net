import { gzipSync, gunzipSync, strToU8 } from "../artifacts/applications/fflate/tsnet-index.browser";

const text = "typed fflate browser roundtrip π ".repeat(24);
const input = strToU8(text);
const compressed = gzipSync(input);
const output = gunzipSync(compressed);
let checksum = 0;
let equal = output.length === input.length;
for (let i = 0; i < input.length; i++) {
    if (output[i] !== input[i]) equal = false;
    checksum += output[i];
}
console.log(equal, output.length, checksum, compressed.length);
