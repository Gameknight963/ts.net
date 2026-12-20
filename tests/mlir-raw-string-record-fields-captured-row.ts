export {};

type Row = { lines: string[]; count: number };
const rows: Row[] = [{ lines: ["first"], count: 1 }];
const mapped: Row[] = rows.map(row => ({
    ...row,
    lines: row.lines.map(line => {
        row.lines.push("extra");
        return line + "!";
    })
}));
console.log(rows[0].lines.join(","), mapped[0].lines.join(","));
