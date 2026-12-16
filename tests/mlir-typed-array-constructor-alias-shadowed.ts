export {};

type ByteArrayConstructor = { new(length: number): Uint8Array };

function makeBytes(Uint8Array: ByteArrayConstructor): Uint8Array {
    return new Uint8Array(0);
}

console.log(makeBytes(Uint8Array).length);
