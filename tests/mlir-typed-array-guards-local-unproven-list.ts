export {};

interface Row { value: number }

function read(row: Row | Row[] | undefined): number {
    if (Array.isArray(row)) return -2;
    if (!row) return -1;
    return row.value;
}

function count(): number {
    const input: unknown = [[{ value: 30 }]];
    const rows: Row[] = input as Row[];
    return read(rows[0]);
}

console.log(count());
