export {};

type Row = { raw: string; children: Row[] };

function parse(text: string): Row[] {
    console.log("parse", text);
    const rows: Row[] = [];
    if (text.length > 0) {
        const children = parse(text.slice(1));
        rows.push({ raw: text, children });
        if (text.length === 2) children.push({ raw: "added through alias", children: [] });
    }
    return rows;
}

const rows = parse("abc");
const root = rows[0];
const child = root.children[0];
console.log(root.raw, child.raw, child.children[0].raw, child.children[1].raw);
