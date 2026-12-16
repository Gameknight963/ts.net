export {};
type Row = { kind: string; raw: string };
function preserve(rows: Row[]): Row[] { return rows; }
const ordinary: Row[] = [{ kind: "text", raw: "a" }];
const extended = { kind: "text", raw: "b", extra: 12 };
const extraRows: Row[] = [extended];
const first = preserve(ordinary);
const second = preserve(extraRows);
console.log(first[0].raw, second[0].raw, (second[0] as Row & { extra: number }).extra);
