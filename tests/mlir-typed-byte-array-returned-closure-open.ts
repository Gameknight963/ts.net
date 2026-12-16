function makeReader(bytes: Uint8Array): (index: number) => number {
    return (index: number): number => bytes[index];
}

function invoke(factory: (bytes: Uint8Array) => (index: number) => number,
    bytes: Uint8Array): number {
    const reader: (index: number) => number = factory(bytes);
    return reader(0);
}

console.log(invoke(makeReader, new Uint8Array([11])));
