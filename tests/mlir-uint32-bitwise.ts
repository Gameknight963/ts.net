const words: Uint32Array = new Uint32Array(3);
let keyReads: number = 0;

function key(value: number): number {
    keyReads++;
    return value;
}

words[0] = 4294967295;
words[1] = 2147483648;
console.log(words[0], words[0] | 0, words[1] ^ 0, words[99] | 7);

const assigned: number = (words[key(0)] |= 2);
console.log(assigned, words[0], keyReads);

const shifted: number = (words[1] >>>= 0);
console.log(shifted, words[1]);

const missing: number = (words[99] |= 5);
const fractional: number = (words[1.5] ^= 7);
const negative: number = (words[-1] &= 3);
const nan: number = (words[0 / 0] |= 9);
console.log(missing, fractional, negative, nan, words[99], words[1.5], words[-1]);
console.log(words[0], words[1], words[2], words[99] === undefined);
