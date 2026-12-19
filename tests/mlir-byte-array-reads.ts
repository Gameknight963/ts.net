export {};

function read(view: Uint8Array, key: number): number {
    const index = +key;
    return view[index] ^ (view[index + 1] << 4) ^ (view[index + 2] << 8);
}

const bytes = new Uint8Array([3, 5, 7]);
const clamped = new Uint8ClampedArray([4, 9, 255]);
const signed = new Int8Array([-2, 11, -6]);
console.log(read(bytes, 0), read(bytes, -0), read(bytes, -1), read(bytes, 2));
console.log(read(bytes, 0.5), read(bytes, NaN), read(bytes, Infinity), read(bytes, 2 ** 32));
console.log(read(clamped as unknown as Uint8Array, 0), read(signed as unknown as Uint8Array, 0), read(bytes.subarray(1, 2), 0));
const resizable = new ArrayBuffer(5, { maxByteLength: 10 });
const view = new Uint8Array(resizable);
view[0] = 7;
view[1] = 13;
resizable.resize(1);
console.log(read(view, 0));
const shared = new Uint8Array(new SharedArrayBuffer(3));
shared[0] = 12;
shared[1] = 4;
console.log(read(shared, 0));

function readWithEffect(view: Uint8Array, effect: () => void): number {
    const a = view[0];
    effect();
    return a ^ view[1];
}
const buffer = new ArrayBuffer(2);
const detachable = new Uint8Array(buffer);
detachable[0] = 17;
detachable[1] = 2;
console.log(readWithEffect(detachable, () => { buffer.transfer(); }));
console.log(read(detachable, 0));

function readSignedIndex(view: Uint8Array, index: number): number {
    return view[index | 0];
}
console.log(readSignedIndex(bytes, 1), readSignedIndex(bytes, -1), readSignedIndex(bytes, 3));
console.log(readSignedIndex(signed as unknown as Uint8Array, 0), readSignedIndex(bytes.subarray(1), 0));
console.log(readSignedIndex(view, 1), readSignedIndex(detachable, 0), readSignedIndex(shared, 0));
resizable.resize(4);
view[1] = 23;
console.log(readSignedIndex(view, 1));
const integerProxy = new Proxy(bytes, {
    get(_target, key) { console.log("signed index", String(key)); return 29; }
});
console.log(readSignedIndex(integerProxy, -1));

const observedKeys: string[] = [];
const windowProxy = new Proxy(bytes, {
    get(_target, key) {
        observedKeys.push(String(key));
        return Number(key) + 1;
    }
});
console.log(read(windowProxy, 0), observedKeys.join(","));
