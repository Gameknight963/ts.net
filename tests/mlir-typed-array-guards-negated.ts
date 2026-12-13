export {};

interface Row { value: number }

function makeRows(count: number): Row[] {
    const rows: Row[] = [];
    for (let i: number = 0; i < count; ++i) rows.push({ value: i });
    return rows as Row[];
}

function containsOne(input: Row | Row[]): boolean {
    if (!Array.isArray(input)) {
        console.log("wrap");
        input = [input];
    }
    return input.some((row: Row): boolean => row.value === 1);
}

console.log(containsOne(makeRows(3)), containsOne(makeRows(0)));
