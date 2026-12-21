const original = TextDecoder.prototype.decode;
TextDecoder.prototype.decode = function (): string { return "changed"; };

class PatchedDecoder {
    private readonly decoder: TextDecoder = new TextDecoder();

    decode(bytes: Uint8Array): string {
        return this.decoder.decode(bytes);
    }
}

console.log(new PatchedDecoder().decode(new Uint8Array([65])));
TextDecoder.prototype.decode = original;
