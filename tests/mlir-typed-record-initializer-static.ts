export {};

const input = new Uint8Array([3, 9]);

function make(bytes: Uint8Array) {
    const words = new Uint16Array(bytes.length);
    words[0] = bytes[1];
    return { words };
}

function read(): number {
    const { words } = make(input);
    return words[0];
}

console.log(read(), read());
