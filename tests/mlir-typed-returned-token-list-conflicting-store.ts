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
    return tokens;
}

function numericTokens(raw: string): Token[] {
    const tokens: Token[] = [];
    tokens.push({ type: "space", raw, text: 42 });
    return tokens;
}

const rules = { blank: /\n/ };

function hasBlankLine(text: string, blank: boolean): boolean {
    const list: { items: Item[] } = { items: [] };
    list.items.push({ text, tokens: [] });
    const item = list.items[0];
    item.tokens = tokenize(item.text, blank);
    if (!blank) item.tokens = numericTokens(item.text);
    const spaces = item.tokens.filter(token => token.type === "space");
    return spaces.length > 0 && spaces.some(token => rules.blank.test(token.raw));
}

console.log(hasBlankLine("heading", true), hasBlankLine("\nheading", false));
