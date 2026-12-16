function makeReader(bytes: Uint8Array): (index: number) => number {
    return (index: number): number => bytes[index];
}

const backing: Uint8Array = new Uint8Array([11, 22, 33]);
const reader: (index: number) => number = makeReader(backing);
const other: Uint8Array = new Uint8Array([44, 55]);
const otherReader: (index: number) => number = makeReader(other);
backing[1] = 99;
console.log(reader(0), reader(1), reader(2), otherReader(0), otherReader(1));
