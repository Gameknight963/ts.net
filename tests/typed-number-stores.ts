export {};
function readByte(target: ArrayLike<number>, key: number): number { return target[key]; }
const byteBuffer = new ArrayBuffer(4, { maxByteLength: 8 });
const bytes = new Uint8Array(byteBuffer, 1);
const signedBytes = new Int8Array(byteBuffer, 1);
bytes[0] = 255;
for (const key of [-0, 0.5, -1, NaN, Infinity, 4294967296])
    console.log(readByte(bytes, key), readByte(signedBytes, key));
byteBuffer.resize(1);
console.log(readByte(bytes, 0));
byteBuffer.resize(4);
bytes[1] = 200;
console.log(readByte(bytes, 1), readByte(signedBytes, 1));
byteBuffer.transfer();
console.log(readByte(bytes, 1));
function write(view: any, index: number, value: number): void { view[index] = value; }
function writeKey(view: any, key: any, value: number): void { view[key] = value; }
const constructors: any[] = [Int8Array, Uint8Array, Uint8ClampedArray, Int16Array, Uint16Array, Int32Array, Uint32Array, Float32Array, Float64Array];
if ((globalThis as any).Float16Array) constructors.push((globalThis as any).Float16Array);
for (const Constructor of constructors) {
    const view = new Constructor(1);
    for (const value of [-2147483649, -3, -0, 0, 0.5, 1.5, 2.5, 254.5, 255.5, 300, 4294967297, NaN, Infinity, -Infinity, undefined as unknown as number]) {
        write(view, 0, value);
        console.log(Constructor.name, view[0], Object.is(view[0], -0), Number.isNaN(view[0]));
    }
    for (const index of [-1, 0.5, NaN, Infinity, -Infinity, 2147483648]) {
        write(view, index, 7);
        console.log(Object.hasOwn(view, String(index)), view[0]);
    }
    write(view, -0, 9);
    console.log('zero', view[0]);
    write(view, undefined as unknown as number, 11);
    console.log('missing index', view.undefined, Object.hasOwn(view, 'undefined'));
}
const littleEndian = new Uint8Array(new Uint16Array([1]).buffer)[0] === 1;
const floatConstructors: any[] = [Float32Array, Float64Array];
if ((globalThis as any).Float16Array) floatConstructors.push((globalThis as any).Float16Array);
for (const Constructor of floatConstructors) {
    for (const value of [-0, 0, 1, 1 / 3, 2 ** -24, 2 ** 24 + 1, Infinity, -Infinity, NaN]) {
        const actual = new Constructor(1);
        write(actual, 0, value);
        const expected = new ArrayBuffer(Constructor.BYTES_PER_ELEMENT);
        const reference: any = new DataView(expected);
        reference['setFloat' + (Constructor.BYTES_PER_ELEMENT * 8)](0, value, littleEndian);
        const first = new Uint8Array(actual.buffer), second = new Uint8Array(expected);
        let equal = first.length === second.length;
        for (let i = 0; i < first.length; i++) equal = equal && first[i] === second[i];
        console.log('same float bytes', Constructor.name, equal, Object.is(actual[0], -0));
    }
}
for (const view of [new BigInt64Array(1), new BigUint64Array(1)]) {
    for (const index of [0, 1, -1, 0.5, NaN, Infinity]) {
        try { write(view, index, 3); } catch (error) { console.log(error instanceof TypeError); }
        try { write(view, index, undefined as unknown as number); } catch (error) { console.log(error instanceof TypeError); }
    }
    write(view, undefined as unknown as number, 13);
    console.log((view as any).undefined);
}
const events: string[] = [];
const ordinary: any = [1, 2];
write(ordinary, 3, 7);
write(ordinary, 0, undefined as unknown as number);
console.log(ordinary.length, ordinary[0], ordinary[3]);
const proxy: any = new Proxy(new Uint8Array(1), { set(target, key, value) { events.push(String(key) + ':' + value); return true; } });
write(proxy, 0, 15);
console.log(events.join(','));
const view: any = new Uint8Array(1);
Object.setPrototypeOf(view, {
    set undefined(value: number) { events.push('missing:' + value); },
    set 0(value: number) { events.push('index:' + value); }
});
write(view, undefined as unknown as number, 16);
write(view, 0, 17);
writeKey(view, '-0', 18);
writeKey(view, { toString() { events.push('key'); return '0'; } }, 19);
console.log(view[0], events.join(','));
const detached = new ArrayBuffer(8), detachedView = new Uint32Array(detached);
(detached as any).transfer();
write(detachedView, 0, 1);
console.log(detachedView[0]);
const detachedBig = new ArrayBuffer(8), detachedBigView = new BigInt64Array(detachedBig);
(detachedBig as any).transfer();
try { write(detachedBigView, 0, 1); } catch (error) { console.log(error instanceof TypeError); }
const BufferConstructor: any = ArrayBuffer;
const growing = new BufferConstructor(4, { maxByteLength: 16 });
const growingView = new Uint32Array(growing);
growingView[3] = (growing.resize(16), 20);
console.log(growingView[3]);
growingView[0] = (growing.resize(0), 21);
console.log(growingView[0], growingView.length);
const lateDetach = new ArrayBuffer(4), lateView = new Uint32Array(lateDetach);
lateView[0] = ((lateDetach as any).transfer(), 22);
console.log(lateView[0]);
for (const bigint of [false, true]) {
    const buffer = new ArrayBuffer(8);
    const target: any = bigint ? new BigInt64Array(buffer) : new Float64Array(buffer);
    target[0] = { valueOf() { (buffer as any).transfer(); return bigint ? 23n : 23; } };
    console.log('detach during conversion', target[0]);
}
const convertedBuffer = new BufferConstructor(0, { maxByteLength: 8 });
const convertedView: any = new Uint32Array(convertedBuffer);
convertedView[1] = { valueOf() { convertedBuffer.resize(8); return 24; } };
console.log('grow during conversion', convertedView[1]);
convertedView[0] = { valueOf() { convertedBuffer.resize(0); return 25; } };
console.log('shrink during conversion', convertedView[0]);

function writeSequence(target: { [index: number]: number }, limit: number, start: number, step: number): void {
    for (let i = 0; i < limit; i++) target[i] = start + i * step;
}

function writeThree(target: { [index: number]: number }, start: number, step: number): void {
    for (let i = 0; i < 3; i++) target[i] = start + i * step;
}

const sequenceBuffer = new ArrayBuffer(12);
const signedSequence = new Int32Array(sequenceBuffer);
const unsignedSequence = new Uint32Array(sequenceBuffer);
writeSequence(signedSequence, 2.5, 4294967295, -2147483647.5);
console.log('native words', signedSequence[0], signedSequence[1], signedSequence[2],
    unsignedSequence[0], unsignedSequence[1], unsignedSequence[2]);
writeSequence(unsignedSequence, 0, 100, 1);
writeSequence(unsignedSequence, -1, 100, 1);
console.log('unchanged words', unsignedSequence[0], unsignedSequence[1], unsignedSequence[2]);
writeThree(signedSequence, -4294967297.5, 2147483647.75);
console.log('wrapped words', signedSequence[0], signedSequence[1], signedSequence[2],
    unsignedSequence[0], unsignedSequence[1], unsignedSequence[2]);
writeThree(unsignedSequence, Infinity, 0);
console.log('nonfinite words', unsignedSequence[0], unsignedSequence[1], unsignedSequence[2]);
writeSequence(unsignedSequence, 4, 15, -2);
console.log('out of bounds', unsignedSequence[0], unsignedSequence[2], unsignedSequence[3]);

const offsetSequence = new Uint32Array(sequenceBuffer, 4, 2);
writeThree(offsetSequence, -3.5, 2.5);
console.log('offset words', signedSequence[0], signedSequence[1], signedSequence[2]);
const sharedSequence = new Int32Array(new SharedArrayBuffer(8));
writeThree(sharedSequence, 12.75, 3.5);
console.log('shared words', Atomics.load(sharedSequence, 0), Atomics.load(sharedSequence, 1));
const clampedSequence = new Uint8ClampedArray(2);
writeThree(clampedSequence, 254.5, 1);
console.log('clamped sequence', clampedSequence[0], clampedSequence[1]);

const ordinarySequence: { [index: number]: number } = {};
const observed: number[] = [];
writeThree(new Proxy(ordinarySequence, {
    set(target, key, value) {
        observed.push(value);
        return Reflect.set(target, key, value);
    }
}), 1.5, 0.75);
console.log('proxy sequence', observed.join(','), ordinarySequence[1]);

function writeUntilDetached(target: Uint32Array, detach: () => void): void {
    for (let i = 0; i < 3; i++) {
        target[i] = i + 1;
        detach();
    }
}

let detachSeen = 0;
writeUntilDetached(unsignedSequence, () => {
    if (detachSeen++ === 0) (sequenceBuffer as any).transfer();
});
console.log('detach from body', detachSeen, unsignedSequence.length);

function copyByteRange(view: Uint8Array, start: number, end: number, distance: number): number {
    let i = start;
    for (; i < end; ++i) view[i] = view[i - distance];
    return i;
}

const copyBytes = new Uint8Array([1, 2, 3, 4, 5, 6, 7, 8]);
console.log('overlapping copy', copyByteRange(copyBytes, 2, 8, 2), copyBytes.join(','));
const disjointBytes = new Uint8Array([41, 42, 43, 44, 45, 46, 47, 48]);
console.log('disjoint copy', copyByteRange(disjointBytes, 4, 6, 4), disjointBytes.join(','));
console.log('empty copy', copyByteRange(copyBytes, 3, 3, 1), copyBytes.join(','));
console.log('absent index', copyByteRange(copyBytes, undefined as unknown as number, 4, 1));
console.log('negative source', copyByteRange(copyBytes, 0, 2, 1), copyBytes.join(','));
console.log('fractional copy', copyByteRange(copyBytes, 1.5, 4, 1), copyBytes.join(','));
console.log('self copy', copyByteRange(copyBytes, 5, 7, 0), copyBytes.join(','));
console.log('out of bounds copy', copyByteRange(copyBytes, 6, 10, 2), copyBytes.join(','));
const widerView = new Uint8Array([10, 20, 30, 40, 50, 60]);
const narrowerView = widerView.subarray(1, 5);
console.log('subview copy', copyByteRange(narrowerView, 2, 4, 2), widerView.join(','));
const sharedCopy = new Uint8Array(new SharedArrayBuffer(4));
sharedCopy[0] = 5;
console.log('shared copy', copyByteRange(sharedCopy, 1, 4, 1), sharedCopy.join(','));
const ordered: string[] = [];
const proxyCopy = new Proxy({0: 3}, {
    get(target, key) { ordered.push('get ' + String(key)); return Reflect.get(target, key); },
    set(target, key, value) { ordered.push('set ' + String(key)); return Reflect.set(target, key, value); }
});
console.log('proxy copy', copyByteRange(proxyCopy as unknown as Uint8Array, 1, 4, 1), ordered.join(','));

function copyFromCapturedView(): void {
    const changes: string[] = [];
    const replacement = new Uint8Array([20, 21, 22, 23]);
    let current = new Proxy({}, {
        get(target, key) { changes.push('get ' + String(key)); current = replacement; return 19; },
        set(target, key, value) { changes.push('set ' + String(key) + ':' + value); return true; }
    }) as unknown as Uint8Array;
    const copy = (start: number, stop: number, distance: number) => {
        let i = start;
        for (; i < stop; ++i) current[i] = current[i - distance];
        return i;
    };
    console.log('captured copy', copy(1, 4, 1), changes.join(','), replacement.join(','));
}

function copyBeforeInitialization(end: number): void {
    const copy = (start: number, stop: number, distance: number) => {
        let i = start;
        for (; i < stop; ++i) current[i] = current[i - distance];
        return i;
    };
    try { console.log('uninitialized empty copy', copy(0, end, 1)); }
    catch (error) { console.log('uninitialized copy', error instanceof ReferenceError); }
    const current = new Uint8Array(4);
}

copyFromCapturedView();
copyBeforeInitialization(0);
copyBeforeInitialization(2);

function bytePrefixLength(view: Uint8Array, first: number, distance: number, limit: number): number {
    let count = 0;
    for (; count < limit && view[first + count] === view[first + count - distance]; ++count);
    return count;
}

const prefixBytes = new Uint8Array([1, 2, 3, 1, 2, 4, 1, 2, 3]);
console.log('in-bounds prefix', bytePrefixLength(prefixBytes, 3, 3, 3), bytePrefixLength(prefixBytes, 6, 6, 3));
console.log('overlapping prefix', bytePrefixLength(prefixBytes, 3, 3, 6));
console.log('undefined prefix', bytePrefixLength(prefixBytes, 99, 2, 4), bytePrefixLength(prefixBytes, 0, 2, 3));
console.log('fractional prefix', bytePrefixLength(prefixBytes, 3, 3, 1.5), bytePrefixLength(prefixBytes, 3.5, 3, 3));
console.log('no prefix', bytePrefixLength(prefixBytes, 2, 2, Infinity), bytePrefixLength(prefixBytes, 3, 3, NaN));
const prefixReads: string[] = [];
const prefixProxy = new Proxy({0: 1, 1: 2, 2: 1, 3: 2}, {
    get(target, key) { prefixReads.push(String(key)); return Reflect.get(target, key); }
});
console.log('proxy prefix', bytePrefixLength(prefixProxy as unknown as Uint8Array, 2, 2, 2), prefixReads.join(','));

function mixNearbyBytes(view: Uint8Array, index: number, shiftOne: number, shiftTwo: number, mask: number): number {
    const mix = (i: number) => (view[i] ^ (view[i + 1] << shiftOne) ^ (view[i - 1] << shiftTwo)) & mask;
    return mix(index);
}
const nearbyBytes = new Uint8Array([49, 50, 51, 52]);
console.log('nearby bytes', mixNearbyBytes(nearbyBytes, 1, 5, 12, 32767), mixNearbyBytes(nearbyBytes, 0, 5, 12, 32767));
let undefinedReads = 0;
Object.defineProperty(nearbyBytes, "undefined", { get() { undefinedReads++; return 27; } });
console.log('missing byte index', mixNearbyBytes(nearbyBytes, undefined as unknown as number, 5, 12, 32767), undefinedReads);
console.log('fractional byte index', mixNearbyBytes(nearbyBytes, 0.5, 5, 12, 32767), undefinedReads);
console.log('upper byte boundary', mixNearbyBytes(nearbyBytes, 3, 5, 12, 32767), undefinedReads);

function mixBeforeShiftInitialization(view: Uint8Array): void {
    const mix = (i: number) => view[i] ^ (view[i + 1] << shift) ^ view[i + 2];
    try { mix(1); } catch (error) { console.log('uninitialized shift', error instanceof ReferenceError); }
    const shift = 4;
    console.log('initialized shift', mix(1));
}
mixBeforeShiftInitialization(nearbyBytes);

function incrementWord(words: Uint16Array, index: number): void { ++words[index]; }
function incrementWordAndRead(words: Uint16Array, index: number): number { return ++words[index]; }
const words = new Uint16Array([65535, 5, 123]);
incrementWord(words.subarray(0, 2), -0);
incrementWord(words.subarray(1), 0);
console.log(words.join(","));
words[0] = 65535;
console.log(incrementWordAndRead(words, 0), words[0]);
for (const index of [-1, 1.5, NaN, Infinity, 3]) incrementWord(words, index);
console.log(words.join(","));
Object.defineProperty(words, "undefined", {value: 7, writable: true});
incrementWord(words, undefined as unknown as number);
console.log((words as any).undefined);

const incrementEvents: string[] = [];
const wordProxy = new Proxy({0: 7}, {
    get(target, key, receiver) { incrementEvents.push("get " + String(key)); return Reflect.get(target, key, receiver); },
    set(target, key, value, receiver) { incrementEvents.push("set " + String(key) + " " + value); return Reflect.set(target, key, value, receiver); }
});
incrementWord(wordProxy as unknown as Uint16Array, 0);
function incrementWordAfterCall(words: Uint16Array, index: number, effect: () => void): void {
    const value = words[index];
    effect();
    words[index] = value + 1;
}
incrementWordAfterCall(wordProxy as unknown as Uint16Array, 0, () => incrementEvents.push("effect"));
console.log(incrementEvents.join(","));

const sharedWord = new Uint16Array(new SharedArrayBuffer(2));
sharedWord[0] = 99;
incrementWord(sharedWord, 0);
console.log(sharedWord[0]);
const wordBuffer = new ArrayBuffer(4, { maxByteLength: 8 });
const growingWords = new Uint16Array(wordBuffer);
incrementWord(growingWords, 1);
wordBuffer.resize(2);
incrementWord(growingWords, 1);
wordBuffer.resize(4);
incrementWord(growingWords, 1);
console.log(growingWords[1]);
wordBuffer.transfer();
incrementWord(growingWords, 1);
console.log(growingWords[1]);
