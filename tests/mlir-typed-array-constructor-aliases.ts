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

const table = new Signed([65540, 131080, 4294967295, -4294967297, 2.75, -2.75]);
const shorts = new Words([65536, -1, +2.75, -2.75]);
const empty = new Words([]);
console.log(table[0], table[1], table[2], table[3], table[4], table[5]);
console.log(shorts[0], shorts[1], shorts[2], shorts[3], empty.length);
