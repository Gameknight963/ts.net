export {};

let lengths = 0;
function length(): number {
    lengths++;
    return 2;
}

function allocate() {
    const words = new Words(length());
    const signed = new Signed(words.length);
    words[0] = 65537;
    signed[1] = 4294967295;
    return { words, signed };
}

try {
    const result = allocate();
    console.log(result.words[0]);
} catch {
    console.log("uninitialized", lengths);
}

const Words = Uint16Array, Signed = Int32Array;
const { words, signed } = allocate();
console.log(words[0], signed[1], lengths);
