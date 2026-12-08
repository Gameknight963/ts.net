export {};

const Bytes = Uint8Array;
const owned: Uint16Array = new Uint16Array(1);
owned[0] = 257;
const narrowed: Uint8Array = new Bytes(owned);
const bytes: Uint8Array = new Bytes({
    length: 1,
    get 0(): number {
        console.log("getter");
        return 258;
    }
});
console.log(narrowed[0], bytes[0]);
