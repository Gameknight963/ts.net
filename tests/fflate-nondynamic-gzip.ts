import { gzipSync, gunzipSync, strToU8 } from "../artifacts/applications/fflate-browser-stock-arithmetic/index.ts";

const input = strToU8("typed gzip output: Ï€ 📄\n".repeat(4096));
const compressed = gzipSync(input, { level: 6 });
const output = gunzipSync(compressed);
const emptyOptionsOutput = gunzipSync(compressed, {});
if (output.length !== input.length || emptyOptionsOutput.length !== input.length)
    throw new Error("length differs");
let checksum = 0;
for (let i = 0; i < input.length; i++) {
    if (output[i] !== input[i] || emptyOptionsOutput[i] !== input[i])
        throw new Error("byte differs at " + i);
    checksum += output[i];
}
console.log(compressed.length, output.length, checksum);
