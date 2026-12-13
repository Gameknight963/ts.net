export {};

interface Row { value: number }

function makeRows(): Row[] {
    const rows: Row[] = [];
    rows.push({ value: 0 });
    return rows as Row[];
}

function containsOne(input: Row | Row[]): boolean {
    if (!Array.isArray(input)) {
        console.log("wrap");
        input = [input];
    }
    return input.some((row: Row): boolean => row.value === 1);
}

const asserted = { value: 1 } as unknown as Row[];
console.log(containsOne(makeRows()), containsOne(asserted));
