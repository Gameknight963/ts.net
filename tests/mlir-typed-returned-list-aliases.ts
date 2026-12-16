export {};
type Row = { kind: "text" | "space"; raw: string };

function preserve(rows: Row[]): Row[] {
    return rows;
}

const source: Row[] = [
    { kind: "space", raw: "\n\n" },
    { kind: "text", raw: "hello" },
];
const returned: Row[] = preserve(source);
const alias: Row[] = returned;
alias.push({ kind: "text", raw: "world" });

const other: Row[] = [{ kind: "text", raw: "other" }];
const otherReturned: Row[] = preserve(other);
const texts: Row[] = returned.filter((row: Row): boolean => row.kind === "text");
console.log(returned.length, texts.length, texts[0].raw,
    texts.some((row: Row): boolean => row.raw === "world"), otherReturned[0].raw);
