function forward(text: string): number {
    const length: number = text.length;
    let sum: number = 0;
    for (let i: number = 0; i < length; i++) {
        sum += text.charCodeAt(i);
    }
    return sum;
}

function backward(text: string): number {
    const length: number = text.length;
    let i: number = length;
    let sum: number = 0;
    while (i--) {
        sum += text.charCodeAt(i);
    }
    return sum;
}

function prefixDecrement(text: string): number {
    let i: number = text.length;
    let sum: number = 0;
    while (--i) {
        sum += text.charCodeAt(i);
    }
    return sum;
}

function changedReceiver(text: string): number {
    let current: string = text;
    const length: number = current.length;
    let sum: number = 0;
    for (let i: number = 0; i < length; i++) {
        if (i === 0) current = "x";
        sum += current.charCodeAt(i);
    }
    return sum;
}

function changedCounter(text: string): number {
    const length: number = text.length;
    let sum: number = 0;
    for (let i: number = 0; i < length; i++) {
        if (i === 0) i = length;
        sum += text.charCodeAt(i);
    }
    return sum;
}

function fractional(text: string): number {
    const length: number = text.length;
    let sum: number = 0;
    for (let i: number = 0; i < length; i += 0.5) {
        sum += text.charCodeAt(i);
    }
    return sum;
}

function changedBackwardReceiver(text: string): number {
    const length: number = text.length;
    let i: number = length;
    let sum: number = 0;
    while (i--) {
        if (i === 0) text = "";
        sum += text.charCodeAt(i);
    }
    return sum;
}

function changedBackwardCounter(text: string): number {
    const length: number = text.length;
    let i: number = length;
    let sum: number = 0;
    while (i--) {
        i = length;
        sum += text.charCodeAt(i);
        break;
    }
    return sum;
}

function conditionalBackwardCounter(text: string): number {
    const length: number = text.length;
    let i: number = length;
    if (length > 0) i = length + 1;
    let sum: number = 0;
    while (i--) {
        sum += text.charCodeAt(i);
        break;
    }
    return sum;
}

const bitTable = new Uint32Array(0x10000);
function bitwiseTable(text: string): number {
    for (let i: number = 0; i < text.length; i++) {
        bitTable[text.charCodeAt(i)] |= 1 << i;
    }
    let bits: number = 0;
    for (let i: number = 0; i < text.length; i++) {
        bits |= bitTable[text.charCodeAt(i)];
    }
    for (let i: number = 0; i < text.length; i++) {
        bitTable[text.charCodeAt(i)] = 0;
    }
    return bits;
}

function capturedBackwardCounter(text: string): number {
    const length: number = text.length;
    let i: number = length;
    const change: () => void = (): void => { i = length + 1; };
    change();
    let sum: number = 0;
    while (i--) {
        sum += text.charCodeAt(i);
        break;
    }
    return sum;
}

console.log(forward(""), backward(""), forward("A😀B"), backward("A😀B"));
console.log(prefixDecrement("abc"), Number.isNaN(changedReceiver("abc")),
    Number.isNaN(changedCounter("abc")), fractional("abc"));
console.log(Number.isNaN(changedBackwardReceiver("abc")), Number.isNaN(changedBackwardCounter("abc")));
console.log(Number.isNaN(conditionalBackwardCounter("abc")));
console.log(Number.isNaN(capturedBackwardCounter("abc")));
console.log("bitwise UTF-16 lookup", bitwiseTable("A\uD83D\uDE00B"));
