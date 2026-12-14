export {};

interface GenericToken {
    [key: string]: any;
    type: string;
    raw: string;
    tokens?: Token[];
}
type Token = GenericToken | { type: "text"; raw: string; text: string } | { type: "space"; raw: string };
type Item = { text: string; tokens: Token[]; end: string };

function tokenize(text: string, blank: boolean): Token[] {
    console.log("tokenize", text);
    const tokens: Token[] = [];
    tokens.push({ type: "text", raw: text, text });
    tokens.push({ type: "space", raw: blank ? "\n\n" : " " });
    return tokens;
}

function note(text: string): string {
    console.log(text);
    return text;
}

const rules = { blank: /\n/ };

function hasBlankLine(text: string, blank: boolean): boolean {
    const list: { items: Item[] } = { items: [] };
    list.items.push({ text: note(text), tokens: tokenize(text, blank), end: note("end") });
    const item = list.items[0];
    const spaces = item.tokens.filter(token => token.type === "space");
    return spaces.length > 0 && spaces.some(token => rules.blank.test(token.raw));
}

function countAfterPush(): number {
    const rows = tokenize("shared", false);
    const holder: { tokens: Token[] } = { tokens: rows };
    rows.push({ type: "space", raw: "\n" });
    return holder.tokens.length;
}

// The same property name also occurs on a recursive record.
interface Tree { weight: number; label?: string; parent?: Tree; tokens?: Tree[] }

function observeTree(label: string): void {
    const root: Tree = { weight: 1, tokens: [] };
    const leaf: Tree = { weight: 3, label, parent: root };
    const branch: Tree = { weight: 2, parent: root, tokens: [leaf] };
    root.tokens!.push(branch);
    const first = root.tokens![0];
    const last = branch.tokens![0];
    console.log(first === branch, last === leaf, last.label ?? "missing");
}

console.log(hasBlankLine("heading", true), hasBlankLine("\nheading", false));
console.log(countAfterPush());
observeTree("branch");
