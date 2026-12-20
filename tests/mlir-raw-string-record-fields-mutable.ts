export {};

type Row = { lines: string[]; count: number };
const row: Row = { lines: ["before"], count: 1 };
const alias: string[] = row.lines;
alias[0] = "after";
alias.push("extra");
console.log(row.lines.join(","), row.lines.length);
