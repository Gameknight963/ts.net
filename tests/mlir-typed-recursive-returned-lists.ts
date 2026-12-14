export {};

type Row = { raw: string; children: Row[] };

function parse(text: string, rows: Row[] = []): Row[] {
    console.log("parse", text);
    if (text.length > 0) {
        const children = parse(text.slice(1));
        rows.push({ raw: text, children });
        if (text.length === 2) children.push({ raw: "added through alias", children: [] });
    }
    try {
        return rows;
    } finally {
        if (text === "xy") rows.push({ raw: "added by cleanup", children: [] });
        if (text === "stop") throw new Error("cleanup failed");
    }
}

const rows = parse("abc");
const root = rows[0];
const child = root.children[0];
console.log(root.raw, child.raw, child.children[0].raw, child.children[1].raw);

function effect(): string { console.log("argument effect"); return "ignored"; }
const empty = parse("", void effect());
console.log(empty.length, rows.length);

const supplied: Row[] = [];
const result = parse("xy", supplied);
result.push({ raw: "added after return", children: [] });
console.log(supplied.length, supplied[0].raw, supplied[1].raw, supplied[2].raw);
try { parse("stop"); console.log("unexpected return"); }
catch { console.log("caught cleanup failure"); }
