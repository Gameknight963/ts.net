export {};

type Token =
    | { kind: "space"; raw: string }
    | { kind: "text"; raw: string; text: string };

const rows: Token[] = [
    { kind: "space", raw: "before" },
    { kind: "text", raw: "keep", text: "body" },
];
const original = rows[0];
const selected = rows.filter((token: Token): boolean => token.kind === "space");
selected[0].raw = "after";

console.log(original.raw, rows[0].raw, selected[0].raw);
