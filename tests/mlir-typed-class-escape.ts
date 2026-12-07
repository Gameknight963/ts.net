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
