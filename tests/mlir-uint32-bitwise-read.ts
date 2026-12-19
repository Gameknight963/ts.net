const table: Uint32Array = new Uint32Array(65536);
const short: Uint32Array = new Uint32Array(66);
table[65] = 0xffffffff;
short[65] = 0x80000000;

function bits(text: string): number {
    const length: number = text.length;
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        const value: number = table[text.charCodeAt(i)];
        total += (value | 3) ^ (value & 7);
    }
    return total;
}

function shortBits(text: string): number {
    const length: number = text.length;
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        const value: number = short[text.charCodeAt(i)];
        total += (value | 3) ^ (value & 7);
    }
    return total;
}

function arbitraryKey(key: number): number {
    const value: number = short[key];
    return (value | 1) ^ (value & 3);
}

function numericUse(): number {
    const value: number = table[65];
    return value + 1;
}

function mixedUse(): string {
    const value: number = short[65535];
    return `${value === undefined} ${value | 1}`;
}

function snapshot(): number {
    table[66] = 9;
    const value: number = table[66];
    table[66] = 0;
    return value | 0;
}

let evaluations: number = 0;
function nextKey(): number { evaluations++; return 65; }
function evaluateOnce(): number {
    const value: number = short[nextKey()];
    return value | 0;
}

console.log(bits("A\uffff"), shortBits("A\uffff"));
console.log(arbitraryKey(65), arbitraryKey(66), arbitraryKey(-1), arbitraryKey(1.5));
console.log(numericUse(), mixedUse(), snapshot());
console.log(evaluateOnce(), evaluations);
