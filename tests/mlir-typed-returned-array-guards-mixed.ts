export {};

interface Item { value: number }

function supply(array: boolean): Item | Item[] {
    if (array) return [{ value: 4 }, { value: 6 }];
    return { value: 3 };
}

function read(input: Item | Item[]): number {
    if (Array.isArray(input)) return input.length;
    return input.value;
}

console.log(read(supply(false)), read(supply(true)));
