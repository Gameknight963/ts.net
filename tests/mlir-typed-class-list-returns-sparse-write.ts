export {};

type Token = { text: string };

class Lexer {
    private tokens: Token[];

    constructor() {
        this.tokens = [];
    }

    add(text: string): void {
        this.tokens.push({ text });
    }

    result(): Token[] {
        return this.tokens;
    }
}

const full = new Lexer();
const empty = new Lexer();
const text = "new item";
full.result().push({ text });
full.result().push({ text });
empty.result()[1] = { text: "sparse" };
const target = empty.result();
console.log(full.result().length, target.length, target[1].text);
