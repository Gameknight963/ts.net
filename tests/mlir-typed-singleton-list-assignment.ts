export {};

interface Row { value: number }

function makeRow(value: number): Row {
    return { value };
}

function makeRows(count: number): Row[] {
    const rows: Row[] = [];
    for (let i: number = 0; i < count; ++i) rows.push(makeRow(i + 1));
    return rows;
}

function select(input: string | Row | Row[]): number {
    let rows: Row[];
    if (typeof input === "string") rows = makeRows(input.length);
    else if (Array.isArray(input)) rows = input;
    else rows = [input];
    return rows.length * 100 + rows[0].value;
}

console.log(select({ value: 7 }));
try {
    select(makeRows(0)[0]);
} catch {
    console.log("caught");
}
