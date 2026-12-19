function sumCodes(text: string): number {
    const length: number = text.length;
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        const code: number = text.charCodeAt(i);
        total += code;
    }
    return total;
}

function snapshotLength(text: string): number {
    let current: string = text;
    const length: number = current.length;
    current = "";
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        total += i;
    }
    return total + current.length;
}

function mutableLength(text: string): number {
    let length: number = text.length;
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        total += i;
        length = 2;
    }
    return total;
}

function recordLength(record: { length: number }): number {
    const length: number = record.length;
    let total: number = 0;
    for (let i: number = 0; i < length; i++) {
        total += i;
    }
    return total;
}

function characterPositions(text: string, position: number): number {
    return text.charCodeAt(position);
}

function integerPosition(text: string, position: number): number {
    return text.charCodeAt(position | 0);
}

console.log(sumCodes(""), sumCodes("A😀B"), snapshotLength("abcd"), mutableLength("abcd"), recordLength({ length: 4 }));
console.log(characterPositions("abc", 1.5), characterPositions("abc", -1), characterPositions("abc", 20));
console.log(integerPosition("abc", 1.5), integerPosition("abc", -1), integerPosition("abc", 20), integerPosition("abc", 4294967295));
