export {};

interface Item { value: number }

function read(input: Item | Item[]): number {
    if (Array.isArray(input)) return input.length;
    return input.value;
}

function adapt(input: Item | Item[], mode: number): number {
    if (mode === 1) {
        input = [{ value: 6 }, { value: 7 }];
        return read(input);
    }
    if (mode === 2 && (input = [{ value: 8 }])) return read(input);
    return read(input);
}

console.log(adapt({ value: 4 }, 0), adapt({ value: 4 }, 1), adapt({ value: 4 }, 2));
