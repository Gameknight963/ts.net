export {};

class Uint16Array {
    readonly length: number;

    constructor(length: number) {
        this.length = length + 10;
    }
}

const Words = Uint16Array;
const value = new Words(2);
console.log(value.length);
