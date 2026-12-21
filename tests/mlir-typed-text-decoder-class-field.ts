class StreamDecoder {
    private readonly decoder: TextDecoder = new TextDecoder();

    decode(bytes: Uint8Array, stream: boolean): number {
        return this.decoder.decode(bytes, { stream }).length;
    }
}

const first = new StreamDecoder();
const second = new StreamDecoder();
console.log(first.decode(new Uint8Array([0xe2, 0x82]), true));
console.log(second.decode(new Uint8Array([65]), false));
console.log(first.decode(new Uint8Array([0xac]), false));
