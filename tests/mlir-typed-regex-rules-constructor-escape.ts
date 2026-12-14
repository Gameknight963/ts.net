export {};
type Token = { type: string; raw: string };
type Item = { tokens: Token[] };
type Rules = { other: { anyLine: RegExp }; block: { newline: RegExp; space: RegExp | false } };

function tokenize(raw: string): Token[] {
    const tokens: Token[] = [];
    tokens.push({ type: "text", raw: "ignored" }, { type: "space", raw });
    return tokens;
}
class Tokenizer {
    rules!: Rules;
    loose(raw: string): boolean {
        const list: { items: Item[] } = { items: [] };
        list.items.push({ tokens: [] });
        const item = list.items[0];
        item.tokens = tokenize(raw);
        const spacers = item.tokens.filter(token => token.type === "space");
        return spacers.length > 0 && spacers.some(token => this.rules.other.anyLine.test(token.raw));
    }
    check(raw: string): boolean { return this.rules.block.newline.test(raw); }
}
const other = { anyLine: /\n/g };
const normal = { newline: /^\n/, space: /^ / };
const alternate = { newline: /!/, space: false as const };
class Lexer {
    static get rules() {
        console.log("getter ran");
        return { normal, alternate };
    }
    private tokenizer: Tokenizer;
    constructor(alternative: boolean) {
        this.tokenizer = new Tokenizer();
        const rules: Rules = { other, block: normal }; if (alternative) rules.block = alternate; this.tokenizer.rules = rules;
    }
    run(raw: string): boolean {
        return this.tokenizer.check(raw) && this.tokenizer.loose(raw);
    }
}
const lexer = new Lexer(false);
console.log(lexer.run("\n"));
const exposed = lexer.constructor as typeof Lexer;
console.log(exposed.rules.normal.newline.test("\n"));
