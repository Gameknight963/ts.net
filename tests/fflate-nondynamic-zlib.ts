import { strToU8, zlibSync, unzlibSync } from "../artifacts/applications/fflate-browser-stock-arithmetic/index.ts";

const input = strToU8("typed zlib output: π 📄\n".repeat(4096));
const compressed = zlibSync(input, { level: 6 });
const output = unzlibSync(compressed);
const emptyOptionsOutput = unzlibSync(compressed, {});
const destination = new Uint8Array(input.length);
const suppliedOptionsOutput = unzlibSync(compressed, { out: destination });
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
