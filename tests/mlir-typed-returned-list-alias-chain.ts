export {};
type Row = { kind: "text" | "space"; raw: string };

function preserve(rows: Row[]): Row[] {
    return rows;
}

const original: Row[] = [
    { kind: "space", raw: "\n" },
    { kind: "text", raw: "first" },
];
const firstAlias: Row[] = original;
const secondAlias: Row[] = firstAlias;
const returned: Row[] = preserve(secondAlias);
const observedAlias: Row[] = original;
observedAlias.push({ kind: "text", raw: "second" });
const texts: Row[] = returned.filter((row: Row): boolean => row.kind === "text");
console.log(returned.length, texts.length, texts[1].raw);
