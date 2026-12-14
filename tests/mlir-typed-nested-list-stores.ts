export {};

type Token = { raw: string; escaped: boolean };
type Item = { text: string; tokens: Token[] };
type List = { items: Item[] };

function tokenize(text: string): Token[] {
    const tokens: Token[] = [];
    tokens.push({ raw: text, escaped: false });
    return tokens.slice();
}

function replaceTokens(text: string): void {
    const list: List = { items: [] };
    list.items.push({ text, tokens: [] });
    const item = list.items[0];
    const previous = item.tokens;
    item.tokens = tokenize(text);
    console.log(previous.length, item.tokens[0].raw);

    const replacement = tokenize("fresh");
    item.tokens = replacement;
    replacement.push({ raw: "added", escaped: true });
    item.tokens[0].raw = item.text;
    console.log(replacement[0].raw, item.tokens[1].raw, replacement.length);
    console.log(item.tokens.some(token => token.escaped), item.tokens.every(token => token.escaped));
}

replaceTokens("item");
