import { strFromU8 } from "../artifacts/applications/fflate-browser/index.ts";

const backing = new Uint8Array([0, 65, 66, 0]);
const view = backing.subarray(1, 3);
backing[1] = 67;

console.log(strFromU8(view), strFromU8(backing), strFromU8(backing.subarray(3, 3)), strFromU8(view, true));
