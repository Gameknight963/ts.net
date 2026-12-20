export {};

type Row = { lines: string[]; count: number };
type Table = { rows: Row[] };

const table: Table = { rows: [] };
for (let index = 0; index < 4; index++)
    table.rows.push({ lines: ["item"], count: index + 1 });

function rewrite(input: Table): Table {
    return {
        ...input,
        rows: input.rows.map(row => ({
            ...row,
            lines: row.lines.map(line => line + "!")
        }))
    };
}

const rewritten = rewrite(table);
let total = 0;
for (let index = 0; index < rewritten.rows.length; index++)
    total += rewritten.rows[index].count;
console.log(total);
