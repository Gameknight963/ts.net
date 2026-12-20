export {};

type Row = { lines: string[]; count: number };
function countRows(rows: Row[]): number {
    let total = 0;
    for (let index = 0; index < rows.length; index++)
        total += rows[index].lines.length + rows[index].count;
    return total;
}

const first: Row[] = [{ lines: ["first"], count: 1 }];
const mapped: Row[] = first.map(row => ({
    ...row,
    lines: row.lines.map(line => line + "!")
}));
const second: Row[] = [{ lines: ["other"], count: 2 }];
console.log(countRows(mapped), countRows(second));
