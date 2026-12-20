export {};

interface Match { value: number }

function find(index: number): Match | null {
    return index === 2 ? { value: 7 } : null;
}

function forward(index: number): Match | null {
    return find(index);
}

function search(count: number): number {
    let result: Match | null | undefined;
    for (let index = 0; index < count; index++) {
        result = forward(index);
        if (result) break;
    }
    if (!result) return -1;
    result.value += count;
    return result.value;
}

function direct(index: number): number {
    const result: Match | null = forward(index);
    return result ? result.value : -1;
}

console.log(search(0), search(2), search(3), search(6));
console.log(direct(2), direct(1));

function readUnchecked(value: Match | undefined): number {
    try { return value!.value; }
    catch { return -100; }
}

console.log(readUnchecked({ value: 9 }), readUnchecked(undefined));
