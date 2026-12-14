export {};

type Token = { type: string; raw: string };
type Item = { tokens: Token[] };
type Rules = { other: { pattern: RegExp } };
const shared = { pattern: /a|undefined/g };

function tokenize(raw: string, reverse: boolean): Token[] {
    const tokens: Token[] = [];
    if (reverse) tokens.push({ type: "space", raw }, { type: "text", raw: "ignored" });
    else tokens.push({ type: "text", raw: "ignored" }, { type: "space", raw });
    return tokens;
}

class Tokenizer {
    rules!: Rules;

    scan(raw: string, reverse: boolean): boolean {
        const list: { items: Item[] } = { items: [] };
        list.items.push({ tokens: [] });
        const item = list.items[0];
        item.tokens = tokenize(raw, reverse);
        const spacers = item.tokens.filter(token => token.type === "space");
        return spacers.length > 0 && spacers.some(token => this.rules.other.pattern.test(token.raw));
    }
}

const tokenizer = new Tokenizer();
tokenizer.rules = { other: { pattern: shared.pattern } };
console.log(tokenizer.scan("a", false), shared.pattern.lastIndex);
console.log(tokenizer.scan("a", true), shared.pattern.lastIndex);
const words = "a".split(" ");
console.log(tokenizer.scan(words[2], false), shared.pattern.lastIndex);
