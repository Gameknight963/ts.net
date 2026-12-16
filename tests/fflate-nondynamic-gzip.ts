import { gzipSync, strToU8 } from "../artifacts/applications/fflate-browser-stock-arithmetic/index.ts";

const input = strToU8("typed gzip output: Ï€ 📄\n".repeat(4096));
const compressed = gzipSync(input, { level: 6 });
let checksum = 0;
for (let i = 0; i < input.length; i++) checksum += input[i];
console.log(compressed.length, input.length, checksum);
