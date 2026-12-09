export {};

function decodeBeforeInitialization(): string { return decoder.decode(argument()); }
function argument(): Uint8Array { console.log("argument"); return new Uint8Array([65]); }
try { console.log(decodeBeforeInitialization()); } catch { console.log("uninitialized"); }

const decoder = new TextDecoder();
console.log(decodeBeforeInitialization());

const first = new Uint8Array([0xef, 0xbb]);
const second = new Uint8Array([0xbf, 0xe2, 0x82]);
const last = new Uint8Array([0xac]);
console.log(decoder.decode(first, { stream: true }).length);
console.log(decoder.decode(second, { stream: true }).length);
const other = new TextDecoder("utf-8");
console.log(other.decode(first).charCodeAt(0));
console.log(decoder.decode(last).charCodeAt(0), decoder.decode().length);

const withBom = new Uint8Array([0xef, 0xbb, 0xbf, 66]);
console.log(decoder.decode(withBom), decoder.decode(first, { stream: true }).length);
console.log(decoder.decode().charCodeAt(0), decoder.decode(withBom));

const bytes = new Uint8Array([70, 71, 72]);
const view = bytes.subarray(1, 2);
const detected = typeof TextDecoder !== "undefined" && new TextDecoder();
if (detected) console.log(detected.decode(view, { stream: (bytes[1] = 73, true) }));
console.log(decoder.decode(undefined, { stream: false }).length);
console.log(new TextDecoder().decode(bytes));
