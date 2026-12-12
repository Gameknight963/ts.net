export {};

function allocate(text: string): Uint8Array {
    return new Uint8Array(text === "-" ? 0 : 513);
}

function sumBytes(value: number): number {
    let sum = 0;
    for (; value;) {
        sum += value & 255;
        value >>>= 8;
    }
    return sum;
}

function inspect(text?: "" | "-" | "bytes"): void {
    const view = text && allocate(text);
    const length = view && view.length;
    // @ts-expect-error The callee only observes the number when the value is truthy.
    const sum = sumBytes(length);
    let guarded = 7;
    if (length) {
        guarded += length;
        guarded += sumBytes(length);
    }
    console.log(view === "", typeof length, sum, guarded);
}

inspect();
inspect("");
inspect("-");
inspect("bytes");
console.log(sumBytes(770));
