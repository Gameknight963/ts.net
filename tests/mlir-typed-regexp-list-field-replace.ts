export {};

interface GenericToken {
    [key: string]: any;
    type: string;
    raw: string;
    tokens?: Token[];
}
type Token = GenericToken | { type: "text"; raw: string; text: string } | { type: "space"; raw: string };
type Item = { text: string; tokens: Token[] };

function tokenize(text: string, blank: boolean): Token[] {
    const tokens: Token[] = [];
    tokens.push({ type: "text", raw: text, text });
    tokens.push({ type: "space", raw: blank ? "\n\n" : " " });
    tokens.push({ type: "text", raw: "" });
    return tokens;
}

const rules = { blank: /\n/ };
function pattern(): string {
    console.log("pattern evaluated");
    return "x";
}

function replacement(): string {
    console.log("replacement evaluated");
    return "X";
}

function hasBlankLine(text: string, blank: boolean): boolean {
    const list: { items: Item[] } = { items: [] };
    list.items.push({ text, tokens: [] });
    const item = list.items[0];
    item.tokens = tokenize(item.text, blank);
    const token = item.tokens[0];
    if (token?.type === "text") {
        token.text = token.text.replace(/x/g, "X");
        console.log(token.text);
    }
    const spacer = item.tokens[2];
    try {
        if (spacer?.type === "text") spacer.text.replace(new RegExp(pattern(), "g"), replacement());
    } catch {
        console.log("missing text");
    }
    const spaces = item.tokens.filter(token => token.type === "space");
    return spaces.length > 0 && spaces.some(token => rules.blank.test(token.raw));
}

console.log(hasBlankLine("xx heading", true), hasBlankLine("\nheading", false));
