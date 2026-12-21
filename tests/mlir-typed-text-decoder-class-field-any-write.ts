class MutableDecoder {
    private readonly decoder: TextDecoder = new TextDecoder();

    decode(bytes: Uint8Array): string {
        return this.decoder.decode(bytes);
    }
}

const decoder = new MutableDecoder();
(decoder as any).decoder = { decode: (): string => "replacement" };
console.log(decoder.decode(new Uint8Array([65])));
