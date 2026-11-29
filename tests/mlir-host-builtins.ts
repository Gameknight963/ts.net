/// <reference lib="esnext" />
export {};
const half = new Float16Array([1.5, -0, 65504]);
const signed = new BigInt64Array([1n, -2n]), unsigned = new BigUint64Array([3n]);
console.log(half.join("|"), Object.is(half[1], -0), signed.join("|"), unsigned[0].toString());
const shared = new Int32Array(new SharedArrayBuffer(8));
console.log(Atomics.add(shared, 0, 4), Atomics.load(shared, 0), Atomics.compareExchange(shared, 0, 4, 7));
console.log(globalThis.Math === Math, globalThis.TextEncoder === TextEncoder);
(globalThis as any).__mlir_host_check = 12;
console.log((globalThis as any).__mlir_host_check, delete (globalThis as any).__mlir_host_check);
const Encoder = TextEncoder, saved = Encoder.prototype.encode;
Encoder.prototype.encode = function() { return new Uint8Array([65]); };
console.log(new TextDecoder().decode(new Encoder().encode("ignored")));
Encoder.prototype.encode = saved;
console.log(new TextDecoder().decode(new Encoder().encode("restored")));
async function main(): Promise<void> {
    const blob = new Blob(["hello"], { type: "text/plain" });
    const file = new File([blob], "note.txt", { type: blob.type });
    const request = new Request("https://example.test/path", { method: "POST", body: blob });
    const response = new Response(file, { headers: { "x-test": "value" } });
    console.log(file.name, file.size, request.method, await request.text(), response.headers.get("x-test"), await response.text());
    console.log(typeof fetch, typeof crypto.subtle.digest, crypto instanceof Crypto, typeof CryptoKey, typeof SubtleCrypto);
    const error = new DOMException("message", "AbortError"); console.log(error.name, error.message, error instanceof Error);
}
main();
