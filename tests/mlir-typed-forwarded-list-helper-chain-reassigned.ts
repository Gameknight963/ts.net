export {};
type Row = { value: string };

function identity(rows: Row[]): Row[] { return rows; }
function forward(rows: Row[]): Row[] {
    rows = [{ value: "replacement" }];
    return identity(rows);
}

console.log(forward([{ value: "original" }])[0].value);
