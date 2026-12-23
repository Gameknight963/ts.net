import { ZipPassThrough } from "../artifacts/applications/fflate-browser/index.ts";

const input: Uint8Array = new Uint8Array([0, 1, 2, 31, 127, 128, 192, 255, 3]);
const entry = new ZipPassThrough("message.txt");
entry.ondata = (error: Error | null, chunk: Uint8Array): void => {
    if (error) throw error;
    console.log(chunk.length);
};
entry.push(input, true);
console.log(entry.crc);
