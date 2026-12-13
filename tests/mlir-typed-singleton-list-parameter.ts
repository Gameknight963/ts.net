export {};

interface Row { value: number }

function containsOne(input: Row | Row[]): boolean {
    if (!Array.isArray(input)) { input = [input]; }
    return input.length === 1 && input.some((row: Row): boolean => row.value === 1);
}

function makeRow(value: number): Row {
    return { value };
}

function makeRows(count: number): Row[] {
    const rows: Row[] = [];
    for (let i: number = 0; i < count; ++i) rows.push(makeRow(i + 1));
    return rows;
}

console.log(containsOne({ value: 1 }), containsOne({ value: 2 }));
try {
    containsOne(makeRows(0)[0]);
} catch {
    console.log("caught");
}
