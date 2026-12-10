export {};

class Reader {
    readonly value: number = 5;
    read(): number { return this.value; }
}

const reader = new Reader();
const read = reader.read;
reader.read = (): number => 9;
console.log(read.call(reader));
console.log(reader.read());

class CallbackReader {
    callback: (value: number) => number;

    constructor(callback: (value: number) => number) {
        this.callback = callback;
    }

    read(value: number): number { return this.callback(value); }
}

const callbackReader = new CallbackReader((value: number): number => value + 1);
function replaceCallback(): number {
    callbackReader.callback = (value: number): number => value * 10;
    return 4;
}
console.log(callbackReader.callback(replaceCallback()), callbackReader.read(3));
