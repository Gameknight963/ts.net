import { strToU8 } from "../artifacts/applications/fflate-browser/index.ts";

const utf8 = strToU8("Aλ");
const latin1 = strToU8("Aÿ", true);
let utf8Sum = 0;
let latin1Sum = 0;
for (let i = 0; i < utf8.length; i++) utf8Sum += utf8[i];
for (let i = 0; i < latin1.length; i++) latin1Sum += latin1[i];
console.log(utf8.length, utf8Sum, latin1.length, latin1Sum);
