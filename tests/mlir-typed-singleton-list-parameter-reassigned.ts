export {};

interface Row { value: number }

function containsOne(input: Row | Row[], reset: boolean): boolean {
    if (!Array.isArray(input)) { input = [input]; }
    if (reset) input = [{ value: 2 }];
    return input.some((row: Row): boolean => row.value === 1);
}

console.log(containsOne({ value: 1 }, false), containsOne({ value: 1 }, true));
