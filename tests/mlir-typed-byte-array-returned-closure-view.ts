function makeReader(bytes: Uint8Array): (index: number) => number {
    return (index: number): number => bytes[index];
}

const backing: Uint8Array = new Uint8Array([11, 22, 33]);
const view: Uint8Array = backing.subarray(1, 3);
const reader: (index: number) => number = makeReader(view);
backing[2] = 99;
console.log(reader(0), reader(1));
