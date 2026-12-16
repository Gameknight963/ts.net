export {};
type Row = { value: string };

function identity(rows: Row[]): Row[] { return rows; }
function forward(rows: Row[]): Row[] { return identity(rows); }

const source: Row[] = [{ value: "start" }];
const result: Row[] = forward(source);
const alias: Row[] = result;
alias.push({ value: "end" });
const other: Row[] = forward([{ value: "other" }]);
console.log(result.length, result[1].value, other[0].value);
