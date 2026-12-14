export {};

type Token = { type: string; raw: string };
type Item = { tokens: Token[] | undefined };

function tokenize(text: string): Token[] | undefined {
    if (text.length === 0) return undefined;
    const tokens: Token[] = [];
    tokens.push({ type: "text", raw: text });
    return tokens;
}

function inspect(text: string): string {
    const list: { items: Item[] } = { items: [] };
    list.items.push({ tokens: tokenize(text) });
    const tokens = list.items[0].tokens;
    return tokens ? tokens[0].raw : "missing";
}

console.log(inspect("heading"), inspect(""));
