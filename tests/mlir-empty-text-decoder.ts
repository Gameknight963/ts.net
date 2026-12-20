export {};

const decoder = new TextDecoder();

const prefix = new Uint8Array([0xe2]);
console.log(decoder.decode(prefix, { stream: true }).length);
const empty = new Uint8Array(0);
const readEmptyLength = (): number => empty.length;
class First {
    value = 3;
    read(): number { return this.value; }
}
class Second {
    static read(): number { return 5; }
}
const table = (() => {
    const values = new Int32Array(8);
    for (let i = 0; i < values.length; i++) values[i] = i * 3;
    return values;
})();
console.log(decoder.decode(empty, { stream: true }).length);
const suffix = new Uint8Array([0x82, 0xac]);
console.log(decoder.decode(suffix).charCodeAt(0), readEmptyLength(), table[7],
    new First().read(), Second.read());
