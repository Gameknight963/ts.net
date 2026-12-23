export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string; text: string };
type Rules = { other: { anyLine: RegExp } };
type Item = { text: string; tokens: Token[] };

class Lexer {
    blockTokens(text: string, tokens: Token[] = []): Token[] {
        tokens.push({ type: "space", raw: text }, { type: "text", raw: "ignored", text: "ignored" });
        return tokens;
    }
}

class Tokenizer {
    rules: Rules = { other: { anyLine: /\n.*\n/g } };
    lexer!: Lexer;

    check(text: string): boolean {
        const list: { items: Item[] } = { items: [] };
        list.items.push({ text, tokens: [] });
        const item = list.items[0];
        item.tokens = this.lexer.blockTokens(item.text, []);
        const spacers = item.tokens.filter((token: Token): boolean => token.type === "space");
        return spacers.length > 0 && spacers.some((token: Token): boolean =>
            this.rules.other.anyLine.test(token.raw));
    }
}

class Parser {
    tokenizer = new Tokenizer();

    constructor() {
        this.tokenizer.lexer = new Lexer();
    }

    check(text: string): boolean {
        return this.tokenizer.check(text);
    }
}

const parser = new Parser();
console.log(parser.check("\n\n"), parser.tokenizer.rules.other.anyLine.lastIndex);
console.log(parser.check(" "), parser.tokenizer.rules.other.anyLine.lastIndex);
