export {};

function makeTables(extraBits: Uint8Array, start: number) {
    const bases = new Uint16Array(5);
    for (let i = 0; i < bases.length; i++) {
        bases[i] = start += 1 << extraBits[i - 1];
    }
    const reverse = new Int32Array(bases[bases.length - 1]);
    for (let i = 1; i < bases.length - 1; i++) {
        for (let j = bases[i]; j < bases[i + 1]; j++) {
            reverse[j] = ((j - bases[i]) << 5) | i;
        }
    }
    return { bases, reverse };
}

const tables = makeTables(new Uint8Array([0, 0, 1, 1]), 1);
console.log(tables.bases[4], tables.reverse[6], tables.reverse[7], tables.reverse[8]);

function value(): number {
    console.log("ignored write evaluated");
    return 7;
}

const words = new Uint16Array(2);
const alias = words;
alias[0] = 65537;
words[1] = -2;
words[-1] = value();
words[0.5] = value();
console.log(words[0], alias[1], words[-1], words[0.5], words[2]);

const signed = new Int32Array(2);
signed[0] = 4294967295;
signed[1] = 1 / 0;
console.log(signed[0], signed[1]);
const truncated = new Uint16Array(-0.5);
const missing = new Int32Array(truncated[0]);
console.log(truncated.length, missing.length);
for (let index = truncated[0]; 2 > index; index++) {
    signed[index] = 42;
}
for (let index = words[0]; 2 >= index; index++) {
    if (index === 1) continue;
    signed[index - 2] = 17;
}
console.log(signed[0], signed[1]);
try {
    const invalid = new Int32Array(-1);
    console.log(invalid.length);
} catch {
    console.log("invalid length");
}
