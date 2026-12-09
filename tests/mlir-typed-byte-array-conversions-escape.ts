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

const mapped = Array.from(narrowed, (value: number, index: number): number => value + index + 10);
console.log(mapped[0]);
const from = Array.from;
try {
    Array.from = (() => [42]) as typeof Array.from;
    console.log(Array.from(narrowed).join(","));
} finally {
    Array.from = from;
}

narrowed[Symbol.iterator] = () => [97].values();
console.log(Array.from(narrowed).join(","));

const originalFromCharCode = String.fromCharCode;
try {
    String.fromCharCode = () => "overridden";
    // @ts-expect-error JavaScript apply accepts the array-like byte buffer.
    console.log(String.fromCharCode.apply(null, narrowed));
    console.log(String.fromCharCode(65));
} finally {
    String.fromCharCode = originalFromCharCode;
}
