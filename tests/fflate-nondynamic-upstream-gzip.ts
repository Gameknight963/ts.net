import { gzipSync } from "../artifacts/applications/fflate-browser/index.ts";

const input = new Uint8Array([0, 1, 2, 3, 4, 5, 255, 254, 253, 252, 251, 250]);
const compressed = gzipSync(input, { level: 6, mtime: 0 });
let checksum = 0;
for (let i = 0; i < compressed.length; i++) checksum += compressed[i];
console.log(compressed.length, checksum);
