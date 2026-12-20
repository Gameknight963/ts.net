export {};

type Row = { lines: string[]; count: number };
const rows: Row[] = [{ lines: ["first"], count: 1 }];
const mapped: Row[] = rows.map(row => ({
    ...row,
    lines: row.lines.map(line => line + "!")
}));
const key: "lines" = "lines";
console.log(mapped[0][key].join(","));
