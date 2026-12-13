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

function wordWindow(source: Uint16Array, start: number, end: number) {
    return { words: source.subarray(start, end), count: end - start };
}

function visitWindows(): number {
    const source = new Uint16Array([1, 2, 3, 4, 5]);
    const { words: first, count } = wordWindow(source, 1, 4);
    const { words: second } = wordWindow(source, 2, 5);
    const windows = [first, second];
    windows[0][1] = 28;
    let result = count;
    for (let i = 0; i < windows.length; i++) {
        const part = windows[i];
        result += part[0] + part.length;
    }
    for (let i = 0; i < 2; i++) result += windows[i][1];
    console.log(source[2], second[0]);
    return result;
}
console.log(visitWindows());

function visitByteWindows(): number {
    const source = new Uint8Array([5, 7, 11, 13]);
    const first = source.subarray(1, 3);
    const second = source.subarray(2, 4);
    const windows = [first, second];
    windows[0][1] = 31;
    return windows[1][0] + source[2];
}
console.log(visitByteWindows());

const writeBits = (destination: Uint8Array, position: number, value: number) => {
    value <<= position & 7;
    const offset = (position / 8) | 0;
    destination[offset] |= value;
    destination[offset + 1] |= value >> 8;
    destination[offset + 2] |= value >> 16;
};
const packet = new Uint8Array(5);
writeBits(packet, 5, 32767), writeBits(packet, 20, 3);
console.log(packet[0], packet[1], packet[2], packet[3]);

function projectedStores(key: number, input: number): number {
    const bytes = new Uint8Array(1);
    const words = new Uint16Array(1);
    const signed = new Int32Array(1);
    const unsigned = new Uint32Array(1);
    bytes[key >>> 0] = input >>> 0;
    words[key | 0] = input | 0;
    signed[key | 0] = input >>> 0;
    unsigned[key >>> 0] = input | 0;
    console.log(bytes[0], words[0], signed[0], unsigned[0]);
    words[key >>> 0] = value() | 0;
    return words[0];
}
console.log(projectedStores(0, 2147549441));
console.log(projectedStores(0, -1));
console.log(projectedStores(-1, 2147549441));
console.log(projectedStores(1, -1));

function bitwiseReads(key: number): number {
    const signed = new Int32Array(1);
    const words = new Uint16Array(1);
    signed[0] = -2147483648;
    words[0] = 65535;
    console.log(signed[key], signed[key] >>> 0, ~words[key]);
    console.log(signed[key | 0] ^ 1, words[key >>> 0] & 65535);
    return signed[key] | 0;
}

console.log(bitwiseReads(-0), bitwiseReads(-1), bitwiseReads(0.5), bitwiseReads(4294967296));
console.log(bitwiseReads(new Uint8Array(0)[0]));

function maybeWord(words?: Uint16Array): number {
    return ~words![value()];
}

console.log(maybeWord(new Uint16Array(1)));
try { console.log(maybeWord()); }
catch { console.log("missing receiver after key"); }

let missingDictionaryKeyReads: number = 0;
function missingDictionaryKey(): number { missingDictionaryKeyReads++; return 0; }

function dictionaryByte(input: Uint8Array, dictionary?: Uint8Array): number {
    if (input[0] !== 0) return dictionary![missingDictionaryKey()];
    return dictionary ? dictionary.length : 0;
}

function dictionaryLength(dictionary?: Uint8Array): number { return dictionary!.length; }

console.log(dictionaryByte(new Uint8Array(1)), missingDictionaryKeyReads);
try { dictionaryByte(new Uint8Array([1])); }
catch { console.log("missing dictionary index", missingDictionaryKeyReads); }
try { dictionaryLength(undefined); }
catch { console.log("missing dictionary length"); }

function sumFrequencyTable(table: Uint16Array): number {
    let total: number = 0;
    for (let i: number = 0; i < table.length; i++) total += table[i];
    return total;
}

function fillFrequencyTable(): number {
    const input = new Uint8Array([1, 2, 1, 6]);
    const table = new Uint16Array(3);
    for (let i: number = 0; i < input.length; i++) ++table[input[i]];
    console.log(++table[input[9]], table[input[9]]--);
    return sumFrequencyTable(table);
}

console.log(fillFrequencyTable());

const signedElements = new Int32Array([2147483647, -2147483648]);
const copiedElements = new Int32Array(4);
const adjustedElements = new Int32Array(4);
for (let i = 0; i < copiedElements.length; i++) {
    const key = i & 3;
    const value = signedElements[key];
    copiedElements[key] = value;
    adjustedElements[key] = value + 1;
}
console.log(copiedElements[0], copiedElements[1], copiedElements[2],
    adjustedElements[0], adjustedElements[1], adjustedElements[2]);

function readWord(words: Uint16Array, key: number, unsigned: boolean): number {
    return unsigned ? words[key >>> 0] : words[key | 0];
}
const indexedWords = new Uint16Array([0, 65535]);
console.log(readWord(indexedWords, 0, true), readWord(indexedWords, 1, false), readWord(indexedWords, 2, false),
    readWord(indexedWords, -1, false), readWord(indexedWords, -1, true), readWord(indexedWords, 2147483648, true));

function copyIntegerElements(source: Int32Array, destination: Uint16Array, key: number): void {
    destination[key | 0] = source[1];
    destination[1 & key] = source[0.5];
    destination[2 | key] = source[-1];
    source[1 | key] = destination[0];
    destination[-1 | key] = source[value()];
    console.log(destination[0], destination[1], destination[2], source[1]);
}

copyIntegerElements(new Int32Array([0, -2]), new Uint16Array([7, 7, 7]), 4);
copyIntegerElements(new Int32Array([0, -2]), new Uint16Array([7, 7, 7]), 1);

function observeIntegerStore(source: Int32Array, destination: Uint16Array, key: number): void {
    const result: number = (destination[key | 0] = source[key]);
    console.log(result, destination[0]);
}

observeIntegerStore(new Int32Array([-2]), new Uint16Array(1), 0);
observeIntegerStore(new Int32Array(), new Uint16Array(1), 0);

function fixedLengthLoop(size: number): number {
    const words = new Uint16Array(size);
    let sum = 0;
    for (let i = 0; i < words.length; ++i) {
        if (i === 1) continue;
        if (i === 4) break;
        words[i & 7] = i + 10;
        sum += words[i];
    }
    return sum;
}

function changingLengthLoop(): number {
    let words = new Uint16Array(4);
    let count = 0;
    for (let i = 0; i < words.length; ++i) {
        ++count;
        words = new Uint16Array(1);
    }
    return count;
}

console.log(fixedLengthLoop(0), fixedLengthLoop(3), fixedLengthLoop(8), changingLengthLoop());

function checksumBytes(bytes: Uint8Array): number {
    let checksum: number = 0;
    for (let i: number = 0; i < bytes.length; ++i) {
        bytes[i] += 1;
        checksum = (checksum << 2) ^ bytes[i];
    }
    return checksum;
}

function reassignedArrayLoop(bytes: Uint8Array): number {
    let count: number = 0;
    for (let i: number = 0; i < bytes.length; ++i) {
        ++count;
        bytes = new Uint8Array(1);
    }
    return count;
}

console.log(checksumBytes(new Uint8Array()), checksumBytes(new Uint8Array([1, 255, 4])),
    reassignedArrayLoop(new Uint8Array(5)));

function hashAdjacentBytes(bytes: Uint8Array): number {
    let hash: number = 0;
    for (let i: number = 0; i + 2 < bytes.length; ++i) {
        hash += (bytes[i] << 16) ^ (bytes[i + 1] << 8) ^ bytes[i + 2];
    }
    return hash;
}

function hashAt(bytes: Uint8Array, key: number): number {
    return (bytes[key] << 16) ^ (bytes[key + 1] << 8) ^ bytes[key + 2];
}

function hashWithMissingLastByte(bytes: Uint8Array): number {
    let hash: number = 0;
    for (let i: number = 0; i + 1 < bytes.length; ++i) {
        hash += (bytes[i] << 16) ^ (bytes[i + 1] << 8) ^ bytes[i + 2];
    }
    return hash;
}

const hashBytes = new Uint8Array([2, 160, 255, 6]);
console.log(hashAdjacentBytes(new Uint8Array(2)), hashAdjacentBytes(hashBytes), hashWithMissingLastByte(hashBytes));
console.log(hashAt(hashBytes, -1), hashAt(hashBytes, -0), hashAt(hashBytes, 0.5), hashAt(hashBytes, 3),
    hashAt(hashBytes, NaN), hashAt(hashBytes, Infinity));
