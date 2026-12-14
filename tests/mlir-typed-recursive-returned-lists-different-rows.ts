export {};

type Left = { text: string; children: Right[] };
type Right = { width: number; children: Left[] };

function parseLeft(text: string): Left[] {
    const rows: Left[] = [];
    if (text) {
        const children = parseRight(text.slice(1));
        rows.push({ text, children });
    }
    return rows;
}

function parseRight(text: string): Right[] {
    const rows: Right[] = [];
    if (text) {
        const children = parseLeft(text.slice(1));
        rows.push({ width: text.length, children });
    }
    return rows;
}

const root = parseLeft("abc")[0];
const child = root.children[0];
console.log(root.text, child.width, child.children[0].text);
