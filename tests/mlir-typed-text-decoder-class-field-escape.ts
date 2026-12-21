class EscapingDecoder {
    private readonly decoder: TextDecoder = new TextDecoder();

    getDecoder(): TextDecoder {
        return this.decoder;
    }
}

console.log(new EscapingDecoder().getDecoder().decode(new Uint8Array([65])));
