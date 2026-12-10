export {};

const shared = new Uint32Array(3);
const alias = shared;

const order = new Uint8Array([1, 3, 2, 0, 4, 5, 6, 7]);
function updateFromHeader(header: number, extra: boolean): number {
    const counts = new Uint32Array(8);
    const limit = (header & 7) + 1;
    for (let i = 0; i < limit; i++) {
        if (extra) ++counts[order[i]];
        ++counts[order[i]];
    }
    return counts[1] + counts[7] * 10;
}
console.log(updateFromHeader(0, false), updateFromHeader(7, true), updateFromHeader(-1, false));

function countByteValues(input: Uint8Array): number {
    const counts = new Uint32Array(256);
    for (let i = 0; i < input.length; i++) ++counts[input[i]];
    return counts[0] + counts[255] * 10;
}
console.log(countByteValues(new Uint8Array(0)), countByteValues(new Uint8Array([0, 255, 1, 255])));

function countBytePrefix(input: Uint8Array): number {
    const counts = new Uint32Array(256);
    for (let i = 0; i + 2 < input.length; i++) ++counts[input[i]];
    return counts[0] + counts[255] * 10;
}
console.log(countBytePrefix(new Uint8Array([255])), countBytePrefix(new Uint8Array([0, 255, 255, 255])));

function countByteWindow(input: Uint8Array): number {
    const counts = new Uint32Array(256);
    for (let i: number = 2; i + 2 < input.length; ++i) {
        ++counts[input[i]];
        ++counts[input[2 + i]];
    }
    return counts[0] + counts[255] * 10;
}
console.log(countByteWindow(new Uint8Array([255, 255, 0, 255])));
console.log(countByteWindow(new Uint8Array([255, 255, 0, 1, 255, 255])));

function hashByteWindow(input: Uint8Array): number {
    const alias: Uint8Array = input;
    let hash: number = 0;
    for (let i: number = 0; i + 2 < input.length; ++i) {
        const before: number = input[i];
        alias[i] = 255;
        hash ^= before ^ (input[i] << 1) ^ (input[i + 1] << 4) ^ (input[i + 2] << 8);
    }
    return hash;
}
console.log(hashByteWindow(new Uint8Array([0, 1, 2, 3])), hashByteWindow(new Uint8Array([255, 1, 128])));

function hashPastGuard(input: Uint8Array): number {
    let hash: number = 0;
    for (let i: number = 0; i + 1 < input.length; ++i) hash ^= input[i + 2];
    return hash;
}
console.log(hashPastGuard(new Uint8Array([8, 16, 32])));

function countFromIntMax(input: Uint8Array): number {
    const counts = new Uint32Array(256);
    for (let i: number = 2147483647; i < input.length; ++i) ++counts[input[i]];
    return counts[255];
}
console.log(countFromIntMax(new Uint8Array([255])));

function countByteSuffix(input: Uint8Array, dictionary: Uint8Array, present: boolean): number {
    const counts = new Uint32Array(256);
    let wait: number = present ? dictionary.length : 0;
    let i: number = 0;
    for (; i + 2 < input.length; ++i) {
        if ((i & 1) === 0) {
            let matched: number = 0;
            for (; matched < 2; ++matched) {}
            wait = Math.max(wait, i + matched);
        }
    }
    for (i = Math.max(i, wait); i < input.length; ++i) ++counts[input[i]];
    return counts[0] + counts[255] * 10;
}
console.log(countByteSuffix(new Uint8Array([255, 255, 0, 255]), new Uint8Array(3), false));
console.log(countByteSuffix(new Uint8Array([255, 255, 0, 255]), new Uint8Array(3), true));

function countFromOptionalStart(input: Uint8Array, skip: boolean, infinite: boolean): number {
    const counts = new Uint32Array(256);
    const start: number = skip ? (infinite ? Infinity : NaN) : 1;
    for (let i: number = Math.max(0, start); i < input.length; ++i) ++counts[input[i]];
    return counts[255];
}
console.log(countFromOptionalStart(new Uint8Array([255, 255]), false, false));
console.log(countFromOptionalStart(new Uint8Array([255, 255]), true, false));
console.log(countFromOptionalStart(new Uint8Array([255, 255]), true, true));

function countUnsignedSuffix(input: Uint8Array, start: number): number {
    const counts = new Uint32Array(256);
    for (let i: number = start >>> 0; i < input.length; ++i) ++counts[input[i]];
    return counts[255];
}
console.log(countUnsignedSuffix(new Uint8Array([255, 255]), 1));
console.log(countUnsignedSuffix(new Uint8Array([255, 255]), -1));

function matchedBytes(input: Uint8Array, start: number, distance: number, limit: number): number {
    let count: number = 0;
    for (; count < limit && input[start + count] === input[start + count - distance]; ++count);
    return count;
}

const prefixInput = new Uint8Array([1, 2, 3, 1, 2, 4, 1, 2, 3]);
console.log(matchedBytes(prefixInput, 3, 3, 3), matchedBytes(prefixInput, 6, 6, 3));
console.log(matchedBytes(prefixInput, 3, 3, 6), matchedBytes(prefixInput, 0, -6, 3));
console.log(matchedBytes(prefixInput, 99, 2, 4), matchedBytes(prefixInput, 0, 2, 3));
console.log(matchedBytes(prefixInput, 3, 3, 1.5), matchedBytes(prefixInput, 3.5, 3, 3));
console.log(matchedBytes(prefixInput, 2, 2, Infinity), matchedBytes(prefixInput, 3, 3, NaN), matchedBytes(prefixInput, 3, 3, -1));

function mark(value: number): number {
    console.log("write RHS", value);
    return value;
}

function run(): number {
    const data = alias;
    data[0] = -1;
    data[1] = 4294967298;
    data[2] = 3.75;
    console.log(data.length, data[0], data[1], data[2]);
    console.log(data[-1], data[0.5], data[4], data[NaN], data[Infinity]);
    data[-1] = mark(13);
    data[0.5] = mark(14);
    data[4] = mark(15);
    console.log(data[-1], data[0.5], data[4]);
    console.log((data[-0] = -2), shared[0]);
    data[1] += 4294967297;
    console.log(shared[1]);
    data[2]++;
    console.log(shared[2]);
    const empty = new Uint32Array();
    return empty.length;
}

console.log(run());
console.log(alias[0], alias[1], alias[2]);

function writeIntegerKeys(key: number): number {
    alias[key | 0] = mark(-5);
    console.log(alias[0], alias[1]);
    alias[key >>> 0] = mark(4294967299);
    console.log(alias[0], alias[1]);
    return alias.length;
}

writeIntegerKeys(-1);
writeIntegerKeys(1);

function writeIntegerExpressions(a: number, b: number): number {
    const signed = a | 0;
    const unsigned = b >>> 0;
    const exact = signed * 17 - unsigned + 3;
    const atBoundary = unsigned * 2097152;
    const rounded = unsigned * 2097153 + 1;
    const values = new Uint32Array(2);
    for (let i = 0; i < values.length; ++i) values[i] = exact + i;
    values[unsigned] = signed * 31;
    console.log(values[0], values[1], exact | 0, atBoundary | 0, rounded | 0, (signed * 1.5) | 0);
    return exact;
}

console.log(writeIntegerExpressions(-2147483648, 4294967295));
console.log(writeIntegerExpressions(2147483647, 1));

function convertBeforeAndAfterDivision(value: number): number {
    const reduced = (value / 8) | 0;
    const whole = value | 0;
    console.log(whole, reduced);
    return reduced;
}

convertBeforeAndAfterDivision(-7.99);
convertBeforeAndAfterDivision(-15.99);
convertBeforeAndAfterDivision(34359738376);
convertBeforeAndAfterDivision(-9223372036854775808);
convertBeforeAndAfterDivision(9223372036854775808);
convertBeforeAndAfterDivision(Infinity);
convertBeforeAndAfterDivision(NaN);
