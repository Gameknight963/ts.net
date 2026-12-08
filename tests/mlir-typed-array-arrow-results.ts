export {};

const make = (length: number) => {
    const words = new Uint16Array(length);
    const signed = new Int32Array(length);
    words[0] = 7;
    signed[0] = -5;
    return { words, signed };
};

const { signed: a, words: b } = make(2);
const { signed: c, words: d } = make(1);
a[0] += d[0];
console.log(a[0], b[0], c[0], d[0]);
