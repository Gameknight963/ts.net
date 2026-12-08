export {};

function makeReader(data: Uint8Array): (index: number) => number {
    return (index: number): number => data[index];
}

const bytes = new Uint8Array([1, 2, 3]);
const reader = makeReader(bytes.subarray(1));
bytes[1] = 9;
console.log(reader(0));
