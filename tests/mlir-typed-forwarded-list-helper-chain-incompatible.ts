export {};
type Row = { value: string } | { label: string };

function identity(rows: Row[]): Row[] { return rows; }
function forward(rows: Row[]): Row[] { return identity(rows); }

const values: Row[] = forward([{ value: "value" }]);
const labels: Row[] = forward([{ label: "label" }]);
console.log(values.length, labels.length);
