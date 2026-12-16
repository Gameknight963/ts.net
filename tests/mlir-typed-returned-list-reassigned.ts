export {};
type Row = { id: number; raw: string };
function replace(rows: Row[], replacement: Row[]): Row[] {
    rows = replacement;
    return rows;
}
const first: Row[] = [{ id: 1, raw: "first" }];
const second: Row[] = [{ id: 2, raw: "second" }];
console.log(replace(first, second)[0].raw);
