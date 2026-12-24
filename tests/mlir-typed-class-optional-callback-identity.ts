type ByteHandler = (data: Uint8Array) => void;

class ByteStream {
    ondata?: ByteHandler;

    constructor(ondata?: ByteHandler) {
        this.ondata = ondata;
    }
}

const missing = new ByteStream();
console.log(missing.ondata === undefined);
