export {};

interface Row { value: number }

function makeRows(count: number): any[] {
    const rows: Row[] = [];
    for (let i: number = 0; i < count; i++) rows.push({ value: i + 10 });
    return rows as any[];
}

function read(row: Row | Row[] | undefined): number {
    if (Array.isArray(row)) return -2;
    if (!row) return -1;
    return row.value;
}

const [first] = makeRows(2);
const [missing] = makeRows(0);
console.log(read(first), read(missing));
