import { gzipSync, gunzipSync, strFromU8, strToU8 } from "../artifacts/applications/fflate-browser-stock-arithmetic/index.ts";

const input = strToU8("typed gzip output: Ï€ 📄\n".repeat(4096));
const compressed = gzipSync(input, { level: 6 });
const output = gunzipSync(compressed);
const emptyOptionsOutput = gunzipSync(compressed, {});
const destination = new Uint8Array(input.length);
const suppliedOptionsOutput = gunzipSync(compressed, { out: destination });
if (output.length !== input.length || emptyOptionsOutput.length !== input.length ||
    suppliedOptionsOutput.length !== input.length)
    throw new Error("length differs");
let checksum = 0;
for (let i = 0; i < input.length; i++) {
    if (output[i] !== input[i] || emptyOptionsOutput[i] !== input[i] ||
        suppliedOptionsOutput[i] !== input[i] || destination[i] !== input[i])
        throw new Error("byte differs at " + i);
    checksum += output[i];
}
console.log(compressed.length, output.length, checksum);

const latin1Backing = new Uint8Array(16390);
for (let i = 0; i < latin1Backing.length; i++) latin1Backing[i] = (i * 37 + 11) & 255;
const latin1Bytes = latin1Backing.subarray(2, 16388);
const latin1Text = strFromU8(latin1Bytes, true);
let latin1Checksum = 0;
for (let i = 0; i < latin1Bytes.length; i++) {
    const code = latin1Text.charCodeAt(i);
    if (code !== latin1Bytes[i]) throw new Error("Latin-1 character differs at " + i);
    latin1Checksum += code;
}
console.log(latin1Text.length, latin1Checksum);
