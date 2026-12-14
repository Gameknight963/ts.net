export {};

interface GenericToken {
    [key: string]: any;
    type: string;
    raw: string;
    tokens?: Token[];
}
type Token = GenericToken | { type: "text"; raw: string; text: string } | { type: "space"; raw: string };
type Item = { text: string; tokens: Token[] };

function tokenize(text: string): Token[] {
    const tokens: Token[] = [];
    tokens.push({ type: "text", raw: text, text });
    tokens.push({ type: "space", raw: "\n\n" });
    return tokens;
}

function tokenFields(text: string): boolean {
    const list: { items: Item[] } = { items: [] };
    list.items.push({ text, tokens: [] });
    const item = list.items[0];
    item.tokens = tokenize(item.text);
    const spaces = item.tokens.filter(token => token.type === "space");
    return spaces.some(token => "text" in token);
}

console.log(tokenFields("heading"));
