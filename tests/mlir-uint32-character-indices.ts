const full: Uint32Array = new Uint32Array(65536);
full[65] = 0x80000000;
full[65535] = 0xffffffff;
const short: Uint32Array = new Uint32Array(66);
short[65] = 4;

function accumulateFull(text: string): number {
    const length: number = text.length;
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        const code: number = text.charCodeAt(i);
        total += full[code] ?? 7;
    }
    return total;
}

function accumulateShort(text: string): number {
    const length: number = text.length;
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        const code: number = text.charCodeAt(i);
        total += short[code] ?? 7;
    }
    return total;
}

function markFull(text: string): number {
    const length: number = text.length;
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        const code: number = text.charCodeAt(i);
        full[code] |= 1 << i;
        total += full[code] ?? 7;
    }
    return total;
}

function markShort(text: string): number {
    const length: number = text.length;
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        const code: number = text.charCodeAt(i);
        short[code] |= 1 << i;
        total += short[code] ?? 7;
    }
    return total;
}

function unbounded(text: string): number {
    return short[text.charCodeAt(99)] ?? 11;
}

console.log(accumulateFull("A\uffff"), accumulateShort("A\uffff"));
console.log(markFull("A\uffff"), full[65], full[65535]);
console.log(markShort("A\uffff"), short[65], unbounded("A"));
