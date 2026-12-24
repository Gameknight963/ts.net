class OptionalByteListener {
    private readonly onData: (data: Uint8Array) => void;

    constructor(onData: any = undefined) {
        this.onData = onData;
    }

    push(data: Uint8Array): number {
        if (!this.onData) return data.length;
        this.onData(data);
        return data.length;
    }
}

const listener = new OptionalByteListener();
console.log(listener.push(new Uint8Array([3, 4])));
