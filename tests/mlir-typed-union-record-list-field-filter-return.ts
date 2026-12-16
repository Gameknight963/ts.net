export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string; text: string }
    | { [key: string]: any; type: string; raw: string; tokens?: Token[] };

type Rules = { other: { anyLine: RegExp } };

type List = { loose: boolean; items: { tokens: Token[] }[] };

class Lexer {
    blockTokens(tokens: Token[] = []): Token[] {
        tokens.push({ type: "space", raw: "\n\n" });
        return tokens;
    }
}

class Tokenizer {
    rules: Rules = { other: { anyLine: /\n.*\n/ } };

    check(list: List): void {
        for (const item of list.items) {
            if (!list.loose) {
                const spaces = item.tokens.filter((token: Token): boolean => token.type === "space");
                const hasMultipleLineBreaks = spaces.length > 0 &&
                    spaces.some((token: Token): boolean => this.rules.other.anyLine.test(token.raw));
                list.loose = hasMultipleLineBreaks;
            }
        }
    }
}

const list: List = {
    loose: false,
    items: [{ tokens: new Lexer().blockTokens() }],
};

new Tokenizer().check(list);
console.log(list.loose);
