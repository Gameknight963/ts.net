export {};

const original = TextDecoder.prototype.decode;
TextDecoder.prototype.decode = function (): string { return "overridden"; };
const decoder = new TextDecoder();
console.log(decoder.decode(new Uint8Array([65]), { stream: true }));
TextDecoder.prototype.decode = original;
console.log(decoder.decode(new Uint8Array([66])));
