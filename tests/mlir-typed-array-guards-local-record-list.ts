export {};

interface Row { value: number }

function makeRows(size: number): Row[] {
    const rows: Row[] = [];
    for (let i: number = 0; i < size; ++i) rows.push({ value: i + 10 });
    return rows;
}

function read(row: Row | Row[] | undefined): number {
    if (Array.isArray(row)) return -2;
    if (!row) return -1;
    return row.value;
}

function count(size: number): number {
    const rows: Row[] = makeRows(size);
    return read(rows[0]);
}

console.log(count(2), count(0));
