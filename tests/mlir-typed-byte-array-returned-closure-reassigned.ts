function makeReader(bytes: Uint8Array): (index: number) => number {
    const reader: (index: number) => number = (index: number): number => bytes[index];
    bytes = new Uint8Array([7]);
    return reader;
}

const input: Uint8Array = new Uint8Array([11]);
const reader: (index: number) => number = makeReader(input);
console.log(reader(0));
