import { ZipPassThrough } from "../artifacts/applications/fflate-browser/index.ts";

const input: Uint8Array = new Uint8Array([0, 1, 2, 31, 127, 128, 192, 255, 3]);
let outputLength: number = 0;
let outputChecksum: number = 0;
const entry = new ZipPassThrough("message.txt");
entry.ondata = (error: Error | null, chunk: Uint8Array): void => {
    if (error) throw error;
    outputLength += chunk.length;
    for (let i = 0; i < chunk.length; i++) outputChecksum += chunk[i];
};
entry.push(input, true);
console.log(outputLength, outputChecksum);
