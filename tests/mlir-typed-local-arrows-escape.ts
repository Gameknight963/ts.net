export {};

function readAndReturn(data: Uint8Array): (i: number) => number {
    const immediate = (i: number): number => data[i] | 0;
    const offset = immediate(0);
    return (i: number): number => (data[i] | 0) + offset;
}

const bytes: Uint8Array = new Uint8Array([3, 4, 5]);
const read = readAndReturn(bytes);
bytes[1] = 20;
console.log(read(1));
